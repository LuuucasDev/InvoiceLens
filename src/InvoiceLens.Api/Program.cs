using System.Threading.RateLimiting;
using Anthropic;
using Anthropic.Core;
using InvoiceLens.Api;
using InvoiceLens.Core;
using InvoiceLens.Core.Extraction;
using InvoiceLens.Core.Storage;
using InvoiceLens.Core.Validation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IInvoiceStore, InMemoryInvoiceStore>();
builder.Services.AddSingleton<InvoiceProcessor>();

var apiKey = builder.Configuration["Anthropic:ApiKey"];
if (string.IsNullOrWhiteSpace(apiKey))
{
    builder.Services.AddSingleton<IInvoiceExtractor, TextInvoiceExtractor>(); // demo: text invoices only
}
else
{
    builder.Services.AddChatClient(_ => new AnthropicClient(new ClientOptions { ApiKey = apiKey })
            .AsIChatClient(builder.Configuration["Anthropic:Model"] ?? "claude-sonnet-5-5", 4096))
        .UseLogging()
        .UseOpenTelemetry(sourceName: "InvoiceLens.AI", configure: c => c.EnableSensitiveData = false);
    builder.Services.AddSingleton<IInvoiceExtractor, ClaudeVisionExtractor>();
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("ai", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.MapOpenApi();
app.MapScalarApiReference(o => o.WithTitle("InvoiceLens API"));
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();

var api = app.MapGroup("/api/v1/invoices").WithTags("Invoices");

api.MapPost("/", async Task<Results<Created<InvoiceRecord>, ProblemHttpResult>> (IFormFile file, InvoiceProcessor processor, CancellationToken ct) =>
    {
        if (file.Length is 0 or > 10 * 1024 * 1024)
            return TypedResults.Problem("File must be between 1 byte and 10 MB.", statusCode: StatusCodes.Status400BadRequest);
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var mediaType = MediaType(file.FileName, file.ContentType);
        try
        {
            var record = await processor.ProcessAsync(new SourceDocument(file.FileName, mediaType, ms.ToArray()), ct);
            return TypedResults.Created($"/api/v1/invoices/{record.Id}", record);
        }
        catch (UnsupportedDocumentException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status415UnsupportedMediaType);
        }
    })
    .DisableAntiforgery().RequireRateLimiting("ai")
    .WithSummary("Uploads an invoice (PDF, image or text): extracts, validates and auto-approves or routes to review.");

api.MapGet("/", (InvoiceStatus? status, IInvoiceStore store, CancellationToken ct) => store.ListAsync(status, ct))
    .WithSummary("Lists invoices, optionally by status (AutoApproved, NeedsReview, Approved, Rejected).");

api.MapGet("/{id:guid}", async Task<Results<Ok<InvoiceRecord>, NotFound>> (Guid id, IInvoiceStore store, CancellationToken ct) =>
    await store.GetAsync(id, ct) is { } r ? TypedResults.Ok(r) : TypedResults.NotFound());

api.MapPost("/{id:guid}/review", async Task<Results<Ok<InvoiceRecord>, NotFound, ProblemHttpResult>> (Guid id, ReviewRequest req, InvoiceProcessor processor, CancellationToken ct) =>
    {
        if (string.IsNullOrWhiteSpace(req.Reviewer) || string.IsNullOrWhiteSpace(req.Note))
            return TypedResults.Problem("Reviewer and note are required (audit trail).", statusCode: StatusCodes.Status400BadRequest);
        try
        {
            return await processor.ReviewAsync(id, req.Approve, req.Reviewer, req.Note, req.Corrected, ct) is { } r ? TypedResults.Ok(r) : TypedResults.NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    })
    .WithSummary("Human review: approve/reject, optionally with corrected data (re-validated).");

app.Run();

static string MediaType(string fileName, string contentType) => Path.GetExtension(fileName).ToLowerInvariant() switch
{
    ".pdf" => "application/pdf",
    ".png" => "image/png",
    ".jpg" or ".jpeg" => "image/jpeg",
    ".webp" => "image/webp",
    ".txt" => "text/plain",
    _ => contentType,
};


public partial class Program;
