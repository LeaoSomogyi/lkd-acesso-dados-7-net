using System.Net;
using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Tests.Infrastructure;
using static Lkd.AcessoDados.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.AcessoDados.Tests;

/// <summary>
/// Peça 3: dos parâmetros da URL até o <see cref="ProductSearchFilter"/>, e os erros. O BSON do filtro é conferido em
/// <see cref="ProductQueriesTests"/>.
/// </summary>
public sealed class SearchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Every_parameter_reaches_the_filter()
    {
        await factory.CreateClient().GetPageAsync("/api/products/search?q=ab&minPrice=10.50&maxPrice=20&inStock=true");

        Assert.Equal(new ProductSearchFilter("ab", 10.50m, 20m, true), factory.Store.LastCriteria);
    }

    [Theory]
    [InlineData("/api/products/search")]
    [InlineData("/api/products/search?q=&minPrice=&maxPrice=&inStock=")]
    [InlineData("/api/products/search?q=%20%20")] // só espaços: o MVC entrega null
    public async Task Absent_and_blank_parameters_do_not_filter(string path)
    {
        await factory.CreateClient().GetPageAsync(path);

        Assert.Equal(ProductSearchFilter.None, factory.Store.LastCriteria);
    }

    [Fact]
    public async Task Text_keeps_its_spaces_and_metacharacters()
    {
        await factory.CreateClient().GetPageAsync("/api/products/search?q=%20a%2Bb.%2A");

        Assert.Equal(" a+b.*", factory.Store.LastCriteria!.Query);
    }

    [Fact]
    public async Task Filters_are_combined()
    {
        var client = factory.CreateClientWithKey();
        await client.CreateProductAsync("SEARCH-1", "Teclado busca", 199.90m, 10);
        await client.CreateProductAsync("SEARCH-2", "Mouse busca", 49.90m, 0);
        await client.CreateProductAsync("SEARCH-3", "Monitor busca", 899.00m, 3);

        Assert.Equal(3, await CountAsync("q=BUSCA"));
        Assert.Equal(2, await CountAsync("q=busca&minPrice=50&maxPrice=900"));
        Assert.Equal(1, await CountAsync("q=busca&inStock=false"));
        Assert.Equal(1, await CountAsync("q=busca&minPrice=50&maxPrice=200&inStock=true"));
        Assert.Equal(0, await CountAsync("q=busca&minPrice=900&maxPrice=50"));

        async Task<long> CountAsync(string query) =>
            (await client.GetPageAsync($"/api/products/search?{query}")).Page.TotalElements;
    }

    [Theory]
    [InlineData("minPrice=-1", """{"minPrice":["minPrice must be greater than or equal to 0"]}""")]
    [InlineData("maxPrice=-0.01", """{"maxPrice":["maxPrice must be greater than or equal to 0"]}""")]
    [InlineData("minPrice=-1&maxPrice=-1", """{"maxPrice":["maxPrice must be greater than or equal to 0"],"minPrice":["minPrice must be greater than or equal to 0"]}""")]
    // A validação dos parâmetros vem antes do sort: um 400 de cada vez.
    [InlineData("minPrice=-1&sort=preco", """{"minPrice":["minPrice must be greater than or equal to 0"]}""")]
    public async Task Parameter_out_of_range_returns_400(string query, string errors) =>
        await AssertValidationProblem(await factory.CreateClient().GetAsync($"/api/products/search?{query}"), errors);

    [Fact]
    public async Task Text_has_at_most_100_characters()
    {
        var client = factory.CreateClient();

        var max = await client.GetAsync($"/api/products/search?q={new string('a', 100)}");
        var tooLong = await client.GetAsync($"/api/products/search?q={new string('a', 101)}");

        Assert.Equal(HttpStatusCode.OK, max.StatusCode);
        await AssertValidationProblem(tooLong, """{"q":["q must have at most 100 characters"]}""");
    }

    /// <summary>Corpo livre pela spec; no .NET o erro de binding também entra no <c>errors</c>.</summary>
    [Theory]
    [InlineData("inStock=talvez", "inStock")]
    [InlineData("minPrice=abc", "minPrice")]
    [InlineData("minPrice=19,90", "minPrice")] // com o binder padrão do MVC viraria 1990
    public async Task Unreadable_parameter_returns_400(string query, string field)
    {
        var response = await factory.CreateClient().GetAsync($"/api/products/search?{query}");

        var root = await AssertProblem(response, HttpStatusCode.BadRequest, ValidationTitle);
        Assert.True(root.GetProperty("errors").TryGetProperty(field, out _), root.ToString());
    }
}
