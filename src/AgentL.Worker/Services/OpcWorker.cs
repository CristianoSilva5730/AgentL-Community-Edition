using System.Collections.Concurrent;
using AgentL.Core.Configuration;
using AgentL.Core.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;

namespace AgentL.Worker.Services;

public sealed class OpcWorker : BackgroundService
{
    private readonly RootConfig _rootConfig;
    private readonly SqliteQueueRepository _queue;
    private readonly SqlPayloadBuilder _payloadBuilder;
    private readonly OpcTagParser _tagParser;
    private readonly TagAddressResolver _tagAddressResolver;
    private readonly ILogger<OpcWorker> _logger;
    private readonly RuntimePaths _runtimePaths;
    private readonly ConcurrentDictionary<string, object?> _lastValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _lastTriggerTimes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _conditionLatch = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _initializedTriggerKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, PlcClockCacheState> _plcClockCaches = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _plcClockSyncGate = new(1, 1);
    private DateTime _lastHealthLogUtc = DateTime.MinValue;

    public OpcWorker(
        RootConfig rootConfig,
        SqliteQueueRepository queue,
        SqlPayloadBuilder payloadBuilder,
        OpcTagParser tagParser,
        TagAddressResolver tagAddressResolver,
        ILogger<OpcWorker> logger,
        RuntimePaths runtimePaths)
    {
        _rootConfig = rootConfig;
        _queue = queue;
        _payloadBuilder = payloadBuilder;
        _tagParser = tagParser;
        _tagAddressResolver = tagAddressResolver;
        _logger = logger;
        _runtimePaths = runtimePaths;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            ITagReader? reader = null;
            try
            {
                reader = await ConnectAsync(stoppingToken);
                var activeEvents = _rootConfig.AgentL.Events.Where(e => e.IsActive).ToList();
                if (activeEvents.Count == 0)
                {
                    _logger.LogWarning("Nenhum evento ativo encontrado. Worker OPC ficará ocioso.");
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                _logger.LogInformation("Worker OPC conectado. {Count} evento(s) ativos.", activeEvents.Count);
                using var connectionScope = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                var tasks = activeEvents.Select(cfg => RunEventLoopAsync(reader, cfg, connectionScope, stoppingToken)).ToList();
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Falha no worker OPC. Nova tentativa em {Delay}s.", _rootConfig.AgentL.Opc.ConnectRetrySeconds);
                await Task.Delay(TimeSpan.FromSeconds(_rootConfig.AgentL.Opc.ConnectRetrySeconds), stoppingToken);
            }
            finally
            {
                if (reader is IAsyncDisposable asyncDisposable)
                {
                    await asyncDisposable.DisposeAsync();
                }
                else if (reader is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
    }

    private async Task RunEventLoopAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationTokenSource connectionScope, CancellationToken cancellationToken)
    {
        var delayMs = Math.Max(100, eventConfig.Trigger.PollingIntervalMs);
        while (!connectionScope.Token.IsCancellationRequested)
        {
            try
            {
                EmitHealthLogIfNeeded();
                var shouldFire = await EvaluateTriggerAsync(reader, eventConfig, cancellationToken);
                if (shouldFire)
                {
                    var snapshot = await CaptureSnapshotAsync(reader, eventConfig, cancellationToken);
                    var id = await _queue.EnqueueAsync(snapshot, cancellationToken);
                    _logger.LogInformation("Evento {EventId} enfileirado com id local {QueueId}.", eventConfig.EventId, id);
                    _lastTriggerTimes[eventConfig.EventId] = DateTime.UtcNow;
                }
            }
            catch (OpcConnectionLostException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro processando evento {EventId}.", eventConfig.EventId);
            }

            await Task.Delay(delayMs, connectionScope.Token);
        }
    }

    private async Task<bool> EvaluateTriggerAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var trigger = eventConfig.Trigger;
        var cooldown = TimeSpan.FromMilliseconds(Math.Max(0, _rootConfig.AgentL.Worker.CooldownMs + trigger.DelayMs));
        if (_lastTriggerTimes.TryGetValue(eventConfig.EventId, out var lastTrigger)
            && DateTime.UtcNow - lastTrigger < cooldown)
        {
            return false;
        }

        return trigger.Type.ToLowerInvariant() switch
        {
            "cyclic" => true,
            "tag_change" => await EvaluateTagChangeAsync(reader, eventConfig, cancellationToken),
            "multiple_tags" => await EvaluateMultipleTagsAsync(reader, eventConfig, cancellationToken),
            "time_based" => await EvaluateTimeBasedAsync(reader, eventConfig, cancellationToken),
            _ => false
        };
    }

    private async Task<bool> EvaluateTagChangeAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var trigger = eventConfig.Trigger;
        if (string.IsNullOrWhiteSpace(trigger.TagId))
        {
            return false;
        }

        var currentValue = await reader.ReadTagValueAsync(trigger.TagId, FindTagConfig(eventConfig, trigger.TagId), cancellationToken);
        var key = $"{eventConfig.EventId}:trigger";

        if (!_initializedTriggerKeys.ContainsKey(key))
        {
            _lastValues[key] = currentValue;
            _initializedTriggerKeys.TryAdd(key, 1);
            return false;
        }

        _lastValues.TryGetValue(key, out var lastValue);
        _lastValues[key] = currentValue;

        return EvaluateEdgeCondition(lastValue, currentValue, trigger.TriggerCondition, trigger.TriggerValue);
    }

