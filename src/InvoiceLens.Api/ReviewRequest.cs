using InvoiceLens.Core.Extraction;

namespace InvoiceLens.Api;

public sealed record ReviewRequest(bool Approve, string Reviewer, string Note, ExtractedInvoice? Corrected);
