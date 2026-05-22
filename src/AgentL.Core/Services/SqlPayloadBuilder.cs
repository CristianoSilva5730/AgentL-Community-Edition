using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AgentL.Core.Configuration;
using AgentL.Core.Models;

namespace AgentL.Core.Services;

public sealed class SqlPayloadBuilder
{
    public OpcSnapshot Build(ComplexEventConfig eventConfig, Dictionary<string, object?> tagValues, DateTime eventTime, DateTime systemTime, DateTime? plcTime)
    {
        var payload = new Dictionary<string, object?>();

        foreach (var mapping in eventConfig.ColumnMapping)
        {
            if (string.IsNullOrWhiteSpace(mapping.TargetColumn))
            {
                continue;
            }

            if (string.Equals(mapping.SourceType, "auto_increment", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            payload[mapping.TargetColumn] = ResolveSourceValue(mapping.SourceType, mapping.SourceAlias, mapping.StaticValue, mapping.Formula, eventConfig, tagValues, eventTime, systemTime, plcTime);
        }

        var matchCriteria = new Dictionary<string, object?>();
        foreach (var criterion in eventConfig.Persistence.MatchCriteria)
        {
            if (string.IsNullOrWhiteSpace(criterion.TargetColumn))
            {
                continue;
            }

            matchCriteria[criterion.TargetColumn] = ResolveSourceValue(criterion.SourceType, criterion.SourceAlias, criterion.StaticValue, null, eventConfig, tagValues, eventTime, systemTime, plcTime);
        }

        return new OpcSnapshot
        {
            EventId = eventConfig.EventId,
            TargetTable = eventConfig.TargetTable,
            Values = payload,
            OperationType = NormalizeOperationType(eventConfig.Persistence.OperationType),
            MatchCriteria = matchCriteria,
            LimitToSingleRow = eventConfig.Persistence.LimitToSingleRow,
            OrderBy = string.IsNullOrWhiteSpace(eventConfig.Persistence.OrderBy) ? "ID DESC" : eventConfig.Persistence.OrderBy,
            InsertIfNotFound = eventConfig.Persistence.InsertIfNotFound || string.Equals(eventConfig.Persistence.OperationType, "upsert", StringComparison.OrdinalIgnoreCase),
            TimestampUtc = eventTime
        };
    }

    private static string NormalizeOperationType(string? operationType) => (operationType ?? "insert").Trim().ToLowerInvariant() switch
    {
        "close_open" => "update",
        "update_open" => "update",
        "update_by_match" => "update",
        var value when string.IsNullOrWhiteSpace(value) => "insert",
        var value => value
    };

    private static object? ResolveSourceValue(string? sourceType, string? sourceAlias, string? staticValue, string? formula, ComplexEventConfig eventConfig, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, DateTime systemTime, DateTime? plcTime)
        => (sourceType ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "static" or "static_value" => staticValue,
            "event_timestamp" => eventTime,
            "system_timestamp" => systemTime,
            "plc_timestamp" => plcTime,
            "event_timestamp_utc" => DateTime.UtcNow,
            "event_id" => eventConfig.EventId,
            "target_table" => eventConfig.TargetTable,
            "tag_value" when !string.IsNullOrWhiteSpace(sourceAlias) && TryGetTagValue(tagValues, sourceAlias, out var value) => value,
            "calculation" or "formula" => EvaluateFormula(formula, tagValues, eventTime, eventConfig, systemTime, plcTime),
            _ => null
        };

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

    private static object? EvaluateFormula(string? formula, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, ComplexEventConfig eventConfig, DateTime? systemTime = null, DateTime? plcTime = null)
    {
        if (string.IsNullOrWhiteSpace(formula))
        {
            return null;
        }

        var expression = formula.Trim();

        if (TryEvaluateFunction(expression, tagValues, eventTime, eventConfig, systemTime ?? GetOperationalNow(), plcTime, out var functionResult))
        {
            return functionResult;
        }

        if (TryResolveToken(expression, tagValues, eventTime, eventConfig, systemTime ?? GetOperationalNow(), plcTime, out var tokenValue))
        {
            return tokenValue;
        }

        var numericExpression = ReplaceNumericTokens(expression, tagValues, eventTime, eventConfig, systemTime ?? GetOperationalNow(), plcTime);
        try
        {
            using var table = new DataTable();
            var result = table.Compute(numericExpression, string.Empty);
            return result is DBNull ? null : result;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryEvaluateFunction(string expression, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, ComplexEventConfig eventConfig, DateTime systemTime, DateTime? plcTime, out object? result)
    {
        result = null;
        var openIndex = expression.IndexOf('(');
        if (openIndex <= 0 || !expression.EndsWith(')'))
        {
            return false;
        }

        var functionName = expression[..openIndex].Trim().ToLowerInvariant();
        var inner = expression.Substring(openIndex + 1, expression.Length - openIndex - 2);
        var args = SplitArguments(inner);

        switch (functionName)
        {
            case "add_minutes":
                return TryEvaluateDateOffset(args, tagValues, eventTime, eventConfig, systemTime, plcTime, TimeUnit.Minutes, out result);
            case "add_hours":
                return TryEvaluateDateOffset(args, tagValues, eventTime, eventConfig, systemTime, plcTime, TimeUnit.Hours, out result);
            case "add_days":
                return TryEvaluateDateOffset(args, tagValues, eventTime, eventConfig, systemTime, plcTime, TimeUnit.Days, out result);
            case "concat":
                result = string.Concat(args.Select(arg => Convert.ToString(EvaluateFormula(arg, tagValues, eventTime, eventConfig, systemTime, plcTime), CultureInfo.InvariantCulture) ?? string.Empty));
                return true;
            case "upper":
                if (args.Count != 1)
                {
                    return false;
                }
                result = (Convert.ToString(EvaluateFormula(args[0], tagValues, eventTime, eventConfig, systemTime, plcTime), CultureInfo.InvariantCulture) ?? string.Empty).ToUpperInvariant();
                return true;
            case "lower":
                if (args.Count != 1)
                {
                    return false;
                }
                result = (Convert.ToString(EvaluateFormula(args[0], tagValues, eventTime, eventConfig, systemTime, plcTime), CultureInfo.InvariantCulture) ?? string.Empty).ToLowerInvariant();
                return true;
            case "coalesce":
                foreach (var arg in args)
                {
                    var value = EvaluateFormula(arg, tagValues, eventTime, eventConfig, systemTime, plcTime);
                    if (value is not null && value is not DBNull)
                    {
                        var text = value as string;
                        if (!string.IsNullOrWhiteSpace(text) || value is not string)
                        {
                            result = value;
                            return true;
                        }
                    }
                }
                result = null;
                return true;
            default:
                return false;
        }
    }

    private static bool TryEvaluateDateOffset(IReadOnlyList<string> args, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, ComplexEventConfig eventConfig, DateTime systemTime, DateTime? plcTime, TimeUnit unit, out object? result)
    {
        result = null;
        if (args.Count != 2)
        {
            return false;
        }

        var baseValue = EvaluateFormula(args[0], tagValues, eventTime, eventConfig, systemTime, plcTime);
        if (!TryConvertToDateTime(baseValue, out var baseTime))
        {
            return false;
        }

        var offsetValue = EvaluateFormula(args[1], tagValues, eventTime, eventConfig, systemTime, plcTime);
        var offset = ConvertToDecimal(offsetValue);
        if (!offset.HasValue)
        {
            return false;
        }

        result = unit switch
        {
            TimeUnit.Minutes => baseTime.AddMinutes((double)offset.Value),
            TimeUnit.Hours => baseTime.AddHours((double)offset.Value),
            TimeUnit.Days => baseTime.AddDays((double)offset.Value),
            _ => baseTime
        };
        return true;
    }

    private static string ReplaceNumericTokens(string expression, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, ComplexEventConfig eventConfig, DateTime systemTime, DateTime? plcTime)
    {
        return Regex.Replace(expression, @"\b[A-Za-z_][A-Za-z0-9_]*\b", match =>
        {
            var token = match.Value;
            if (!TryResolveToken(token, tagValues, eventTime, eventConfig, systemTime, plcTime, out var resolved))
            {
                return token;
            }

            var number = ConvertToDecimal(resolved);
            return number?.ToString(CultureInfo.InvariantCulture) ?? "0";
        });
    }

    private static bool TryResolveToken(string token, IReadOnlyDictionary<string, object?> tagValues, DateTime eventTime, ComplexEventConfig eventConfig, DateTime systemTime, DateTime? plcTime, out object? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var trimmed = token.Trim();
        if (TryParseQuotedString(trimmed, out var quoted))
        {
            value = quoted;
            return true;
        }

        if (decimal.TryParse(trimmed, NumberStyles.Any, CultureInfo.InvariantCulture, out var number))
        {
            value = number;
            return true;
        }

        if (bool.TryParse(trimmed, out var boolean))
        {
            value = boolean;
            return true;
        }

        if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var explicitDate))
        {
            value = explicitDate;
            return true;
        }

        switch (trimmed.ToLowerInvariant())
        {
            case "event_timestamp":
                value = eventTime;
                return true;
            case "event_timestamp_utc":
                value = DateTime.UtcNow;
                return true;
            case "now":
                value = systemTime;
                return true;
            case "system_timestamp":
                value = systemTime;
                return true;
            case "plc_timestamp":
                value = plcTime;
                return true;
            case "now_utc":
                value = DateTime.UtcNow;
                return true;
            case "event_id":
                value = eventConfig.EventId;
                return true;
            case "target_table":
                value = eventConfig.TargetTable;
                return true;
        }

        if (TryGetTagValue(tagValues, trimmed, out var tagValue))
        {
            value = tagValue;
            return true;
        }

        return false;
    }

    private static bool TryGetTagValue(IReadOnlyDictionary<string, object?> tagValues, string alias, out object? value)
    {
        if (tagValues.TryGetValue(alias, out value))
        {
            return true;
        }

        foreach (var item in tagValues)
        {
            if (string.Equals(item.Key, alias, StringComparison.OrdinalIgnoreCase))
            {
                value = item.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private static bool TryParseQuotedString(string token, out string value)
    {
        value = string.Empty;
        if (token.Length < 2)
        {
            return false;
        }

        var first = token[0];
        var last = token[^1];
        if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
        {
            value = token[1..^1];
            return true;
        }

        return false;
    }

    private static bool TryConvertToDateTime(object? value, out DateTime result)
    {
        switch (value)
        {
            case DateTime dateTime:
                result = dateTime;
                return true;
            case DateTimeOffset dateTimeOffset:
                result = dateTimeOffset.DateTime;
                return true;
            default:
                var text = Convert.ToString(value, CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                {
                    result = parsed;
                    return true;
                }
                result = default;
                return false;
        }
    }

    private static List<string> SplitArguments(string input)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(input))
        {
            return result;
        }

        var builder = new StringBuilder();
        var depth = 0;
        char quote = '\0';

        foreach (var ch in input)
        {
            if (quote != '\0')
            {
                builder.Append(ch);
                if (ch == quote)
                {
                    quote = '\0';
                }
                continue;
            }

            if (ch == '\'' || ch == '"')
            {
                quote = ch;
                builder.Append(ch);
                continue;
            }

            if (ch == '(')
            {
                depth++;
                builder.Append(ch);
                continue;
            }

            if (ch == ')')
            {
                depth--;
                builder.Append(ch);
                continue;
            }

            if (ch == ',' && depth == 0)
            {
                result.Add(builder.ToString().Trim());
                builder.Clear();
                continue;
            }

            builder.Append(ch);
        }

        if (builder.Length > 0)
        {
            result.Add(builder.ToString().Trim());
        }

        return result;
    }

    private static decimal? ConvertToDecimal(object? value)
    {
        if (value is null or DBNull)
        {
            return null;
        }

        return decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    private enum TimeUnit
    {
        Minutes,
        Hours,
        Days
    }
}
