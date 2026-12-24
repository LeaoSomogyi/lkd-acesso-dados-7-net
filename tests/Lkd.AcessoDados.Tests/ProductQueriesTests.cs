using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Paging;
using Lkd.AcessoDados.Api.Repositories;
using Lkd.AcessoDados.Tests.Infrastructure;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Lkd.AcessoDados.Tests;

/// <summary>
/// O que cada consulta vira no Mongo. Nenhum servidor: o driver sabe transformar filtro, update, ordenação e LINQ em BSON
/// sem conectar.
/// </summary>
public sealed class ProductQueriesTests
{
    private const string Id = "665f1f77bcf86cd799439011";

    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, 123, DateTimeKind.Utc);

    // --- Peça 3: busca -------------------------------------------------------------------------------

    [Fact]
    public void Search_with_every_criterion()
    {
        var filter = ProductQueries.Search(new ProductSearchFilter("ab", 10m, 20m, InStock: true));

        var expected = new BsonDocument
        {
            { "name", new BsonRegularExpression("ab", "i") },
            { "price", new BsonDocument { { "$gte", new BsonDecimal128(10m) }, { "$lte", new BsonDecimal128(20m) } } },
            { "stock", new BsonDocument("$gt", 0) },
        };
        Assert.Equal(expected, filter.Render());
    }

    [Fact]
    public void Search_without_criteria_matches_everything() =>
        Assert.Equal(new BsonDocument(), ProductQueries.Search(ProductSearchFilter.None).Render());

    [Fact]
    public void Search_out_of_stock_only() =>
        Assert.Equal(new BsonDocument("stock", 0), ProductQueries.Search(new ProductSearchFilter(InStock: false)).Render());

    /// <summary>Com o construtor de um argumento, "/a/i" seria lido como o padrão "a" com a opção "i".</summary>
    [Fact]
    public void Search_text_is_always_literal()
    {
        var regex = ProductQueries.Search(new ProductSearchFilter("/a.b/i")).Render()["name"].AsBsonRegularExpression;

        Assert.Equal(@"/a\.b/i", regex.Pattern);
        Assert.Equal("i", regex.Options);
    }

    // --- Peça 2: ordenação ---------------------------------------------------------------------------

    [Theory]
    [InlineData("price,desc", """{ "price" : -1, "_id" : 1 }""")]             // desempate acrescentado
    [InlineData("stock,name", """{ "stock" : 1, "name" : 1, "_id" : 1 }""")]
    [InlineData("id,desc", """{ "_id" : -1 }""")]                             // id -> _id, sem desempate repetido
    [InlineData("id,price", """{ "_id" : 1, "price" : 1 }""")]
    [InlineData("createdAt", """{ "createdAt" : 1, "_id" : 1 }""")]
    [InlineData(null, """{ "_id" : 1 }""")]
    public void Sort_uses_bson_names_and_a_stable_tie_breaker(string? sort, string expected)
    {
        var request = PageRequestParser.Parse(null, null, [sort]);

        Assert.Equal(BsonDocument.Parse(expected), ProductQueries.Sort(request.Sort).Render());
    }

    // --- Peça 5: concorrência otimista ---------------------------------------------------------------

    [Fact]
    public void Update_filter_checks_the_version() =>
        Assert.Equal(
            new BsonDocument { { "_id", ObjectId.Parse(Id) }, { "version", 3L } },
            ProductQueries.ByIdAndVersion(Id, 3).Render());

    /// <summary>Documento dos posts #1 a #6: <c>{ version: 0 }</c> não casa com campo ausente.</summary>
    [Fact]
    public void Update_filter_for_version_0_also_matches_documents_without_the_field()
    {
        var expected = new BsonDocument
        {
            { "_id", ObjectId.Parse(Id) },
            {
                "$or", new BsonArray
                {
                    new BsonDocument("version", 0L),
                    new BsonDocument("version", new BsonDocument("$exists", false)),
                }
            },
        };
        Assert.Equal(expected, ProductQueries.ByIdAndVersion(Id, 0).Render());
    }

    [Fact]
    public void Update_sets_the_fields_and_increments_the_version()
    {
        var update = ProductQueries.Replace(new ProductChanges("Teclado", "KB-001", 199.90m, 10), Now).Render();

        var expected = new BsonDocument
        {
            {
                "$set", new BsonDocument
                {
                    { "name", "Teclado" },
                    { "sku", "KB-001" },
                    { "price", new BsonDecimal128(199.90m) },
                    { "stock", 10 },
                    { "updatedAt", Now },
                }
            },
            { "$inc", new BsonDocument("version", 1L) },
        };
        Assert.Equal(expected, update);
        AssertVersionIsInt64(update);
    }

    // --- Peça 6: movimento de estoque ----------------------------------------------------------------

    [Theory]
    [InlineData(-3, 3, 100003)]
    [InlineData(5, -5, 99995)]
    [InlineData(0, 0, 100000)]
    public void Movement_filter_keeps_the_stock_in_range(int delta, int min, int max)
    {
        var expected = new BsonDocument
        {
            { "_id", ObjectId.Parse(Id) },
            { "stock", new BsonDocument { { "$gte", min }, { "$lte", max } } },
        };
        Assert.Equal(expected, ProductQueries.CanMoveStock(Id, delta).Render());
    }

    [Fact]
    public void Movement_update_is_a_single_atomic_operation()
    {
        var update = ProductQueries.MoveStock(-3, Now).Render();

        var expected = new BsonDocument
        {
            { "$inc", new BsonDocument { { "stock", -3 }, { "version", 1L } } },
            { "$set", new BsonDocument("updatedAt", Now) },
        };
        Assert.Equal(expected, update);
        AssertVersionIsInt64(update);
    }

    // --- Peça 4: agregação ----------------------------------------------------------------------------

    /// <summary>
    /// O LINQ inteiro vira pipeline. O driver batiza os acumuladores de <c>__agg0</c>, <c>__agg1</c>... no <c>$group</c>; os
    /// nomes do contrato aparecem no <c>$project</c>.
    /// </summary>
    [Fact]
    public void Stats_is_translated_to_a_group_and_a_project()
    {
        // MongoClient não conecta ao ser criado; o ToString() da consulta só a traduz.
        using var client = new MongoClient("mongodb://localhost:27017");
        var collection = client.GetDatabase("lkd").GetCollection<Product>(MongoProductRepository.CollectionName);

        var text = ProductQueries.Stats(collection.AsQueryable()).ToString()!;

        // "lkd.products.Aggregate([ ... ])". Se o LINQ não fosse suportado, o texto seria a mensagem do erro.
        const string Prefix = "lkd.products.Aggregate(";
        Assert.StartsWith(Prefix, text);
        var pipeline = BsonSerializer.Deserialize<BsonArray>(text[Prefix.Length..^1]);

        var expected = BsonSerializer.Deserialize<BsonArray>("""
            [
              { "$group": {
                  "_id": 1,
                  "__agg0": { "$sum": 1 },
                  "__agg1": { "$sum": { "$toLong": "$stock" } },
                  "__agg2": { "$avg": "$price" },
                  "__agg3": { "$min": "$price" },
                  "__agg4": { "$max": "$price" } } },
              { "$project": {
                  "count": "$__agg0",
                  "totalStock": "$__agg1",
                  "avgPrice": { "$round": ["$__agg2", 2] },
                  "minPrice": "$__agg3",
                  "maxPrice": "$__agg4",
                  "_id": 0 } }
            ]
            """);
        Assert.Equal(expected, pipeline);
    }

    // Um $inc com int32 num campo ausente criaria um int32, e o @Version do Java grava int64.
    private static void AssertVersionIsInt64(BsonDocument update) =>
        Assert.Equal(BsonType.Int64, update["$inc"]["version"].BsonType);
}
