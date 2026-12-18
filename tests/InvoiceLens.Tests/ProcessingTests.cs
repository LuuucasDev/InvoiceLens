using InvoiceLens.Core;
using InvoiceLens.Core.Extraction;
using InvoiceLens.Core.Storage;
using InvoiceLens.Core.Validation;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;

namespace InvoiceLens.Tests;

public class ProcessingTests
{
    private static readonly FakeTimeProvider Clock = new(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

    private static InvoiceProcessor Processor(IInvoiceExtractor? extractor = null) =>
        new([extractor ?? new TextInvoiceExtractor()], new InMemoryInvoiceStore(), Clock);

    [Fact]
    public async Task Valid_text_invoice_is_parsed_and_auto_approved()
    {
        var record = await Processor().ProcessAsync(Samples.Doc("nota-valida.txt"), TestContext.Current.CancellationToken);

        record.Status.Should().Be(InvoiceStatus.AutoApproved);
        record.Data.Total.Should().Be(2332.00m);
        record.Data.LineItems.Should().HaveCount(3);
        record.Data.SupplierTaxId.Should().Be("11222333000181");
    }

    [Fact]
    public async Task Invoice_with_errors_goes_to_review_with_every_reason()
    {
        var record = await Processor().ProcessAsync(Samples.Doc("nota-com-erros.txt"), TestContext.Current.CancellationToken);

        record.Status.Should().Be(InvoiceStatus.NeedsReview);
        record.Findings.Select(f => f.Code).Should().BeEquivalentTo("INVALID_TAX_ID", "LINE_MATH", "TOTAL_MISMATCH", "DUE_BEFORE_ISSUE");
    }

    [Fact]
    public async Task Same_invoice_twice_is_flagged_as_duplicate()
    {
        var processor = Processor();
        await processor.ProcessAsync(Samples.Doc("nota-valida.txt"), TestContext.Current.CancellationToken);

        var second = await processor.ProcessAsync(Samples.Doc("nota-valida.txt"), TestContext.Current.CancellationToken);

        second.Status.Should().Be(InvoiceStatus.NeedsReview);
        second.Findings.Should().ContainSingle(f => f.Code == "DUPLICATE");
    }

    [Fact]
    public async Task Review_with_corrected_data_is_revalidated_and_audited()
    {
        var processor = Processor();
        var record = await processor.ProcessAsync(Samples.Doc("nota-com-erros.txt"), TestContext.Current.CancellationToken);

        var reviewed = await processor.ReviewAsync(record.Id, true, "maria", "Corrigido conforme PDF original.", Samples.Valid(), TestContext.Current.CancellationToken);

        reviewed!.Status.Should().Be(InvoiceStatus.Approved);
        reviewed.Findings.Should().BeEmpty();
        reviewed.ReviewedBy.Should().Be("maria");
        await ((Func<Task>)(() => processor.ReviewAsync(record.Id, true, "x", "y", null, TestContext.Current.CancellationToken))).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Claude_extractor_sends_the_document_bytes_and_parses_typed_output()
    {
        var chat = new StubChatClient("""{"supplierName":"ACME","supplierTaxId":"11222333000181","invoiceNumber":"9","issueDate":"2026-06-01","dueDate":null,"currency":"BRL","lineItems":[{"description":"X","quantity":1,"unitPrice":10,"total":10}],"subtotal":10,"tax":0,"total":10,"confidence":0.97}""");
        var pdf = new SourceDocument("nf.pdf", "application/pdf", [0x25, 0x50, 0x44, 0x46]);

        var record = await Processor(new ClaudeVisionExtractor(chat)).ProcessAsync(pdf, TestContext.Current.CancellationToken);

        record.Status.Should().Be(InvoiceStatus.AutoApproved);
        record.ExtractedBy.Should().Be("claude-vision");
        chat.LastMessages.Single().Contents.OfType<DataContent>().Single().MediaType.Should().Be("application/pdf");
    }

    [Fact]
    public async Task Images_without_an_ai_extractor_are_rejected_clearly()
    {
        var act = () => Processor().ProcessAsync(new SourceDocument("x.png", "image/png", [1]), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnsupportedDocumentException>().WithMessage("*API key*");
    }

    private sealed class StubChatClient(string json) : IChatClient
    {
        public IReadOnlyList<ChatMessage> LastMessages { get; private set; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, json)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
