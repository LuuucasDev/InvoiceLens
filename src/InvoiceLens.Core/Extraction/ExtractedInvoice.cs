using System.ComponentModel;

namespace InvoiceLens.Core.Extraction;

[Description("Dados extraídos de uma nota fiscal, fatura ou recibo. Use null quando o campo não estiver visível no documento.")]
public sealed record ExtractedInvoice(
    [property: Description("Razão social ou nome do fornecedor/emitente.")] string? SupplierName,
    [property: Description("CNPJ ou CPF do emitente, somente dígitos.")] string? SupplierTaxId,
    [property: Description("Número da nota/fatura.")] string? InvoiceNumber,
    [property: Description("Data de emissão no formato yyyy-MM-dd.")] string? IssueDate,
    [property: Description("Data de vencimento no formato yyyy-MM-dd, se houver.")] string? DueDate,
    [property: Description("Moeda ISO 4217, ex.: BRL.")] string? Currency,
    [property: Description("Itens da nota, na ordem em que aparecem.")] IReadOnlyList<LineItem> LineItems,
    [property: Description("Soma dos itens antes de impostos.")] decimal? Subtotal,
    [property: Description("Total de impostos destacados.")] decimal? Tax,
    [property: Description("Valor total a pagar.")] decimal? Total,
    [property: Description("Confiança geral da extração de 0 a 1 (baixa se o documento estiver ilegível ou incompleto).")] double Confidence);

public sealed record LineItem(
    [property: Description("Descrição do item.")] string Description,
    [property: Description("Quantidade.")] decimal Quantity,
    [property: Description("Preço unitário.")] decimal UnitPrice,
    [property: Description("Total da linha.")] decimal Total);

public sealed record SourceDocument(string FileName, string MediaType, byte[] Content);

/// <summary>Turns a document (image, PDF or text) into structured data.</summary>
public interface IInvoiceExtractor
{
    string Name { get; }
    bool CanHandle(string mediaType);
    Task<ExtractedInvoice> ExtractAsync(SourceDocument document, CancellationToken ct);
}
