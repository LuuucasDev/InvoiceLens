using System.Globalization;
using System.Text.Json.Serialization;
using InvoiceLens.Core.Extraction;

namespace InvoiceLens.Core.Validation;

[JsonConverter(typeof(JsonStringEnumConverter<InvoiceStatus>))]
public enum InvoiceStatus
{
    AutoApproved,
    NeedsReview,
    Approved,
    Rejected,
}

public sealed record ValidationFinding(string Code, string Field, string Message);

/// <summary>
/// Deterministic checks on what the model extracted. The model reads; arithmetic and business rules
/// are verified in code. Any finding (or low confidence) sends the invoice to a human.
/// </summary>
public static class InvoiceValidator
{
    public const decimal Tolerance = 0.02m;
    public const double MinConfidence = 0.8;

    public static IReadOnlyList<ValidationFinding> Validate(ExtractedInvoice inv, TimeProvider clock)
    {
        var f = new List<ValidationFinding>();
        void Add(string code, string field, string msg) => f.Add(new(code, field, msg));

        if (string.IsNullOrWhiteSpace(inv.SupplierName)) Add("MISSING", "supplierName", "Fornecedor não identificado.");
        if (string.IsNullOrWhiteSpace(inv.InvoiceNumber)) Add("MISSING", "invoiceNumber", "Número da nota não identificado.");
        if (inv.Total is null or <= 0) Add("MISSING", "total", "Valor total ausente ou inválido.");

        if (inv.SupplierTaxId is { } doc && !(doc.Length == 14 ? IsValidCnpj(doc) : doc.Length == 11 && IsValidCpf(doc)))
            Add("INVALID_TAX_ID", "supplierTaxId", "CNPJ/CPF do fornecedor com dígito verificador inválido.");

        for (var i = 0; i < inv.LineItems.Count; i++)
        {
            var li = inv.LineItems[i];
            if (Math.Abs(li.Quantity * li.UnitPrice - li.Total) > Tolerance)
                Add("LINE_MATH", $"lineItems[{i}]", $"Item \"{li.Description}\": {li.Quantity} x {li.UnitPrice:N2} = {li.Quantity * li.UnitPrice:N2}, mas a nota diz {li.Total:N2}.");
        }

        if (inv.Subtotal is { } sub && inv.LineItems.Count > 0 && Math.Abs(inv.LineItems.Sum(l => l.Total) - sub) > Tolerance)
            Add("SUBTOTAL_MISMATCH", "subtotal", $"Soma dos itens ({inv.LineItems.Sum(l => l.Total):N2}) difere do subtotal ({sub:N2}).");

        if (inv.Subtotal is { } s && inv.Total is { } t && Math.Abs(s + (inv.Tax ?? 0) - t) > Tolerance)
            Add("TOTAL_MISMATCH", "total", $"Subtotal + impostos ({s + (inv.Tax ?? 0):N2}) difere do total ({t:N2}).");

        var issue = Parse(inv.IssueDate);
        var due = Parse(inv.DueDate);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (inv.IssueDate is not null && issue is null) Add("INVALID_DATE", "issueDate", "Data de emissão inválida.");
        if (issue > today) Add("FUTURE_ISSUE_DATE", "issueDate", "Data de emissão no futuro.");
        if (issue is not null && due is not null && due < issue) Add("DUE_BEFORE_ISSUE", "dueDate", "Vencimento anterior à emissão.");

        if (inv.Confidence < MinConfidence) Add("LOW_CONFIDENCE", "*", $"Confiança da extração baixa ({inv.Confidence:P0}).");
        return f;
    }

    private static DateOnly? Parse(string? s) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public static bool IsValidCnpj(string d)
    {
        if (d.Length != 14 || !d.All(char.IsAsciiDigit) || d.Distinct().Count() == 1) return false;
        int Dv(int[] w) { var sum = 0; for (var i = 0; i < w.Length; i++) sum += (d[i] - '0') * w[i]; var r = sum % 11; return r < 2 ? 0 : 11 - r; }
        return Dv([5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) == d[12] - '0' && Dv([6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]) == d[13] - '0';
    }

    public static bool IsValidCpf(string d)
    {
        if (d.Length != 11 || !d.All(char.IsAsciiDigit) || d.Distinct().Count() == 1) return false;
        int Dv(int n) { var sum = 0; for (var i = 0; i < n; i++) sum += (d[i] - '0') * (n + 1 - i); var r = sum * 10 % 11; return r == 10 ? 0 : r; }
        return Dv(9) == d[9] - '0' && Dv(10) == d[10] - '0';
    }
}
