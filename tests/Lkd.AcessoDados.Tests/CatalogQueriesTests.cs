using System.Net.Http.Json;
using Lkd.AcessoDados.Tests.Infrastructure;
using static Lkd.AcessoDados.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.AcessoDados.Tests;

/// <summary>
/// <c>low-stock</c> e <c>stats</c>, que olham para a coleção inteira: cada teste sobe a sua factory, com o "banco" vazio.
/// </summary>
public sealed class CatalogQueriesTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Stats_of_an_empty_collection() =>
        Assert.Equal(
            """{"count":0,"totalStock":0,"avgPrice":null,"minPrice":null,"maxPrice":null}""",
            await _factory.CreateClient().GetStringAsync("/api/products/stats"));

    [Fact]
    public async Task Stats_of_the_whole_collection()
    {
        var client = _factory.CreateClientWithKey();
        await client.CreateProductAsync("STATS-1", price: 10.00m, stock: 100000);
        await client.CreateProductAsync("STATS-2", price: 20.50m, stock: 1);
        await client.CreateProductAsync("STATS-3", price: 199.90m, stock: 0);

        // Valores, e não o texto: a ESCALA da média é a que o banco devolver.
        var stats = await client.GetFromJsonAsync<StatsDto>("/api/products/stats");
        Assert.Equal(new StatsDto(3, 100001, 76.80m, 10.00m, 199.90m), stats);
    }

    [Fact]
    public async Task Low_stock_is_a_list_ordered_by_stock_and_capped_at_20()
    {
        var client = _factory.CreateClientWithKey();
        for (var i = 0; i < 25; i++)
        {
            await client.CreateProductAsync($"LOW-{i:00}", stock: 24 - i);
        }

        var byDefault = await LowStockAsync(client, "");
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, byDefault); // padrão 5, e "abaixo de" não inclui o 5
        Assert.Equal(byDefault, await LowStockAsync(client, "?threshold="));
        Assert.Equal(Enumerable.Range(0, 20), await LowStockAsync(client, "?threshold=100000"));
        Assert.Empty(await LowStockAsync(client, "?threshold=0"));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("100001")]
    public async Task Threshold_out_of_range_returns_400(string threshold) =>
        await AssertValidationProblem(
            await _factory.CreateClient().GetAsync($"/api/products/low-stock?threshold={threshold}"),
            """{"threshold":["threshold must be between 0 and 100000"]}""");

    private static async Task<int[]> LowStockAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<ProductDto[]>("/api/products/low-stock" + query))!
            .Select(product => product.Stock)
            .ToArray();
}
