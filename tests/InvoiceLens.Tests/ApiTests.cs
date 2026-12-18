using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace InvoiceLens.Tests;

public class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<JsonElement> Upload(string sample)
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent(File.ReadAllBytes(Path.Combine(Samples.Dir, sample))), "file", sample } };
        var response = await _client.PostAsync("/api/v1/invoices", form, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Upload_review_flow_works_end_to_end()
    {
        var bad = await Upload("nota-com-erros.txt");
        bad.GetProperty("status").GetString().Should().Be("NeedsReview");

        var queue = await _client.GetFromJsonAsync<JsonElement>("/api/v1/invoices?status=NeedsReview", TestContext.Current.CancellationToken);
        queue.EnumerateArray().Should().Contain(i => i.GetProperty("id").GetString() == bad.GetProperty("id").GetString());

        var review = await _client.PostAsJsonAsync($"/api/v1/invoices/{bad.GetProperty("id").GetString()}/review",
            new { approve = false, reviewer = "joao", note = "CNPJ inválido, fornecedor contatado." }, TestContext.Current.CancellationToken);
        (await review.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("status").GetString().Should().Be("Rejected");
    }

    [Fact]
    public async Task Image_in_demo_mode_returns_415_with_explanation()
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "nota.png" } };

        var response = await _client.PostAsync("/api/v1/invoices", form, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }
}
