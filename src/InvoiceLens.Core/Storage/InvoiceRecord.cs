using System.Collections.Concurrent;
using InvoiceLens.Core.Extraction;
using InvoiceLens.Core.Validation;

namespace InvoiceLens.Core.Storage;

public sealed record InvoiceRecord(
    Guid Id, string FileName, string ExtractedBy, ExtractedInvoice Data, IReadOnlyList<ValidationFinding> Findings,
    InvoiceStatus Status, DateTimeOffset ReceivedAt, string? ReviewedBy = null, string? ReviewNote = null);

public interface IInvoiceStore
{
    Task SaveAsync(InvoiceRecord record, CancellationToken ct);
    Task<InvoiceRecord?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<InvoiceRecord>> ListAsync(InvoiceStatus? status, CancellationToken ct);
    Task<InvoiceRecord?> FindDuplicateAsync(string supplierTaxId, string invoiceNumber, Guid excluding, CancellationToken ct);
}

public sealed class InMemoryInvoiceStore : IInvoiceStore
{
    private readonly ConcurrentDictionary<Guid, InvoiceRecord> _items = new();

    public Task SaveAsync(InvoiceRecord record, CancellationToken ct) { _items[record.Id] = record; return Task.CompletedTask; }

    public Task<InvoiceRecord?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(_items.GetValueOrDefault(id));

    public Task<IReadOnlyList<InvoiceRecord>> ListAsync(InvoiceStatus? status, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InvoiceRecord>>(_items.Values.Where(i => status is null || i.Status == status).OrderByDescending(i => i.ReceivedAt).ToList());

    public Task<InvoiceRecord?> FindDuplicateAsync(string supplierTaxId, string invoiceNumber, Guid excluding, CancellationToken ct) =>
        Task.FromResult(_items.Values.FirstOrDefault(i => i.Id != excluding && i.Status != InvoiceStatus.Rejected
            && i.Data.SupplierTaxId == supplierTaxId && string.Equals(i.Data.InvoiceNumber, invoiceNumber, StringComparison.OrdinalIgnoreCase)));
}
