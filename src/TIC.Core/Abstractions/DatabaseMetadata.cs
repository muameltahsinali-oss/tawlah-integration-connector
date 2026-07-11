namespace TIC.Core.Abstractions;

public sealed class DatabaseMetadata
{
    public required string ServerVersion { get; init; }
    public required string DatabaseName { get; init; }
    public string? Fingerprint { get; init; }
    public IReadOnlyList<SchemaObject> Tables { get; init; } = Array.Empty<SchemaObject>();
    public IReadOnlyList<SchemaObject> Views { get; init; } = Array.Empty<SchemaObject>();
    public IReadOnlyList<StoredProcedureMetadata> Procedures { get; init; } = Array.Empty<StoredProcedureMetadata>();
    public IReadOnlyList<SemanticMatch> SemanticMatches { get; init; } = Array.Empty<SemanticMatch>();
    public ExecutionPlan? PreferredExecutionPlan { get; init; }
    public DateTimeOffset DiscoveredAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class SchemaObject
{
    public required string Schema { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<ColumnMetadata> Columns { get; init; } = Array.Empty<ColumnMetadata>();
    public IReadOnlyList<string> PrimaryKeyColumns { get; init; } = Array.Empty<string>();
    public IReadOnlyList<ForeignKeyMetadata> ForeignKeys { get; init; } = Array.Empty<ForeignKeyMetadata>();
    public bool HasTriggers { get; init; }
    public double SemanticScore { get; init; }
    public IReadOnlyList<string> SemanticTags { get; init; } = Array.Empty<string>();
}

public sealed class ColumnMetadata
{
    public required string Name { get; init; }
    public required string DataType { get; init; }
    public bool IsNullable { get; init; }
    public bool IsIdentity { get; init; }
}

public sealed class ForeignKeyMetadata
{
    public required string Name { get; init; }
    public required string ReferencedTable { get; init; }
    public required IReadOnlyList<string> Columns { get; init; }
}

public sealed class StoredProcedureMetadata
{
    public required string Schema { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<ParameterMetadata> Parameters { get; init; } = Array.Empty<ParameterMetadata>();
    public IReadOnlyList<string> ReferencedTables { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SemanticTags { get; init; } = Array.Empty<string>();
    public double SemanticScore { get; init; }
}

public sealed class ParameterMetadata
{
    public required string Name { get; init; }
    public required string DataType { get; init; }
    public bool IsOutput { get; init; }
}

public sealed class SemanticMatch
{
    public required string EntityType { get; init; }
    public required string ObjectType { get; init; }
    public required string Schema { get; init; }
    public required string Name { get; init; }
    public double Confidence { get; init; }
}

public sealed class ExecutionPlan
{
    public required string Strategy { get; init; }
    public string? ProcedureSchema { get; init; }
    public string? ProcedureName { get; init; }
    public string? HeaderTable { get; init; }
    public string? DetailTable { get; init; }
    public double Confidence { get; init; }
}

public sealed class CompatibilityReport
{
    public required HealthStatus SqlServerStatus { get; init; }
    public required string SqlServerVersion { get; init; }
    public string? DatabaseName { get; init; }
    public bool DatabaseFound { get; init; }
    public IReadOnlyList<CompatibilityCheck> Checks { get; init; } = Array.Empty<CompatibilityCheck>();
    public double CompatibilityPercent { get; init; }
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class CompatibilityCheck
{
    public required string Name { get; init; }
    public bool Passed { get; init; }
    public double Weight { get; init; }
    public string? Detail { get; init; }
}
