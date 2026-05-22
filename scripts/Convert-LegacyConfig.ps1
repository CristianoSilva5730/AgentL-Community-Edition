param(
    [Parameter(Mandatory = $true)]
    [string]$LegacyConfig,
    [Parameter(Mandatory = $true)]
    [string]$OutputConfig
)

$ErrorActionPreference = 'Stop'

$legacy = Get-Content $LegacyConfig -Raw | ConvertFrom-Json

$connectionString = if ($legacy.sql_writer.db_user -and $legacy.sql_writer.db_password) {
    "Server=$($legacy.sql_writer.db_server);Database=$($legacy.sql_writer.db_name);User ID=$($legacy.sql_writer.db_user);Password=$($legacy.sql_writer.db_password);TrustServerCertificate=True;Encrypt=False"
} else {
    "Server=$($legacy.sql_writer.db_server);Database=$($legacy.sql_writer.db_name);Integrated Security=true;TrustServerCertificate=True;Encrypt=False"
}

$events = @()
foreach ($ev in $legacy.complex_events) {
    $trigger = [ordered]@{
        type = $ev.trigger.type
        tagId = $ev.trigger.tag_id
        triggerValue = $ev.trigger.trigger_value
        triggerCondition = if ($ev.trigger.trigger_condition) { $ev.trigger.trigger_condition } else { 'equals' }
        pollingIntervalMs = if ($ev.trigger.polling_interval_ms) { [int]$ev.trigger.polling_interval_ms } else { 1000 }
        delayMs = if ($ev.trigger.delay_ms) { [int]$ev.trigger.delay_ms } else { 0 }
        logicOperator = if ($ev.trigger.logic_operator) { $ev.trigger.logic_operator } else { 'AND' }
        tagConditions = @($ev.trigger.tag_conditions)
        timeType = if ($ev.trigger.time_type) { $ev.trigger.time_type } else { 'daily' }
        triggerTime = $ev.trigger.trigger_time
        triggerDays = @($ev.trigger.trigger_days)
        triggerDay = $ev.trigger.trigger_day
        shiftId = $ev.trigger.shift_id
    }

    $events += [ordered]@{
        eventId = $ev.event_id
        description = $ev.description
        isActive = [bool]$ev.is_active
        targetTable = $ev.target_table
        trigger = $trigger
        dataTags = @($ev.data_tags)
        columnMapping = @($ev.column_mapping)
    }
}

$newConfig = [ordered]@{
    agentL = [ordered]@{
        opc = [ordered]@{
            serverUrl = $legacy.opc_client.server_url
            connectRetrySeconds = 5
            readTimeoutSeconds = 10
        }
        sql = [ordered]@{
            connectionString = $connectionString
            checkIntervalSeconds = [int]$legacy.sql_writer.check_interval_s
            autoCreateColumns = $true
        }
        queue = [ordered]@{
            databasePath = "%ProgramData%\AgentL\data\queue.db"
            maxBatchSize = 100
            retentionDays = 15
        }
        worker = [ordered]@{
            idleDelayMs = 250
            healthLogSeconds = 30
            cooldownMs = 300
        }
        gui = [ordered]@{
            theme = if ($legacy.gui.theme) { $legacy.gui.theme } else { 'default' }
            autoRefreshIntervalMs = if ($legacy.gui.auto_refresh_interval) { [int]$legacy.gui.auto_refresh_interval } else { 5000 }
        }
        shifts = @($legacy.shifts)
        events = $events
    }
}

$newConfig | ConvertTo-Json -Depth 20 | Set-Content -Path $OutputConfig -Encoding UTF8
Write-Host "Configuração convertida para $OutputConfig" -ForegroundColor Green
