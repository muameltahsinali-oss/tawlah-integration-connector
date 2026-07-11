using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Discovery;

public sealed class SchemaDiscoveryService : ISchemaDiscoveryService
{
    private readonly SemanticScorer _scorer = new();
    private readonly ProcedureAnalyzer _procedureAnalyzer = new();
    private readonly IConnectorConfigurationStore _config;

    public SchemaDiscoveryService(IConnectorConfigurationStore config)
    {
        _config = config;
    }

    public Task<IReadOnlyList<string>> ListSqlInstancesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var instances = SqlClientFactory.Instance.CreateDataSourceEnumerator()?.GetDataSources();
            if (instances is null || instances.Rows.Count == 0)
            {
                return Task.FromResult<IReadOnlyList<string>>(new[] { "(local)", "localhost", ".\\SQLEXPRESS" });
            }

            var list = new List<string>();
            foreach (DataRow row in instances.Rows)
            {
                var server = row["ServerName"]?.ToString() ?? string.Empty;
                var instance = row["InstanceName"]?.ToString();
                list.Add(string.IsNullOrWhiteSpace(instance) ? server : $"{server}\\{instance}");
            }

            return Task.FromResult<IReadOnlyList<string>>(list.Distinct().ToList());
        }
        catch
        {
            return Task.FromResult<IReadOnlyList<string>>(new[] { "(local)", "localhost" });
        }
    }

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(BuildMasterConnectionString(connectionString));
        await connection.OpenAsync(cancellationToken);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT name FROM sys.databases WHERE database_id > 4 AND state_desc = 'ONLINE' ORDER BY name";
        var list = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }

    public async Task<DatabaseMetadata> DiscoverAsync(string connectionString, string? databaseName = null, CancellationToken cancellationToken = default)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (!string.IsNullOrWhiteSpace(databaseName))
        {
            builder.InitialCatalog = databaseName;
        }

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        var version = connection.ServerVersion;
        var dbName = connection.Database;
        var tables = await LoadTablesAsync(connection, cancellationToken);
        var views = await LoadViewsAsync(connection, cancellationToken);
        var procedures = await _procedureAnalyzer.AnalyzeAsync(connection, cancellationToken);
        var semanticMatches = BuildSemanticMatches(tables, procedures);
        var plan = BuildExecutionPlan(tables, procedures);

        var metadata = new DatabaseMetadata
        {
            ServerVersion = version,
            DatabaseName = dbName,
            Fingerprint = ComputeFingerprint(dbName, tables, procedures),
            Tables = tables,
            Views = views,
            Procedures = procedures,
            SemanticMatches = semanticMatches,
            PreferredExecutionPlan = plan,
            DiscoveredAt = DateTimeOffset.UtcNow
        };

        await CacheMetadataAsync(metadata, cancellationToken);
        return metadata;
    }

    private async Task<IReadOnlyList<SchemaObject>> LoadTablesAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var tables = new List<SchemaObject>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT s.name, t.name
            FROM sys.tables t
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            WHERE t.is_ms_shipped = 0
            ORDER BY t.modify_date DESC
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            var columns = await LoadColumnsAsync(connection, schema, name, "TABLE", cancellationToken);
            var tags = _scorer.ScoreTags(name).ToList();
            var score = _scorer.ScoreObject(name, columns.Select(c => c.Name));
            tables.Add(new SchemaObject
            {
                Schema = schema,
                Name = name,
                Columns = columns,
                PrimaryKeyColumns = await LoadPrimaryKeysAsync(connection, schema, name, cancellationToken),
                ForeignKeys = await LoadForeignKeysAsync(connection, schema, name, cancellationToken),
                HasTriggers = await HasTriggersAsync(connection, schema, name, cancellationToken),
                SemanticTags = tags,
                SemanticScore = score
            });
        }

        return tables.OrderByDescending(t => t.SemanticScore).ToList();
    }

    private async Task<IReadOnlyList<SchemaObject>> LoadViewsAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var views = new List<SchemaObject>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT s.name, v.name
            FROM sys.views v
            INNER JOIN sys.schemas s ON v.schema_id = s.schema_id
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            var columns = await LoadColumnsAsync(connection, schema, name, "VIEW", cancellationToken);
            views.Add(new SchemaObject
            {
                Schema = schema,
                Name = name,
                Columns = columns,
                SemanticTags = _scorer.ScoreTags(name).ToList(),
                SemanticScore = _scorer.ScoreObject(name, columns.Select(c => c.Name))
            });
        }

        return views;
    }

    private static async Task<IReadOnlyList<ColumnMetadata>> LoadColumnsAsync(SqlConnection connection, string schema, string name, string type, CancellationToken cancellationToken)
    {
        var list = new List<ColumnMetadata>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT c.name, ty.name, c.is_nullable, c.is_identity
            FROM sys.columns c
            INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
            INNER JOIN sys.objects o ON c.object_id = o.object_id
            INNER JOIN sys.schemas s ON o.schema_id = s.schema_id
            WHERE s.name = @schema AND o.name = @name AND o.type_desc = @type
            ORDER BY c.column_id
            """;
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@type", type);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new ColumnMetadata
            {
                Name = reader.GetString(0),
                DataType = reader.GetString(1),
                IsNullable = reader.GetBoolean(2),
                IsIdentity = reader.GetBoolean(3)
            });
        }

        return list;
    }

    private static async Task<IReadOnlyList<string>> LoadPrimaryKeysAsync(SqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        var list = new List<string>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT c.name
            FROM sys.indexes i
            INNER JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            INNER JOIN sys.tables t ON i.object_id = t.object_id
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            WHERE i.is_primary_key = 1 AND s.name = @schema AND t.name = @table
            ORDER BY ic.key_ordinal
            """;
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }

    private static async Task<IReadOnlyList<ForeignKeyMetadata>> LoadForeignKeysAsync(SqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        var list = new List<ForeignKeyMetadata>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT fk.name, rs.name AS ref_table, c.name AS col_name
            FROM sys.foreign_keys fk
            INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
            INNER JOIN sys.tables t ON fk.parent_object_id = t.object_id
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            INNER JOIN sys.tables rt ON fk.referenced_object_id = rt.object_id
            INNER JOIN sys.schemas rs ON rt.schema_id = rs.schema_id
            INNER JOIN sys.columns c ON fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id
            WHERE s.name = @schema AND t.name = @table
            """;
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new ForeignKeyMetadata
            {
                Name = reader.GetString(0),
                ReferencedTable = reader.GetString(1),
                Columns = new[] { reader.GetString(2) }
            });
        }

        return list;
    }

    private static async Task<bool> HasTriggersAsync(SqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(1)
            FROM sys.triggers tr
            INNER JOIN sys.tables t ON tr.parent_id = t.object_id
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            WHERE s.name = @schema AND t.name = @table
            """;
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@table", table);
        var count = (int)(await cmd.ExecuteScalarAsync(cancellationToken) ?? 0);
        return count > 0;
    }

    private IReadOnlyList<SemanticMatch> BuildSemanticMatches(IReadOnlyList<SchemaObject> tables, IReadOnlyList<StoredProcedureMetadata> procedures)
    {
        var entityTypes = new[] { "Invoice", "InvoiceLine", "Customer", "Product", "Payment", "Table", "Captain", "Kitchen", "Inventory" };
        var matches = new List<SemanticMatch>();
        foreach (var entity in entityTypes)
        {
            var match = _scorer.BestMatch(entity, tables, procedures);
            if (match is not null)
            {
                matches.Add(match);
            }
        }

        return matches;
    }

    private static ExecutionPlan? BuildExecutionPlan(IReadOnlyList<SchemaObject> tables, IReadOnlyList<StoredProcedureMetadata> procedures)
    {
        var invoiceProc = procedures
            .Where(p => p.SemanticTags.Contains("Invoice") || p.SemanticTags.Contains("Bill") || p.SemanticTags.Contains("Sale"))
            .OrderByDescending(p => p.SemanticScore)
            .FirstOrDefault();

        if (invoiceProc is not null && invoiceProc.SemanticScore >= 0.55)
        {
            return new ExecutionPlan
            {
                Strategy = "StoredProcedure",
                ProcedureSchema = invoiceProc.Schema,
                ProcedureName = invoiceProc.Name,
                Confidence = invoiceProc.SemanticScore
            };
        }

        var header = tables.FirstOrDefault(t => t.SemanticTags.Contains("Invoice"));
        var detail = tables.FirstOrDefault(t => t.SemanticTags.Contains("InvoiceLine"));
        if (header is not null && detail is not null)
        {
            return new ExecutionPlan
            {
                Strategy = "DirectSql",
                HeaderTable = $"{header.Schema}.{header.Name}",
                DetailTable = $"{detail.Schema}.{detail.Name}",
                Confidence = Math.Min(header.SemanticScore, detail.SemanticScore)
            };
        }

        return new ExecutionPlan { Strategy = "Blocked", Confidence = 0 };
    }

    private async Task CacheMetadataAsync(DatabaseMetadata metadata, CancellationToken cancellationToken)
    {
        var dir = Path.Combine(_config.DataDirectory, "metadata");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{metadata.Fingerprint ?? "latest"}.json");
        var json = JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json, cancellationToken);
    }

    private static string ComputeFingerprint(string dbName, IReadOnlyList<SchemaObject> tables, IReadOnlyList<StoredProcedureMetadata> procedures)
    {
        var payload = $"{dbName}|{tables.Count}|{procedures.Count}|{string.Join(',', tables.Take(5).Select(t => t.Name))}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash)[..16];
    }

    private static string BuildMasterConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
        return builder.ConnectionString;
    }
}
