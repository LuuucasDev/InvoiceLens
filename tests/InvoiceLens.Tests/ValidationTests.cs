using InvoiceLens.Core.Validation;
using Microsoft.Extensions.Time.Testing;

namespace InvoiceLens.Tests;

public class ValidationTests
{
    private static readonly TimeProvider Clock = new FakeTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Consistent_invoice_has_no_findings() => InvoiceValidator.Validate(Samples.Valid(), Clock).Should().BeEmpty();

    [Fact]
    public void Arithmetic_is_checked_line_by_line_and_on_totals()
    {
        var inv = Samples.Valid() with { LineItems = [new("Hospedagem", 2, 1200m, 1200m), new("Suporte", 10, 85m, 850m)], Total = 2200m };

        InvoiceValidator.Validate(inv, Clock).Select(f => f.Code).Should().Contain(["LINE_MATH", "TOTAL_MISMATCH"]);
    }

    [Fact]
    public void Invalid_cnpj_dates_and_low_confidence_are_flagged()
    {
        var inv = Samples.Valid() with { SupplierTaxId = "11222333000199", IssueDate = "2026-07-01", DueDate = "2026-06-01", Confidence = 0.4 };

        InvoiceValidator.Validate(inv, Clock).Select(f => f.Code).Should().Contain(["INVALID_TAX_ID", "FUTURE_ISSUE_DATE", "DUE_BEFORE_ISSUE", "LOW_CONFIDENCE"]);
    }

    [Fact]
    public void Missing_required_fields_are_flagged() =>
        InvoiceValidator.Validate(Samples.Valid() with { SupplierName = null, InvoiceNumber = " ", Total = null }, Clock)
            .Where(f => f.Code == "MISSING").Select(f => f.Field).Should().BeEquivalentTo("supplierName", "invoiceNumber", "total");
}
