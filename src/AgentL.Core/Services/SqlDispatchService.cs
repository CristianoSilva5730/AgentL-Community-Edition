using System.Text.Json;
using AgentL.Core.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace AgentL.Core.Services;

public sealed class SqlDispatchService
{
    private readonly string _connectionString;
    private readonly bool _autoCreateColumns;
    private readonly ILogger<SqlDispatchService> _logger;

    public SqlDispatchService(string connectionString, bool autoCreateColumns, ILogger<SqlDispatchService> logger)
    {
        _connectionString = connectionString;
        _autoCreateColumns = autoCreateColumns;
        _logger = logger;
    }

    public async Task WriteAsync(string tableName, string payloadJson, CancellationToken cancellationToken)
    {
        var snapshot = TryDeserializeEnvelope(payloadJson, tableName);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        if (_autoCreateColumns)
        {
            await EnsureTableAsync(connection, snapshot.TargetTable, snapshot.Values, snapshot.MatchCriteria, cancellationToken);
        }

        var operationType = NormalizeOperationType(snapshot.OperationType);
        switch (operationType)
        {
            case "insert":
                await InsertAsync(connection, snapshot.TargetTable, snapshot.Values, cancellationToken);
                return;
            case "update":
                await UpdateWithOptionalInsertAsync(connection, snapshot, cancellationToken);
                return;
            case "upsert":
                await UpdateWithOptionalInsertAsync(connection, snapshot with { InsertIfNotFound = true }, cancellationToken);
                return;
            default:
                throw new InvalidOperationException($"Operação SQL desconhecida: {snapshot.OperationType}");
        }
    }

    private async Task UpdateWithOptionalInsertAsync(SqlConnection connection, DispatchEnvelope snapshot, CancellationToken cancellationToken)
    {
        var affected = await UpdateAsync(connection, snapshot.TargetTable, snapshot.Values, snapshot.MatchCriteria, snapshot.LimitToSingleRow, snapshot.OrderBy, cancellationToken);
        if (affected == 0)
        {
            if (!snapshot.InsertIfNotFound)
            {
                throw new InvalidOperationException($"Nenhum registro localizado para atualização na tabela '{snapshot.TargetTable}'.");
            }

            await InsertAsync(connection, snapshot.TargetTable, snapshot.Values, cancellationToken);
            _logger.LogInformation("Nenhum registro encontrado em {Table}. Upsert executou insert.", snapshot.TargetTable);
        }
    }

