using InvoiceLens.Core.Extraction;
using InvoiceLens.Core.Storage;
using InvoiceLens.Core.Validation;

namespace InvoiceLens.Core;

public sealed class UnsupportedDocumentException(string message) : Exception(message);

/// <summary>Extract → validate → detect duplicates → auto-approve or route to review.</summary>
public sealed class InvoiceProcessor(IEnumerable<IInvoiceExtractor> extractors, IInvoiceStore store, TimeProvider clock)
{
    public async Task<InvoiceRecord> ProcessAsync(SourceDocument document, CancellationToken ct)
    {
        var extractor = extractors.FirstOrDefault(e => e.CanHandle(document.MediaType))
            ?? throw new UnsupportedDocumentException($"No extractor available for {document.MediaType}. Images and PDFs require an Anthropic API key.");

        var data = await extractor.ExtractAsync(document, ct);
        var findings = InvoiceValidator.Validate(data, clock).ToList();
        var id = Guid.CreateVersion7();

        if (data.SupplierTaxId is { } tax && data.InvoiceNumber is { } number
            && await store.FindDuplicateAsync(tax, number, id, ct) is { } dup)
        {
            findings.Add(new("DUPLICATE", "invoiceNumber", $"Nota {number} deste fornecedor já recebida em {dup.ReceivedAt:dd/MM/yyyy} ({dup.Id})."));
        }

        var record = new InvoiceRecord(id, document.FileName, extractor.Name, data, findings,
            findings.Count == 0 ? InvoiceStatus.AutoApproved : InvoiceStatus.NeedsReview, clock.GetUtcNow());
        await store.SaveAsync(record, ct);
        return record;
    }

    public async Task<InvoiceRecord?> ReviewAsync(Guid id, bool approve, string reviewer, string note, ExtractedInvoice? corrected, CancellationToken ct)
    {
        var record = await store.GetAsync(id, ct);
        if (record is null) return null;
        if (record.Status != InvoiceStatus.NeedsReview) throw new InvalidOperationException("Only invoices in NeedsReview can be reviewed.");

        var updated = record with
        {
            Data = corrected ?? record.Data,
            Findings = corrected is null ? record.Findings : InvoiceValidator.Validate(corrected, clock),
            Status = approve ? InvoiceStatus.Approved : InvoiceStatus.Rejected,
            ReviewedBy = reviewer,
            ReviewNote = note,
        };
        await store.SaveAsync(updated, ct);
        return updated;
    }
}
