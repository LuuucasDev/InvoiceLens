using System.Text;
using InvoiceLens.Core.Extraction;

namespace InvoiceLens.Tests;

internal static class Samples
{
    public static string Dir => Path.Combine(AppContext.BaseDirectory, "samples");

    public static SourceDocument Doc(string file) =>
        new(file, "text/plain", File.ReadAllBytes(Path.Combine(Dir, file)));

    public static SourceDocument Text(string text, string name = "inline.txt") => new(name, "text/plain", Encoding.UTF8.GetBytes(text));

    public static ExtractedInvoice Valid() => new("Nuvem Azul", "11222333000181", "NF-1", "2026-06-02", "2026-07-02", "BRL",
        [new("Hospedagem", 1, 1200m, 1200m), new("Suporte", 10, 85m, 850m)], 2050m, 50m, 2100m, 0.95);
}
