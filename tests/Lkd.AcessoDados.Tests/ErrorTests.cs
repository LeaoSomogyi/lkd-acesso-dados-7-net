using System.Net;
using Lkd.AcessoDados.Api.Repositories;
using Lkd.AcessoDados.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static Lkd.AcessoDados.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.AcessoDados.Tests;

/// <summary>Quem responde primeiro (401, 405, 404 de rota), o 500 e o correlation id. O tema é do post #6.</summary>
public sealed class ErrorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string AnyId = "665f1f77bcf86cd799439011";

    /// <summary>Sem chave, o corpo inválido nem é lido: 401, e não 400.</summary>
    [Theory]
    [InlineData("POST", "/api/products")]
    [InlineData("PUT", $"/api/products/{AnyId}")]
    [InlineData("POST", $"/api/products/{AnyId}/stock-movements")]
    [InlineData("DELETE", $"/api/products/{AnyId}")]
    public async Task Every_write_requires_the_api_key(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "DELETE")
        {
            request.Content = TestJson.Body("""{"name":""");
        }

        var root = await AssertProblem(
            await factory.CreateClient().SendAsync(request), HttpStatusCode.Unauthorized, "Unauthorized");
        Assert.Equal("Missing X-Api-Key header.", root.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Wrong_api_key_returns_401()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "chave-errada");

        var root = await AssertProblem(
            await client.PostAsync("/api/products", TestJson.Product("WRONG-KEY")), HttpStatusCode.Unauthorized, "Unauthorized");
        Assert.Equal("Invalid X-Api-Key header.", root.GetProperty("detail").GetString());
    }

    /// <summary>Se caíssem no <c>{id}</c>, seriam 404 "Product 'stats' was not found.".</summary>
    [Theory]
    [InlineData("/api/products/search")]
    [InlineData("/api/products/low-stock")]
    [InlineData("/api/products/stats")]
    public async Task Literal_routes_win_over_the_id_route(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task By_sku_route_does_not_fall_into_the_id_route()
    {
        var root = await AssertProblem(
            await factory.CreateClient().GetAsync("/api/products/by-sku/X"), HttpStatusCode.NotFound, "Product not found");

        Assert.Equal("Product with SKU 'X' was not found.", root.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Text_plain_returns_415() =>
        await AssertProblem(
            await factory.CreateClientWithKey().PostAsync("/api/products", TestJson.Body("oi", "text/plain")),
            HttpStatusCode.UnsupportedMediaType,
            "Unsupported Media Type");

    [Fact]
    public async Task Patch_returns_405() =>
        await AssertProblem(
            await factory.CreateClient().PatchAsync($"/api/products/{AnyId}", TestJson.Body("{}")),
            HttpStatusCode.MethodNotAllowed,
            "Method Not Allowed");

    [Fact]
    public async Task Unknown_route_returns_404() =>
        await AssertProblem(await factory.CreateClient().GetAsync("/api/nada"), HttpStatusCode.NotFound, "Not Found");

    [Fact]
    public async Task Unhandled_exception_returns_500_without_leaking_the_message()
    {
        const string Secret = "connection string secreta";
        using var broken = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IProductRepository>(_ => throw new InvalidOperationException(Secret))));

        var response = await broken.CreateClient().GetAsync("/api/products");

        var root = await AssertProblem(response, HttpStatusCode.InternalServerError, "Internal Server Error");
        Assert.Equal("An unexpected error occurred.", root.GetProperty("detail").GetString());
        Assert.DoesNotContain(Secret, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/products/low-stock?threshold=-1")] // MVC (ProblemDetailsFactory)
    [InlineData("/api/products?sort=preco")]              // GlobalExceptionHandler, com a extensão errors
    [InlineData($"/api/products/{AnyId}")]                // GlobalExceptionHandler
    [InlineData("/api/nada")]                             // UseStatusCodePages
    public async Task Correlation_id_from_the_client_goes_to_header_and_body(string path)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "test-123");

        var response = await client.GetAsync(path);

        Assert.Equal("test-123", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        Assert.Contains("\"correlationId\":\"test-123\"", await response.Content.ReadAsStringAsync());
    }
}
