using System.Globalization;
using System.Net.Http.Headers;
using System.Text;

namespace Lkd.AcessoDados.Tests.Infrastructure;

// DTOs do lado do "cliente", independentes dos DTOs da API: os testes validam o CONTRATO JSON, não a classe C#.

public sealed record ProductDto(
    string Id,
    string Name,
    string Sku,
    decimal Price,
    int Stock,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    long Version);

public sealed record PageDto(ProductDto[] Content, PageInfoDto Page);

public sealed record PageInfoDto(int Size, int Number, long TotalElements, long TotalPages);

public sealed record StatsDto(long Count, long TotalStock, decimal? AvgPrice, decimal? MinPrice, decimal? MaxPrice);

public sealed record HealthDto(string Status, string Stack);

public static class TestJson
{
    /// <summary>Corpo CRU (o teste controla cada byte: campo ausente, JSON quebrado, 199.900).</summary>
    public static StringContent Body(string body, string contentType = "application/json")
    {
        var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }

    public static StringContent Product(string sku, string name = "Teclado", decimal price = 199.90m, int stock = 10) =>
        Body(string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"name":"{{name}}","sku":"{{sku}}","price":{{price}},"stock":{{stock}}}"""));

    public static StringContent Update(
        string sku,
        long version,
        string name = "Teclado",
        decimal price = 199.90m,
        int stock = 10) =>
        Body(string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"name":"{{name}}","sku":"{{sku}}","price":{{price}},"stock":{{stock}},"version":{{version}}}"""));

    public static StringContent Movement(int delta) => Body($$"""{"delta":{{delta}}}""");
}
