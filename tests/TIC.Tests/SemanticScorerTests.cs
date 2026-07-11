using TIC.Infrastructure.Discovery;

namespace TIC.Tests;

public class SemanticScorerTests
{
    [Fact]
    public void Scores_invoice_table_by_name()
    {
        var scorer = new SemanticScorer();
        var tags = scorer.ScoreTags("TblInvoiceHdr");
        Assert.Contains("Invoice", tags);
        var score = scorer.ScoreObject("TblInvoiceHdr", new[] { "TotalAmount", "InvoiceDate", "CustomerId" });
        Assert.True(score >= 0.5);
    }

    [Fact]
    public void Scores_arabic_tokens()
    {
        var scorer = new SemanticScorer();
        var tags = scorer.ScoreTags("فاتورة_مبيعات");
        Assert.Contains("Invoice", tags);
    }

    [Fact]
    public void Compatibility_report_reaches_high_percent_when_entities_found()
    {
        var reporter = new CompatibilityReporter();
        var metadata = new Core.Abstractions.DatabaseMetadata
        {
            ServerVersion = "16.0",
            DatabaseName = "Restaurant_DB",
            SemanticMatches =
            [
                new Core.Abstractions.SemanticMatch { EntityType = "Invoice", ObjectType = "Table", Schema = "dbo", Name = "InvoiceHdr", Confidence = 0.9 },
                new Core.Abstractions.SemanticMatch { EntityType = "InvoiceLine", ObjectType = "Table", Schema = "dbo", Name = "InvoiceDtl", Confidence = 0.85 },
                new Core.Abstractions.SemanticMatch { EntityType = "Product", ObjectType = "Table", Schema = "dbo", Name = "Items", Confidence = 0.8 },
                new Core.Abstractions.SemanticMatch { EntityType = "Customer", ObjectType = "Table", Schema = "dbo", Name = "Customers", Confidence = 0.75 }
            ],
            PreferredExecutionPlan = new Core.Abstractions.ExecutionPlan
            {
                Strategy = "StoredProcedure",
                ProcedureSchema = "dbo",
                ProcedureName = "sp_CreateInvoice",
                Confidence = 0.88
            }
        };

        var report = reporter.BuildReport(metadata);
        Assert.True(report.CompatibilityPercent >= 80);
    }
}