    private async Task InsertAsync(SqlConnection connection, string tableName, Dictionary<string, object?> payload, CancellationToken cancellationToken)
    {
        var columns = payload.Keys.Where(k => !string.Equals(k, "ID", StringComparison.OrdinalIgnoreCase)).ToList();
        if (columns.Count == 0)
        {
            throw new InvalidOperationException($"Evento para tabela '{tableName}' não possui colunas para inserir.");
        }

        var parameterNames = columns.Select((_, i) => $"@p{i}").ToList();
        var sql = $"INSERT INTO [{tableName}] ({string.Join(", ", columns.Select(c => $"[{c}]"))}) VALUES ({string.Join(", ", parameterNames)})";

        await using var command = new SqlCommand(sql, connection);
        for (var i = 0; i < columns.Count; i++)
        {
            var normalizedValue = NormalizeDbValue(payload[columns[i]]);
            _logger.LogDebug("Insert SQL em {Table}. Campo={Column}; Tipo={Type}", tableName, columns[i], normalizedValue is DBNull ? "DBNull" : normalizedValue.GetType().FullName);
            command.Parameters.AddWithValue(parameterNames[i], normalizedValue);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<int> UpdateAsync(SqlConnection connection, string tableName, Dictionary<string, object?> payload, Dictionary<string, object?> matchCriteria, bool limitToSingleRow, string? orderBy, CancellationToken cancellationToken)
    {
        if (matchCriteria.Count == 0)
        {
            throw new InvalidOperationException($"Evento de atualização para '{tableName}' precisa de matchCriteria.");
        }

        var setColumns = payload.Keys.Where(k => !string.Equals(k, "ID", StringComparison.OrdinalIgnoreCase)).ToList();
        if (setColumns.Count == 0)
        {
            throw new InvalidOperationException($"Evento de atualização para '{tableName}' não possui colunas de SET.");
        }

        await using var command = new SqlCommand();
        command.Connection = connection;

        var setClauses = new List<string>();
        for (var i = 0; i < setColumns.Count; i++)
        {
            var parameterName = $"@set{i}";
            setClauses.Add($"[{setColumns[i]}] = {parameterName}");
            command.Parameters.AddWithValue(parameterName, NormalizeDbValue(payload[setColumns[i]]));
        }

        var whereClauses = new List<string>();
        var criteriaColumns = matchCriteria.Keys.ToList();
        for (var i = 0; i < criteriaColumns.Count; i++)
        {
            var parameterName = $"@where{i}";
            whereClauses.Add($"[{criteriaColumns[i]}] = {parameterName}");
            command.Parameters.AddWithValue(parameterName, NormalizeDbValue(matchCriteria[criteriaColumns[i]]));
        }

        if (limitToSingleRow)
        {
            var safeOrderBy = SanitizeOrderBy(orderBy);
            command.CommandText = $@";WITH target AS (
    SELECT TOP (1) *
    FROM [{tableName}]
    WHERE {string.Join(" AND ", whereClauses)}
    ORDER BY {safeOrderBy}
)
UPDATE target
SET {string.Join(", ", setClauses)};";
        }
        else
        {
            command.CommandText = $@"UPDATE [{tableName}]
SET {string.Join(", ", setClauses)}
WHERE {string.Join(" AND ", whereClauses)};";
        }

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task EnsureTableAsync(SqlConnection connection, string tableName, Dictionary<string, object?> payload, Dictionary<string, object?> matchCriteria, CancellationToken cancellationToken)
    {
        var createSql = $@"
IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[{tableName}]') AND type = N'U')
BEGIN
    CREATE TABLE [dbo].[{tableName}] ([ID] INT IDENTITY(1,1) PRIMARY KEY)
END";

        await using (var createCommand = new SqlCommand(createSql, connection))
        {
            await createCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var column in payload.Keys.Concat(matchCriteria.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Where(k => !string.Equals(k, "ID", StringComparison.OrdinalIgnoreCase)))
        {
            var value = payload.TryGetValue(column, out var payloadValue)
                ? payloadValue
                : matchCriteria.TryGetValue(column, out var matchValue)
                    ? matchValue
                    : null;
            var type = InferSqlType(value);
            var alterSql = $@"
IF COL_LENGTH('{tableName}', '{column}') IS NULL
BEGIN
    ALTER TABLE [dbo].[{tableName}] ADD [{column}] {type} NULL
END";

            await using var alterCommand = new SqlCommand(alterSql, connection);
            await alterCommand.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static DispatchEnvelope TryDeserializeEnvelope(string payloadJson, string fallbackTableName)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<OpcSnapshot>(payloadJson);
            if (snapshot is not null && snapshot.Values is not null)
            {
                return new DispatchEnvelope(
                    snapshot.EventId,
                    string.IsNullOrWhiteSpace(snapshot.TargetTable) ? fallbackTableName : snapshot.TargetTable,
                    NormalizeDictionary(snapshot.Values),
                    NormalizeOperationType(snapshot.OperationType),
                    NormalizeDictionary(snapshot.MatchCriteria ?? []),
                    snapshot.LimitToSingleRow,
                    string.IsNullOrWhiteSpace(snapshot.OrderBy) ? "ID DESC" : snapshot.OrderBy,
                    snapshot.InsertIfNotFound);
            }
        }
        catch
        {
        }

        var payload = JsonSerializer.Deserialize<Dictionary<string, object?>>(payloadJson)
            ?? throw new InvalidOperationException("Payload vazio.");

        return new DispatchEnvelope(string.Empty, fallbackTableName, NormalizeDictionary(payload), "insert", [], true, "ID DESC", false);
    }

    private static string NormalizeOperationType(string? operationType) => (operationType ?? "insert").Trim().ToLowerInvariant() switch
    {
        "close_open" => "update",
        "update_open" => "update",
        "update_by_match" => "update",
        var value when string.IsNullOrWhiteSpace(value) => "insert",
        var value => value
    };

    private static string SanitizeOrderBy(string? orderBy)
    {
        if (string.IsNullOrWhiteSpace(orderBy))
        {
            return "[ID] DESC";
        }

        var parts = orderBy.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sanitized = new List<string>();
        foreach (var part in parts)
        {
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tokens.Length == 0)
            {
                continue;
            }

            var column = tokens[0].Replace("[", string.Empty).Replace("]", string.Empty);
            if (!column.All(ch => char.IsLetterOrDigit(ch) || ch == '_'))
            {
                continue;
            }

            var direction = tokens.Length > 1 && string.Equals(tokens[1], "ASC", StringComparison.OrdinalIgnoreCase) ? "ASC" : "DESC";
            sanitized.Add($"[{column}] {direction}");
        }

        return sanitized.Count == 0 ? "[ID] DESC" : string.Join(", ", sanitized);
    }

    private static string InferSqlType(object? value)
    {
        var normalized = NormalizeDbValue(value);
        return normalized switch
        {
            DBNull => "NVARCHAR(255)",
            int => "INT",
            long => "BIGINT",
            decimal => "DECIMAL(18,4)",
            double => "FLOAT",
            float => "REAL",
            bool => "BIT",
            DateTime => "DATETIME2",
            Guid => "UNIQUEIDENTIFIER",
            _ => "NVARCHAR(255)"
        };
    }

    private static Dictionary<string, object?> NormalizeDictionary(Dictionary<string, object?> values)
    {
        return values.ToDictionary(pair => pair.Key, pair => NormalizeForEnvelope(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    private static object? NormalizeForEnvelope(object? value)
    {
        var normalized = NormalizeDbValue(value);
        return normalized is DBNull ? null : normalized;
    }

    private static object NormalizeDbValue(object? value)
    {
        if (value is null)
        {
            return DBNull.Value;
        }

        if (value is JsonElement jsonElement)
        {
            return NormalizeJsonElement(jsonElement);
        }

        return value;
    }

    private static object NormalizeJsonElement(JsonElement json)
    {
        return json.ValueKind switch
        {
            JsonValueKind.Null => DBNull.Value,
            JsonValueKind.Undefined => DBNull.Value,
            JsonValueKind.String => NormalizeJsonString(json),
            JsonValueKind.Number when json.TryGetInt32(out var i) => i,
            JsonValueKind.Number when json.TryGetInt64(out var l) => l,
            JsonValueKind.Number when json.TryGetDecimal(out var dec) => dec,
            JsonValueKind.Number when json.TryGetDouble(out var dbl) => dbl,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => json.GetRawText(),
            JsonValueKind.Object => json.GetRawText(),
            _ => json.GetRawText()
        };
    }

    private static object NormalizeJsonString(JsonElement json)
    {
        if (json.TryGetDateTime(out var dateTime))
        {
            return dateTime;
        }

        if (json.TryGetGuid(out var guid))
        {
            return guid;
        }

        return json.GetString() ?? (object)DBNull.Value;
    }

    private sealed record DispatchEnvelope(
        string EventId,
        string TargetTable,
        Dictionary<string, object?> Values,
        string OperationType,
        Dictionary<string, object?> MatchCriteria,
        bool LimitToSingleRow,
        string OrderBy,
        bool InsertIfNotFound);
}
