using System.Text.RegularExpressions;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Discovery;

public sealed class SemanticScorer
{
    private static readonly (string Tag, string[] Tokens, double Weight)[] Rules =
    {
        ("Invoice", new[] { "invoice", "inv", "bill", "sale", "sales", "order", "فاتورة", "فاتوره", "فواتير", "billhdr", "invoicehdr" }, 1.0),
        ("InvoiceLine", new[] { "detail", "dtl", "line", "lines", "item", "items", "تفاصيل", "صنف", "اصناف", "invoicedtl", "billdtl" }, 0.95),
        ("Customer", new[] { "customer", "client", "guest", "زبون", "زبائن", "عميل", "عملاء" }, 0.9),
        ("Product", new[] { "product", "item", "menu", "صنف", "اصناف", "مادة", "مواد", "food" }, 0.85),
        ("Payment", new[] { "payment", "pay", "cash", "دفع", "مدفوع", "paid" }, 0.8),
        ("Table", new[] { "table", "طاولة", "طاولات", "dine", "hall" }, 0.75),
        ("Captain", new[] { "captain", "waiter", "كابتن", "ويتر", "نادل" }, 0.75),
        ("Kitchen", new[] { "kitchen", "مطبخ", "cook", "chef" }, 0.7),
        ("Inventory", new[] { "inventory", "stock", "مخزن", "مخزون", "store" }, 0.7),
        ("Branch", new[] { "branch", "فرع", "فروع" }, 0.65)
    };

    public IReadOnlyList<string> ScoreTags(string objectName)
    {
        var normalized = Normalize(objectName);
        var tags = new List<string>();
        foreach (var (tag, tokens, _) in Rules)
        {
            if (tokens.Any(t => normalized.Contains(Normalize(t), StringComparison.Ordinal)))
            {
                tags.Add(tag);
            }
        }

        return tags;
    }

    public double ScoreObject(string objectName, IEnumerable<string> columnNames)
    {
        var normalized = Normalize(objectName);
        var score = 0.0;
        foreach (var (tag, tokens, weight) in Rules)
        {
            if (tokens.Any(t => normalized.Contains(Normalize(t), StringComparison.Ordinal)))
            {
                score = Math.Max(score, weight);
            }
        }

        foreach (var column in columnNames)
        {
            var col = Normalize(column);
            if (col.Contains("total") || col.Contains("amount") || col.Contains("price") || col.Contains("qty") || col.Contains("quantity"))
            {
                score += 0.05;
            }
        }

        return Math.Min(score, 1.0);
    }

    public SemanticMatch? BestMatch(string entityType, IEnumerable<SchemaObject> tables, IEnumerable<StoredProcedureMetadata> procedures)
    {
        SemanticMatch? best = null;
        foreach (var table in tables.Where(t => t.SemanticTags.Contains(entityType)))
        {
            var candidate = new SemanticMatch
            {
                EntityType = entityType,
                ObjectType = "Table",
                Schema = table.Schema,
                Name = table.Name,
                Confidence = table.SemanticScore
            };
            if (best is null || candidate.Confidence > best.Confidence)
            {
                best = candidate;
            }
        }

        foreach (var proc in procedures.Where(p => p.SemanticTags.Contains(entityType)))
        {
            var candidate = new SemanticMatch
            {
                EntityType = entityType,
                ObjectType = "Procedure",
                Schema = proc.Schema,
                Name = proc.Name,
                Confidence = proc.SemanticScore
            };
            if (best is null || candidate.Confidence > best.Confidence)
            {
                best = candidate;
            }
        }

        return best;
    }

    private static string Normalize(string value) =>
        Regex.Replace(value.ToLowerInvariant(), @"[^a-z0-9\u0600-\u06FF]+", "");
}
