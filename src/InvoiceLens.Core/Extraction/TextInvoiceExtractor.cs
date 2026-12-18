using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace InvoiceLens.Core.Extraction;

/// <summary>
/// Offline extractor for plain-text invoices (demo mode / tests): label-based parsing of the sample
/// format. Images and PDFs require Claude.
/// </summary>
public sealed partial class TextInvoiceExtractor : IInvoiceExtractor
{
    public string Name => "text-parser";

    public bool CanHandle(string mediaType) => mediaType == "text/plain";

    public Task<ExtractedInvoice> ExtractAsync(SourceDocument document, CancellationToken ct)
    {
        var text = Encoding.UTF8.GetString(document.Content);
        string? Field(string label) => Regex.Match(text, $@"^{label}\s*:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value.Trim() : null;

        var items = ItemRegex().Matches(text)
            .Select(m => new LineItem(m.Groups["d"].Value.Trim(), Num(m.Groups["q"].Value)!.Value, Num(m.Groups["u"].Value)!.Value, Num(m.Groups["t"].Value)!.Value))
            .ToList();

        var invoice = new ExtractedInvoice(
            Field("Fornecedor"), Digits(Field("CNPJ")), Field("Nota"), Date(Field("Emissão")), Date(Field("Vencimento")), "BRL",
            items, Num(Field("Subtotal")), Num(Field("Impostos")), Num(Field("Total")), items.Count > 0 ? 0.9 : 0.3);
        return Task.FromResult(invoice);
    }

    private static string? Digits(string? s) => s is null ? null : new string(s.Where(char.IsAsciiDigit).ToArray());

    private static string? Date(string? s) =>
        DateOnly.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

    private static decimal? Num(string? s) =>
        s is not null && decimal.TryParse(s.Replace("R$", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal).Replace(',', '.').Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;

    // "- Description | 2 x 10,00 = 20,00"
    [GeneratedRegex(@"^-\s*(?<d>[^|]+)\|\s*(?<q>[\d.,]+)\s*x\s*(?<u>[\d.,]+)\s*=\s*(?<t>[\d.,]+)\s*$", RegexOptions.Multiline)]
    private static partial Regex ItemRegex();
}
