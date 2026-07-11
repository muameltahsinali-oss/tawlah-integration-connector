using Microsoft.Data.SqlClient;
using TIC.Core.Abstractions;

namespace TIC.Speedo;

public sealed class SpeedoDriver : IDriver
{
    public string DriverId => "speedo";
    public string DisplayName => "Speedo IraqSoft";
    public DriverCapabilities Capabilities { get; } = new();

    private readonly ISchemaDiscoveryService _discovery;
    private DatabaseMetadata? _cachedMetadata;

    public SpeedoDriver(ISchemaDiscoveryService discovery)
    {
        _discovery = discovery;
    }

    public async Task<DriverMetadata> DiscoverAsync(DriverContext context, CancellationToken cancellationToken = default)
    {
        _cachedMetadata = await _discovery.DiscoverAsync(context.ConnectionString, context.DatabaseName, cancellationToken);
        return new DriverMetadata
        {
            DriverId = DriverId,
            DisplayName = DisplayName,
            Database = _cachedMetadata
        };
    }

    public async Task<DriverHealth> GetHealthAsync(DriverContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = OpenConnection(context);
            await connection.OpenAsync(cancellationToken);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT 1";
            await cmd.ExecuteScalarAsync(cancellationToken);
            return new DriverHealth { Status = HealthStatus.Healthy, Message = "SQL Server reachable." };
        }
        catch (Exception ex)
        {
            return new DriverHealth { Status = HealthStatus.Unhealthy, Message = ex.Message };
        }
    }

    public async Task<DriverResult<bool>> ValidateAsync(DriverContext context, CancellationToken cancellationToken = default)
    {
        DatabaseMetadata? metadata = context.Metadata;
        if (metadata is null)
        {
            var discovered = await DiscoverAsync(context, cancellationToken);
            metadata = discovered.Database;
        }

        if (metadata?.PreferredExecutionPlan is null || metadata.PreferredExecutionPlan.Strategy == "Blocked")
        {
            return DriverResult<bool>.Fail("compatibility_blocked", "No viable execution path discovered.");
        }

        return DriverResult<bool>.Ok(true);
    }

    public async Task<DriverResult<PosInvoiceResult>> CreateInvoiceAsync(DriverContext context, TawlahOrder order, MappingProfile mapping, CancellationToken cancellationToken = default)
    {
        var metadata = context.Metadata ?? _cachedMetadata ?? (await DiscoverAsync(context, cancellationToken)).Database;
        if (metadata is null)
        {
            return DriverResult<PosInvoiceResult>.Fail("metadata_missing", "Database metadata not available.");
        }

        var plan = metadata.PreferredExecutionPlan;
        if (plan is null || plan.Strategy == "Blocked")
        {
            return DriverResult<PosInvoiceResult>.Fail("execution_blocked", "No execution plan available.");
        }

        await using var connection = OpenConnection(context);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            PosInvoiceResult result;
            if (plan.Strategy == "StoredProcedure" && !string.IsNullOrWhiteSpace(plan.ProcedureName))
            {
                result = await ExecuteStoredProcedureAsync(connection, transaction, plan, order, mapping, cancellationToken);
            }
            else if (plan.Strategy == "DirectSql" && !string.IsNullOrWhiteSpace(plan.HeaderTable) && !string.IsNullOrWhiteSpace(plan.DetailTable))
            {
                result = await ExecuteDirectSqlAsync(connection, transaction, plan, order, mapping, metadata, cancellationToken);
            }
            else
            {
                return DriverResult<PosInvoiceResult>.Fail("unsupported_plan", $"Unsupported execution strategy {plan.Strategy}.");
            }

            if (context.DryRun)
            {
                await transaction.RollbackAsync(cancellationToken);
                result = new PosInvoiceResult { PosReference = $"DRYRUN-{result.PosReference}", ExecutionPath = result.ExecutionPath };
            }
            else
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return DriverResult<PosInvoiceResult>.Ok(result);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            return DriverResult<PosInvoiceResult>.Fail("sql_execution_failed", ex.Message);
        }
    }

    private static SqlConnection OpenConnection(DriverContext context)
    {
        var builder = new SqlConnectionStringBuilder(context.ConnectionString);
        if (!string.IsNullOrWhiteSpace(context.DatabaseName))
        {
            builder.InitialCatalog = context.DatabaseName;
        }

        return new SqlConnection(builder.ConnectionString);
    }

    private static async Task<PosInvoiceResult> ExecuteStoredProcedureAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        ExecutionPlan plan,
        TawlahOrder order,
        MappingProfile mapping,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandType = System.Data.CommandType.StoredProcedure;
        cmd.CommandText = $"[{plan.ProcedureSchema}].[{plan.ProcedureName}]";
        cmd.CommandTimeout = 60;

        cmd.Parameters.AddWithValue("@CustomerName", order.CustomerName);
        cmd.Parameters.AddWithValue("@Phone", order.Phone ?? string.Empty);
        cmd.Parameters.AddWithValue("@Total", order.Total ?? order.Items.Sum(i => i.LineTotal ?? 0));
        cmd.Parameters.AddWithValue("@Notes", order.CustomerNote ?? string.Empty);
        cmd.Parameters.AddWithValue("@TawlahOrderId", order.Id);

        var output = new SqlParameter("@PosReference", System.Data.SqlDbType.NVarChar, 128)
        {
            Direction = System.Data.ParameterDirection.Output
        };
        cmd.Parameters.Add(output);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        var reference = output.Value?.ToString();
        if (string.IsNullOrWhiteSpace(reference))
        {
            reference = $"SP-{order.Id}-{DateTime.UtcNow:yyyyMMddHHmmss}";
        }

        return new PosInvoiceResult { PosReference = reference, ExecutionPath = "StoredProcedure" };
    }

    private static async Task<PosInvoiceResult> ExecuteDirectSqlAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        ExecutionPlan plan,
        TawlahOrder order,
        MappingProfile mapping,
        DatabaseMetadata metadata,
        CancellationToken cancellationToken)
    {
        var headerParts = plan.HeaderTable!.Split('.');
        var detailParts = plan.DetailTable!.Split('.');
        var header = metadata.Tables.FirstOrDefault(t => t.Schema == headerParts[0] && t.Name == headerParts[1])
            ?? throw new InvalidOperationException($"Header table {plan.HeaderTable} not found.");
        var detail = metadata.Tables.FirstOrDefault(t => t.Schema == detailParts[0] && t.Name == detailParts[1])
            ?? throw new InvalidOperationException($"Detail table {plan.DetailTable} not found.");

        var headerColumns = ResolveInsertColumns(header, new Dictionary<string, object?>
        {
            ["customer"] = order.CustomerName,
            ["phone"] = order.Phone ?? string.Empty,
            ["total"] = order.Total ?? order.Items.Sum(i => i.LineTotal ?? 0),
            ["note"] = order.CustomerNote ?? string.Empty,
            ["date"] = DateTime.UtcNow
        });

        var headerSql = $"INSERT INTO [{header.Schema}].[{header.Name}] ({string.Join(", ", headerColumns.Keys.Select(c => $"[{c}]"))}) VALUES ({string.Join(", ", headerColumns.Keys.Select((_, i) => $"@h{i}"))}); SELECT CAST(SCOPE_IDENTITY() AS bigint);";
        await using var headerCmd = connection.CreateCommand();
        headerCmd.Transaction = transaction;
        headerCmd.CommandText = headerSql;
        var index = 0;
        foreach (var value in headerColumns.Values)
        {
            headerCmd.Parameters.AddWithValue($"@h{index++}", value ?? DBNull.Value);
        }

        var headerId = (long)(await headerCmd.ExecuteScalarAsync(cancellationToken) ?? 0L);
        var fkColumn = detail.ForeignKeys.FirstOrDefault()?.Columns.FirstOrDefault()
            ?? detail.Columns.FirstOrDefault(c => c.Name.Contains("Invoice", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Bill", StringComparison.OrdinalIgnoreCase))?.Name
            ?? throw new InvalidOperationException("Could not resolve invoice detail foreign key.");

        var lineNo = 0;
        foreach (var line in order.Items)
        {
            lineNo++;
            var detailColumns = ResolveInsertColumns(detail, new Dictionary<string, object?>
            {
                [fkColumn.ToLowerInvariant()] = headerId,
                ["product"] = mapping.ProductMappings.GetValueOrDefault((line.ItemId ?? lineNo).ToString()) ?? line.ItemId?.ToString() ?? line.Name,
                ["qty"] = line.Quantity,
                ["quantity"] = line.Quantity,
                ["total"] = line.LineTotal ?? 0,
                ["price"] = line.UnitPrice ?? 0,
                ["name"] = line.Name
            });

            await using var detailCmd = connection.CreateCommand();
            detailCmd.Transaction = transaction;
            detailCmd.CommandText = $"INSERT INTO [{detail.Schema}].[{detail.Name}] ({string.Join(", ", detailColumns.Keys.Select(c => $"[{c}]"))}) VALUES ({string.Join(", ", detailColumns.Keys.Select((_, i) => $"@d{i}"))})";
            index = 0;
            foreach (var value in detailColumns.Values)
            {
                detailCmd.Parameters.AddWithValue($"@d{index++}", value ?? DBNull.Value);
            }

            await detailCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        return new PosInvoiceResult
        {
            PosReference = $"SQL-{headerId}",
            ExecutionPath = "DirectSql"
        };
    }

    private static Dictionary<string, object?> ResolveInsertColumns(SchemaObject table, Dictionary<string, object?> semanticValues)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in table.Columns.Where(c => !c.IsIdentity))
        {
            var normalized = column.Name.ToLowerInvariant();
            var match = semanticValues.FirstOrDefault(kv => normalized.Contains(kv.Key, StringComparison.Ordinal));
            if (!string.IsNullOrEmpty(match.Key))
            {
                result[column.Name] = match.Value;
            }
        }

        if (result.Count == 0)
        {
            throw new InvalidOperationException($"Could not map order fields to table {table.Schema}.{table.Name}.");
        }

        return result;
    }
}