    private async Task<bool> EvaluateMultipleTagsAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var results = new List<bool>();
        var initializing = false;

        foreach (var condition in eventConfig.Trigger.TagConditions)
        {
            var currentValue = await reader.ReadTagValueAsync(condition.TagId, FindTagConfig(eventConfig, condition.TagId), cancellationToken);
            var key = $"{eventConfig.EventId}:{condition.TagId}";

            if (!_initializedTriggerKeys.ContainsKey(key))
            {
                _lastValues[key] = currentValue;
                _initializedTriggerKeys.TryAdd(key, 1);
                initializing = true;
            }

            _lastValues.TryGetValue(key, out var lastValue);
            _lastValues[key] = currentValue;
            results.Add(EvaluateCondition(lastValue, currentValue, condition.TriggerCondition, condition.TriggerValue));
        }

        var matched = string.Equals(eventConfig.Trigger.LogicOperator, "OR", StringComparison.OrdinalIgnoreCase)
            ? results.Any(r => r)
            : results.Count > 0 && results.All(r => r);

        var latchKey = $"{eventConfig.EventId}:multiple";
        if (initializing)
        {
            _conditionLatch[latchKey] = matched;
            return false;
        }

        return ApplyLatch(latchKey, matched, false);
    }

    private async Task<bool> EvaluateTimeBasedAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var trigger = eventConfig.Trigger;
        var timeContext = await ResolveTimeContextAsync(reader, eventConfig, cancellationToken);
        var now = timeContext.EventTimestamp;
        var key = $"{eventConfig.EventId}:time";

        bool matched = trigger.TimeType.ToLowerInvariant() switch
        {
            "shift_end" => EvaluateShiftEnd(trigger.ShiftId, now),
            "shift_start" => EvaluateShiftStart(trigger.ShiftId, now),
            "shift_end_all" => EvaluateAnyShiftEnd(now),
            "shift_start_all" => EvaluateAnyShiftStart(now),
            "weekly" => EvaluateWeekly(trigger, now),
            "monthly" => EvaluateMonthly(trigger, now),
            _ => EvaluateDaily(trigger, now)
        };

        if (!_initializedTriggerKeys.ContainsKey(key))
        {
            _initializedTriggerKeys.TryAdd(key, 1);
            _conditionLatch[key] = matched;
            return false;
        }

        return ApplyLatch(key, matched, false);
    }

    private bool EvaluateDaily(TriggerConfig trigger, DateTime now)
    {
        if (!TryParseTime(trigger.TriggerTime, out var target))
        {
            return false;
        }

        var dayMatch = trigger.TriggerDays.Count == 0 || trigger.TriggerDays.Contains(ToLegacyWeekday(now.DayOfWeek));
        return dayMatch && now.Hour == target.Hours && now.Minute == target.Minutes;
    }

    private bool EvaluateWeekly(TriggerConfig trigger, DateTime now)
    {
        if (!TryParseTime(trigger.TriggerTime, out var target) || trigger.TriggerDays.Count == 0)
        {
            return false;
        }

        return trigger.TriggerDays.Contains(ToLegacyWeekday(now.DayOfWeek)) && now.Hour == target.Hours && now.Minute == target.Minutes;
    }

    private bool EvaluateMonthly(TriggerConfig trigger, DateTime now)
    {
        if (!TryParseTime(trigger.TriggerTime, out var target))
        {
            return false;
        }

        var triggerDay = Math.Clamp(trigger.TriggerDay ?? 1, 1, 31);
        return now.Day == triggerDay && now.Hour == target.Hours && now.Minute == target.Minutes;
    }

    private bool EvaluateShiftEnd(int? shiftId, DateTime now)
    {
        if (shiftId is null)
        {
            return false;
        }

        var shift = _rootConfig.AgentL.Shifts.FirstOrDefault(s => s.Id == shiftId.Value && s.Enabled);
        if (shift is null || !TimeSpan.TryParse(shift.EndTime, out var endTime))
        {
            return false;
        }

        return now.Hour == endTime.Hours && now.Minute == endTime.Minutes;
    }

    private bool EvaluateShiftStart(int? shiftId, DateTime now)
    {
        if (shiftId is null)
        {
            return false;
        }

        var shift = _rootConfig.AgentL.Shifts.FirstOrDefault(s => s.Id == shiftId.Value && s.Enabled);
        if (shift is null || !TimeSpan.TryParse(shift.StartTime, out var startTime))
        {
            return false;
        }

        return now.Hour == startTime.Hours && now.Minute == startTime.Minutes;
    }

    private bool EvaluateAnyShiftEnd(DateTime now)
        => _rootConfig.AgentL.Shifts.Where(s => s.Enabled)
            .Any(s => TimeSpan.TryParse(s.EndTime, out var endTime) && now.Hour == endTime.Hours && now.Minute == endTime.Minutes);

    private bool EvaluateAnyShiftStart(DateTime now)
        => _rootConfig.AgentL.Shifts.Where(s => s.Enabled)
            .Any(s => TimeSpan.TryParse(s.StartTime, out var startTime) && now.Hour == startTime.Hours && now.Minute == startTime.Minutes);

    private bool ApplyLatch(string key, bool matched, bool stateless)
    {
        if (stateless)
        {
            return matched;
        }

        var last = _conditionLatch.TryGetValue(key, out var previous) && previous;
        _conditionLatch[key] = matched;
        return matched && !last;
    }

    private static bool TryParseTime(string? text, out TimeSpan time)
    {
        return TimeSpan.TryParse(text, out time);
    }

    private static int ToLegacyWeekday(DayOfWeek dayOfWeek)
    {
        return dayOfWeek == DayOfWeek.Sunday ? 7 : (int)dayOfWeek;
    }

    private bool EvaluateEdgeCondition(object? previous, object? current, string condition, string? configuredValue)
    {
        if (string.Equals(condition, "changes", StringComparison.OrdinalIgnoreCase))
        {
            return previous is not null && !Equals(previous, current);
        }

        var previousMatched = previous is not null && EvaluateCondition(null, previous, condition, configuredValue);
        var currentMatched = EvaluateCondition(null, current, condition, configuredValue);
        return !previousMatched && currentMatched;
    }

    private bool EvaluateCondition(object? previous, object? current, string condition, string? configuredValue)
    {
        if (string.Equals(condition, "changes", StringComparison.OrdinalIgnoreCase))
        {
            return previous is not null && !Equals(previous, current);
        }

        var configured = configuredValue ?? string.Empty;
        var currentText = Convert.ToString(current) ?? string.Empty;
        return condition.ToLowerInvariant() switch
        {
            "equals" => string.Equals(currentText, configured, StringComparison.OrdinalIgnoreCase),
            "not_equals" => !string.Equals(currentText, configured, StringComparison.OrdinalIgnoreCase),
            "greater_than" => TryCompare(current, configured, out var c1) && c1 > 0,
            "less_than" => TryCompare(current, configured, out var c2) && c2 < 0,
            "greater_equal" => TryCompare(current, configured, out var c3) && c3 >= 0,
            "less_equal" => TryCompare(current, configured, out var c4) && c4 <= 0,
            _ => false
        };
    }

    private static bool TryCompare(object? current, string configured, out int result)
    {
        result = 0;
        if (!decimal.TryParse(Convert.ToString(current), out var left) || !decimal.TryParse(configured, out var right))
        {
            return false;
        }

        result = left.CompareTo(right);
        return true;
    }

    private DataTagConfig? FindTagConfig(ComplexEventConfig eventConfig, string? tagIdOrAlias)
    {
        var text = (tagIdOrAlias ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (var tag in eventConfig.DataTags)
        {
            if (!string.IsNullOrWhiteSpace(tag.Alias) && string.Equals(tag.Alias, text, StringComparison.OrdinalIgnoreCase))
            {
                return tag;
            }

            var canonical = _tagAddressResolver.BuildCanonicalTagId(tag);
            if (!string.IsNullOrWhiteSpace(canonical) && string.Equals(canonical, text, StringComparison.OrdinalIgnoreCase))
            {
                return tag;
            }

            if (!string.IsNullOrWhiteSpace(tag.TagId) && string.Equals(tag.TagId, text, StringComparison.OrdinalIgnoreCase))
            {
                return tag;
            }
        }

        return null;
    }

    private async Task<AgentL.Core.Models.OpcSnapshot> CaptureSnapshotAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, object?>();
        foreach (var tag in eventConfig.DataTags)
        {
            values[tag.Alias] = await reader.ReadTagValueAsync(tag.TagId, tag, cancellationToken);
        }

        var timeContext = await ResolveTimeContextAsync(reader, eventConfig, cancellationToken);
        return _payloadBuilder.Build(eventConfig, values, timeContext.EventTimestamp, timeContext.SystemTimestamp, timeContext.PlcTimestamp);
    }

    private async Task<ITagReader> ConnectAsync(CancellationToken cancellationToken)
    {
        if (_rootConfig.AgentL.Opc.ServerUrl.StartsWith("mock://", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Modo mock OPC ativado para bancada.");
            return new MockTagReader();
        }

        var pkiRoot = Path.Combine(_runtimePaths.DataRoot, "pki");
        Directory.CreateDirectory(pkiRoot);
        Directory.CreateDirectory(Path.Combine(pkiRoot, "own"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "trusted"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "issuer"));
        Directory.CreateDirectory(Path.Combine(pkiRoot, "rejected"));

        var application = new ApplicationInstance
        {
            ApplicationName = "AgentL.Worker",
            ApplicationType = ApplicationType.Client,
            ConfigSectionName = "AgentL"
        };

        var config = new ApplicationConfiguration
        {
            ApplicationName = "AgentL.Worker",
            ApplicationUri = $"urn:{Utils.GetHostName()}:AgentL.Worker",
            ProductUri = "urn:AgentL:Worker",
            ApplicationType = ApplicationType.Client,
            SecurityConfiguration = new SecurityConfiguration
            {
                ApplicationCertificate = new CertificateIdentifier
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "own"),
                    SubjectName = "CN=AgentL.Worker"
                },
                TrustedPeerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "trusted")
                },
                TrustedIssuerCertificates = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "issuer")
                },
                RejectedCertificateStore = new CertificateTrustList
                {
                    StoreType = CertificateStoreType.Directory,
                    StorePath = Path.Combine(pkiRoot, "rejected")
                },
                AutoAcceptUntrustedCertificates = true,
                RejectSHA1SignedCertificates = false,
                AddAppCertToTrustedStore = true
            },
            TransportConfigurations = new TransportConfigurationCollection(),
            TransportQuotas = new TransportQuotas { OperationTimeout = _rootConfig.AgentL.Opc.ReadTimeoutSeconds * 1000 },
            ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = 30000 },
            DisableHiResClock = true
        };

        await config.Validate(ApplicationType.Client);
        application.ApplicationConfiguration = config;
        await application.CheckApplicationInstanceCertificates(false, 0, cancellationToken);
        var endpoint = CoreClientUtils.SelectEndpoint(config, _rootConfig.AgentL.Opc.ServerUrl, useSecurity: false);
        var endpointConfiguration = EndpointConfiguration.Create(config);
        var configuredEndpoint = new ConfiguredEndpoint(null, endpoint, endpointConfiguration);
        var session = await Session.Create(
            config,
            configuredEndpoint,
            false,
            "AgentL OPC Session",
            60000,
            null,
            null,
            cancellationToken);

        return new UaSessionTagReader(session, _tagParser, _tagAddressResolver, _logger, _rootConfig.AgentL.Worker);
    }


    private async Task<TimeContext> ResolveTimeContextAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var systemTime = GetOperationalNow();
        DateTime? plcTimestamp = null;

        if (RequiresPlcTime(eventConfig))
        {
            plcTimestamp = await GetCachedPlcTimestampAsync(reader, eventConfig, cancellationToken);
        }

        var eventTimestamp = string.Equals(eventConfig.Trigger.TimeSource, "plc_time", StringComparison.OrdinalIgnoreCase) && plcTimestamp.HasValue
            ? plcTimestamp.Value
            : systemTime;

        return new TimeContext(systemTime, plcTimestamp, eventTimestamp);
    }

    private bool RequiresPlcTime(ComplexEventConfig eventConfig)
    {
        return string.Equals(eventConfig.Trigger.TimeSource, "plc_time", StringComparison.OrdinalIgnoreCase)
            || eventConfig.ColumnMapping.Any(m => string.Equals(m.SourceType, "plc_timestamp", StringComparison.OrdinalIgnoreCase))
            || eventConfig.Persistence.MatchCriteria.Any(m => string.Equals(m.SourceType, "plc_timestamp", StringComparison.OrdinalIgnoreCase))
            || eventConfig.ColumnMapping.Any(m => string.Equals(m.SourceType, "formula", StringComparison.OrdinalIgnoreCase)
                                                  && !string.IsNullOrWhiteSpace(m.Formula)
                                                  && m.Formula.Contains("plc_timestamp", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<DateTime?> GetCachedPlcTimestampAsync(ITagReader reader, ComplexEventConfig eventConfig, CancellationToken cancellationToken)
    {
        var clock = ResolvePlcClockConfig(eventConfig);
        if (clock is null)
        {
            return null;
        }

        var cacheKey = BuildClockCacheKey(clock);
        var cache = _plcClockCaches.GetOrAdd(cacheKey, _ => new PlcClockCacheState());
        var nowUtc = DateTime.UtcNow;
        var syncInterval = TimeSpan.FromSeconds(Math.Max(5, _rootConfig.AgentL.Worker.PlcClockSyncSeconds));
        var maxAge = TimeSpan.FromSeconds(Math.Max(_rootConfig.AgentL.Worker.PlcClockSyncSeconds, _rootConfig.AgentL.Worker.PlcClockMaxAgeSeconds));

        if (cache.IsUsable(nowUtc, syncInterval, maxAge))
        {
            return cache.Estimate(GetOperationalNow());
        }

        if (nowUtc - cache.LastAttemptUtc < syncInterval)
        {
            return cache.HasValidSnapshot(nowUtc, maxAge) ? cache.Estimate(GetOperationalNow()) : null;
        }

        await _plcClockSyncGate.WaitAsync(cancellationToken);
        try
        {
            nowUtc = DateTime.UtcNow;
            if (cache.IsUsable(nowUtc, syncInterval, maxAge))
            {
                return cache.Estimate(GetOperationalNow());
            }

            cache.LastAttemptUtc = nowUtc;
            try
            {
                var plcNow = await ReadPlcTimestampDirectAsync(reader, eventConfig, clock, cancellationToken);
                cache.Update(plcNow, GetOperationalNow(), nowUtc);
                return cache.Estimate(GetOperationalNow());
            }
            catch (OpcConnectionLostException)
            {
                throw;
            }
            catch (Exception ex)
            {
                cache.RegisterFailure(nowUtc, ex.Message);
                _logger.LogWarning(ex, "Falha ao sincronizar relógio PLC. Usando relógio estimado/cache quando disponível.");
                return cache.HasValidSnapshot(nowUtc, maxAge) ? cache.Estimate(GetOperationalNow()) : null;
            }
        }
        finally
        {
            _plcClockSyncGate.Release();
        }
    }

    private static string BuildClockCacheKey(PlcClockConfig clock)
    {
        return string.Join("|",
            clock.YearTag,
            clock.MonthTag,
            clock.DayTag,
            clock.HourTag,
            clock.MinuteTag,
            clock.SecondTag,
            clock.ValuesAreBcd ? "bcd" : "raw");
    }

    private async Task<DateTime> ReadPlcTimestampDirectAsync(ITagReader reader, ComplexEventConfig eventConfig, PlcClockConfig clock, CancellationToken cancellationToken)
    {
        var year = NormalizeYear(ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.YearTag, cancellationToken), clock.ValuesAreBcd));
        var month = ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.MonthTag, cancellationToken), clock.ValuesAreBcd);
        var day = ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.DayTag, cancellationToken), clock.ValuesAreBcd);
        var hour = ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.HourTag, cancellationToken), clock.ValuesAreBcd);
        var minute = ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.MinuteTag, cancellationToken), clock.ValuesAreBcd);
        var second = ParseClockValue(await ReadClockComponentAsync(reader, eventConfig, clock.SecondTag, cancellationToken), clock.ValuesAreBcd);
        return new DateTime(year, month, day, hour, minute, second);
    }

    private PlcClockConfig? ResolvePlcClockConfig(ComplexEventConfig eventConfig)
    {
        var globalClock = _rootConfig.AgentL.PlcClock;
        if (IsCompleteClock(globalClock))
        {
            return globalClock;
        }

        return IsCompleteClock(eventConfig.Trigger.PlcClock) ? eventConfig.Trigger.PlcClock : null;
    }

    private static bool IsCompleteClock(PlcClockConfig? clock)
        => clock is not null
           && !string.IsNullOrWhiteSpace(clock.YearTag)
           && !string.IsNullOrWhiteSpace(clock.MonthTag)
           && !string.IsNullOrWhiteSpace(clock.DayTag)
           && !string.IsNullOrWhiteSpace(clock.HourTag)
           && !string.IsNullOrWhiteSpace(clock.MinuteTag)
           && !string.IsNullOrWhiteSpace(clock.SecondTag);

    private async Task<object?> ReadClockComponentAsync(ITagReader reader, ComplexEventConfig eventConfig, string? tagIdOrAlias, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tagIdOrAlias))
        {
            throw new InvalidOperationException("Tag de relógio do PLC não configurada.");
        }

        return await reader.ReadTagValueAsync(tagIdOrAlias, FindTagConfig(eventConfig, tagIdOrAlias), cancellationToken);
    }

    private static int ParseClockValue(object? value, bool isBcd)
    {
        if (value is null)
        {
            throw new InvalidOperationException("Valor do relógio PLC ausente.");
        }

        int raw;
        switch (value)
        {
            case byte b:
                raw = b;
                break;
            case short s:
                raw = s;
                break;
            case int i:
                raw = i;
                break;
            case long l:
                raw = (int)l;
                break;
            default:
                var text = Convert.ToString(value)?.Trim() ?? string.Empty;
                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    raw = Convert.ToInt32(text, 16);
                }
                else if (int.TryParse(text, out var parsed))
                {
                    raw = parsed;
                }
                else
                {
                    throw new InvalidOperationException($"Valor de relógio PLC inválido: '{text}'.");
                }
                break;
        }

        return isBcd ? BcdToInt(raw) : raw;
    }

    private static int BcdToInt(int raw) => ((raw >> 4) * 10) + (raw & 0x0F);

    private static int NormalizeYear(int year) => year < 100 ? 2000 + year : year;

    private static DateTime GetOperationalNow()
    {
        try
        {
            var windowsZone = TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, windowsZone);
        }
        catch
        {
            return DateTime.UtcNow.AddHours(-3);
        }
    }

    private void EmitHealthLogIfNeeded()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastHealthLogUtc).TotalSeconds < Math.Max(10, _rootConfig.AgentL.Worker.HealthLogSeconds))
        {
            return;
        }

        _lastHealthLogUtc = now;
        _logger.LogInformation("Worker vivo. Últimos gatilhos rastreados: {Triggers}. Relógios PLC em cache: {ClockCaches}.", _lastTriggerTimes.Count, _plcClockCaches.Count);
    }

    private sealed record TimeContext(DateTime SystemTimestamp, DateTime? PlcTimestamp, DateTime EventTimestamp);

    private interface ITagReader
    {
        Task<object?> ReadTagValueAsync(string tagId, DataTagConfig? tagConfig, CancellationToken cancellationToken);
    }

    private sealed class UaSessionTagReader : ITagReader, IDisposable
    {
        private readonly Session _session;
        private readonly TagAddressResolver _tagAddressResolver;
        private readonly ILogger<OpcWorker> _logger;
        private readonly WorkerConfig _workerConfig;
        private readonly ConcurrentDictionary<string, TagCooldownState> _tagCooldowns = new(StringComparer.OrdinalIgnoreCase);

        public UaSessionTagReader(Session session, OpcTagParser tagParser, TagAddressResolver tagAddressResolver, ILogger<OpcWorker> logger, WorkerConfig workerConfig)
        {
            _session = session;
            _tagAddressResolver = tagAddressResolver;
            _logger = logger;
            _workerConfig = workerConfig;
        }

        public async Task<object?> ReadTagValueAsync(string tagId, DataTagConfig? tagConfig, CancellationToken cancellationToken)
        {
            var tagKey = BuildTagKey(tagId, tagConfig);
            if (IsOnCooldown(tagKey, out _))
            {
                return null;
            }

            try
            {
                var nodeId = await ResolveNodeIdAsync(tagId, tagConfig, cancellationToken);
                var value = await _session.ReadValueAsync(nodeId, cancellationToken).ConfigureAwait(false);
                ClearCooldown(tagKey);
                return value.Value;
            }
            catch (ServiceResultException ex) when (IsConnectionFailure(ex))
            {
                throw new OpcConnectionLostException("Sessão OPC não conectada. Worker será reiniciado.", ex);
            }
            catch (ServiceResultException ex) when (ex.StatusCode == StatusCodes.BadNodeIdUnknown || ex.StatusCode == StatusCodes.BadNodeIdInvalid)
            {
                RegisterCooldown(tagKey, TimeSpan.FromSeconds(Math.Max(5, _workerConfig.InvalidTagRetrySeconds)), $"NodeId inválido ou desconhecido para a tag '{tagKey}'.");
                _logger.LogWarning(ex, "Tag ignorada temporariamente por NodeId inválido. Tag={Tag}", tagKey);
                return null;
            }
            catch (InvalidOperationException ex)
            {
                RegisterCooldown(tagKey, TimeSpan.FromSeconds(Math.Max(5, _workerConfig.InvalidTagRetrySeconds)), ex.Message);
                _logger.LogWarning(ex, "Tag ignorada temporariamente por configuração/endereço inválido. Tag={Tag}", tagKey);
                return null;
            }
            catch (Exception ex)
            {
                RegisterCooldown(tagKey, TimeSpan.FromSeconds(Math.Max(3, _workerConfig.OpcReadErrorRetrySeconds)), ex.Message);
                _logger.LogWarning(ex, "Falha temporária lendo tag {Tag}. Aplicando cooldown.", tagKey);
                return null;
            }
        }

        private async Task<NodeId> ResolveNodeIdAsync(string tagId, DataTagConfig? tagConfig, CancellationToken cancellationToken)
        {
            var directCandidates = _tagAddressResolver.GetNodeIdCandidates(tagConfig, tagId);
            foreach (var candidate in directCandidates)
            {
                if (TryResolveDirectNodeId(candidate, out var directNodeId) && directNodeId is not null)
                {
                    return directNodeId;
                }
            }

            var browseCandidates = _tagAddressResolver.GetBrowsePathCandidates(tagConfig, tagId);
            foreach (var candidate in browseCandidates)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                var browsePath = new BrowsePath
                {
                    StartingNode = ObjectIds.ObjectsFolder,
                    RelativePath = RelativePath.Parse(candidate, _session.TypeTree)
                };

                var response = await _session.TranslateBrowsePathsToNodeIdsAsync(
                    null,
                    new BrowsePathCollection { browsePath },
                    cancellationToken);

                var targetId = response?.Results?.FirstOrDefault()?.Targets?.FirstOrDefault()?.TargetId;
                if (targetId != null)
                {
                    return ExpandedNodeId.ToNodeId(targetId, _session.NamespaceUris)
                           ?? throw new InvalidOperationException($"Tag '{tagId}' não pôde ser convertida em NodeId. Forma resolvida: '{candidate}'.");
                }
            }

            var directTried = string.Join(" | ", directCandidates);
            var browseTried = string.Join(" | ", browseCandidates);
            throw new InvalidOperationException($"Não foi possível resolver tag '{tagId}'. NodeIds tentados: '{directTried}'. Browse paths tentados: '{browseTried}'. Preencha o Browse Path OPC UA ou o NodeId da tag no cadastro visual.");
        }

        private static bool IsConnectionFailure(ServiceResultException ex)
        {
            return ex.StatusCode == StatusCodes.BadNotConnected
                   || ex.StatusCode == StatusCodes.BadSessionClosed
                   || ex.StatusCode == StatusCodes.BadConnectionClosed
                   || ex.StatusCode == StatusCodes.BadSecureChannelClosed
                   || ex.StatusCode == StatusCodes.BadCommunicationError;
        }

        private static string BuildTagKey(string tagId, DataTagConfig? tagConfig)
        {
            return !string.IsNullOrWhiteSpace(tagConfig?.Alias)
                ? tagConfig.Alias.Trim()
                : (tagConfig?.TagId ?? tagId ?? string.Empty).Trim();
        }

        private bool IsOnCooldown(string tagKey, out TagCooldownState state)
        {
            state = _tagCooldowns.GetOrAdd(tagKey, _ => new TagCooldownState());
            return state.UntilUtc > DateTime.UtcNow;
        }

        private void RegisterCooldown(string tagKey, TimeSpan duration, string reason)
        {
            var state = _tagCooldowns.GetOrAdd(tagKey, _ => new TagCooldownState());
            var until = DateTime.UtcNow.Add(duration);
            state.UntilUtc = until;
            if (!string.Equals(state.LastReason, reason, StringComparison.OrdinalIgnoreCase)
                || (DateTime.UtcNow - state.LastLoggedUtc) > duration)
            {
                state.LastReason = reason;
                state.LastLoggedUtc = DateTime.UtcNow;
            }
        }

        private void ClearCooldown(string tagKey)
        {
            _tagCooldowns.TryRemove(tagKey, out _);
        }

        public void Dispose()
        {
            _session.Close();
            _session.Dispose();
        }
    }

    private sealed class TagCooldownState
    {
        public DateTime UntilUtc { get; set; }
        public DateTime LastLoggedUtc { get; set; }
        public string LastReason { get; set; } = string.Empty;
    }

    private sealed class PlcClockCacheState
    {
        public DateTime PlcBaseLocal { get; private set; }
        public DateTime SystemBaseLocal { get; private set; }
        public DateTime LastSyncUtc { get; private set; }
        public DateTime LastAttemptUtc { get; set; }
        public string LastError { get; private set; } = string.Empty;

        public bool IsUsable(DateTime nowUtc, TimeSpan syncInterval, TimeSpan maxAge)
            => HasValidSnapshot(nowUtc, maxAge) && nowUtc - LastAttemptUtc < syncInterval;

        public bool HasValidSnapshot(DateTime nowUtc, TimeSpan maxAge)
            => LastSyncUtc != DateTime.MinValue && nowUtc - LastSyncUtc <= maxAge;

        public DateTime Estimate(DateTime currentSystemLocal)
            => PlcBaseLocal + (currentSystemLocal - SystemBaseLocal);

        public void Update(DateTime plcBaseLocal, DateTime systemBaseLocal, DateTime syncUtc)
        {
            PlcBaseLocal = plcBaseLocal;
            SystemBaseLocal = systemBaseLocal;
            LastSyncUtc = syncUtc;
            LastAttemptUtc = syncUtc;
            LastError = string.Empty;
        }

        public void RegisterFailure(DateTime attemptUtc, string message)
        {
            LastAttemptUtc = attemptUtc;
            LastError = message;
        }
    }

    private sealed class OpcConnectionLostException : Exception
    {
        public OpcConnectionLostException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    private sealed class MockTagReader : ITagReader
    {
        private readonly Random _random = new();
        private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

        public Task<object?> ReadTagValueAsync(string tagId, DataTagConfig? tagConfig, CancellationToken cancellationToken)
        {
            var key = !string.IsNullOrWhiteSpace(tagConfig?.Alias) ? tagConfig.Alias : tagId;
            if (!_values.ContainsKey(key))
            {
                _values[key] = 0;
            }

            var current = _values[key];
            object? next = current;
            var text = tagConfig?.LegacyAddress ?? tagConfig?.TagId ?? tagId;
            if (text.Contains("X", StringComparison.OrdinalIgnoreCase))
            {
                next = _random.Next(0, 10) > 7 ? 1 : 0;
            }
            else if (text.Contains("INT", StringComparison.OrdinalIgnoreCase))
            {
                next = _random.Next(100, 2500);
            }
            else
            {
                next = _random.NextDouble() * 100;
            }

            _values[key] = next;
            return Task.FromResult<object?>(next);
        }
    }

    private static bool TryResolveDirectNodeId(string rawTagId, out NodeId? nodeId)
    {
        nodeId = null;
        if (string.IsNullOrWhiteSpace(rawTagId))
        {
            return false;
        }

        try
        {
            var parsed = NodeId.Parse(rawTagId.Trim());
            if (parsed == null || NodeId.IsNull(parsed))
            {
                return false;
            }

            nodeId = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
