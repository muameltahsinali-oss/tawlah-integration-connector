using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Discovery;

public sealed class ProcedureAnalyzer
{
    private readonly SemanticScorer _scorer = new();

    public async Task<IReadOnlyList<StoredProcedureMetadata>> AnalyzeAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var procedures = new List<StoredProcedureMetadata>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT s.name AS schema_name, p.name AS proc_name, m.definition
            FROM sys.procedures p
            INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
            LEFT JOIN sys.sql_modules m ON m.object_id = p.object_id
            WHERE p.is_ms_shipped = 0
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            var definition = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var tags = _scorer.ScoreTags(name).Concat(_scorer.ScoreTags(definition)).Distinct().ToList();
            var score = _scorer.ScoreObject(name, ExtractIdentifiers(definition));
            if (tags.Count == 0 && score < 0.35)
            {
                continue;
            }

            procedures.Add(new StoredProcedureMetadata
            {
                Schema = schema,
                Name = name,
                Parameters = await LoadParametersAsync(connection, schema, name, cancellationToken),
                ReferencedTables = ExtractTableReferences(definition),
                SemanticTags = tags,
                SemanticScore = score
            });
        }

        return procedures.OrderByDescending(p => p.SemanticScore).ToList();
    }

    private static async Task<IReadOnlyList<ParameterMetadata>> LoadParametersAsync(SqlConnection connection, string schema, string proc, CancellationToken cancellationToken)
    {
        var list = new List<ParameterMetadata>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT p.name, t.name AS type_name, p.is_output
            FROM sys.parameters p
            INNER JOIN sys.types t ON p.user_type_id = t.user_type_id
            INNER JOIN sys.procedures pr ON p.object_id = pr.object_id
            INNER JOIN sys.schemas s ON pr.schema_id = s.schema_id
            WHERE s.name = @schema AND pr.name = @proc AND p.parameter_id > 0
            ORDER BY p.parameter_id
            """;
        cmd.Parameters.AddWithValue("@schema", schema);
        cmd.Parameters.AddWithValue("@proc", proc);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new ParameterMetadata
            {
                Name = reader.GetString(0),
                DataType = reader.GetString(1),
                IsOutput = reader.GetBoolean(2)
            });
        }

        return list;
    }

    private static IReadOnlyList<string> ExtractTableReferences(string definition)
    {
        if (string.IsNullOrWhiteSpace(definition))
        {
            return Array.Empty<string>();
        }

        var matches = Regex.Matches(definition, @"(?i)(?:FROM|JOIN|INTO|UPDATE)\s+([\[\]\w\.]+)", RegexOptions.Multiline);
        return matches.Select(m => m.Groups[1].Value.Trim('[', ']')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<string> ExtractIdentifiers(string definition)
    {
        return ExtractTableReferences(definition);
    }
}
