using System.Text.RegularExpressions;
using AgentL.Core.Configuration;

namespace AgentL.Core.Services;

public sealed class ConfigValidator
{
    public IReadOnlyList<string> Validate(RootConfig root)
    {
        var issues = new List<string>();
        if (root.AgentL is null)
        {
            issues.Add("Seção agentL ausente.");
            return issues;
        }

        if (string.IsNullOrWhiteSpace(root.AgentL.Opc.ServerUrl))
        {
            issues.Add("OPC serverUrl não informado.");
        }

        if (string.IsNullOrWhiteSpace(root.AgentL.Sql.ConnectionString))
        {
            issues.Add("SQL connectionString não informado.");
        }

        if (root.AgentL.Events.Count == 0)
        {
            issues.Add("Nenhum evento configurado.");
        }


        var globalClock = root.AgentL.PlcClock;
        var hasGlobalPlcClock = !string.IsNullOrWhiteSpace(globalClock.YearTag)
            && !string.IsNullOrWhiteSpace(globalClock.MonthTag)
            && !string.IsNullOrWhiteSpace(globalClock.DayTag)
            && !string.IsNullOrWhiteSpace(globalClock.HourTag)
            && !string.IsNullOrWhiteSpace(globalClock.MinuteTag)
            && !string.IsNullOrWhiteSpace(globalClock.SecondTag);

        foreach (var ev in root.AgentL.Events)
        {
            if (string.IsNullOrWhiteSpace(ev.EventId))
            {
                issues.Add("Existe evento sem eventId.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(ev.TargetTable))
            {
                issues.Add($"Evento '{ev.EventId}' sem targetTable.");
            }

            if (ev.DataTags.Count == 0 && !string.Equals(ev.Trigger.Type, "cyclic", StringComparison.OrdinalIgnoreCase) && !string.Equals(ev.Trigger.Type, "time_based", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add($"Evento '{ev.EventId}' sem dataTags.");
            }

            var operationType = (ev.Persistence.OperationType ?? "insert").Trim().ToLowerInvariant();
            if ((operationType == "update" || operationType == "update_open" || operationType == "update_by_match" || operationType == "close_open" || operationType == "upsert") && ev.Persistence.MatchCriteria.Count == 0)
            {
                issues.Add($"Evento '{ev.EventId}' usa operação SQL '{ev.Persistence.OperationType}' mas não informou persistence.matchCriteria.");
            }

            switch (ev.Trigger.Type.ToLowerInvariant())
            {
                case "tag_change":
                    if (string.IsNullOrWhiteSpace(ev.Trigger.TagId))
                    {
                        issues.Add($"Evento '{ev.EventId}' do tipo tag_change precisa de trigger.tagId.");
                    }
                    break;
                case "multiple_tags":
                    if (ev.Trigger.TagConditions.Count == 0)
                    {
                        issues.Add($"Evento '{ev.EventId}' do tipo multiple_tags precisa de trigger.tagConditions.");
                    }
                    break;
                case "time_based":
                    if (string.Equals(ev.Trigger.TimeType, "shift_end", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ev.Trigger.TimeType, "shift_start", StringComparison.OrdinalIgnoreCase))
                    {
                        if (ev.Trigger.ShiftId is null)
                        {
                            issues.Add($"Evento '{ev.EventId}' usa {ev.Trigger.TimeType} mas não informou shiftId.");
                        }
                    }
                    else if (string.Equals(ev.Trigger.TimeType, "shift_end_all", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(ev.Trigger.TimeType, "shift_start_all", StringComparison.OrdinalIgnoreCase))
                    {
                        // usa todos os turnos habilitados
                    }
                    else if (string.IsNullOrWhiteSpace(ev.Trigger.TriggerTime))
                    {
                        issues.Add($"Evento '{ev.EventId}' usa time_based mas não informou triggerTime.");
                    }

                    if (!string.IsNullOrWhiteSpace(ev.Trigger.TriggerTime) && !Regex.IsMatch(ev.Trigger.TriggerTime, "^\\d{2}:\\d{2}:\\d{2}$"))
                    {
                        issues.Add($"Evento '{ev.EventId}' tem triggerTime fora do padrão HH:MM:SS.");
                    }
                    break;
            }
        }

        return issues;
    }
}
