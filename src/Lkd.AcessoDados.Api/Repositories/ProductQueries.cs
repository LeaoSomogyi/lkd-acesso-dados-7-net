using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Paging;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Lkd.AcessoDados.Api.Repositories;

/// <summary>
/// Todas as consultas do catálogo, separadas de quem as executa: os testes transformam cada uma em BSON e conferem o que
/// iria para o Mongo, sem servidor nenhum.
/// </summary>
/// <remarks>
/// Os dois jeitos tipados do driver aparecem aqui: <c>Builders&lt;Product&gt;</c> nos filtros e updates (o mesmo filtro serve
/// para o <c>find</c> e para o <c>count</c>) e LINQ na agregação. Nos dois o compilador confere o campo E o valor:
/// <c>Filter.Gte(p =&gt; p.Price, "dez")</c> não compila. No Spring Data, <c>Criteria.where(Product::getPrice)</c> confere o
/// nome, mas o valor é <c>Object</c>.
/// </remarks>
public static class ProductQueries
{
    public const int MaxStock = 100_000;

    private static readonly FilterDefinitionBuilder<Product> Filter = Builders<Product>.Filter;

    public static FilterDefinition<Product> ById(string id) => Filter.Eq(p => p.Id, id);

    /// <summary>Peça 3: o filtro dinâmico. Cada critério presente entra com <c>&amp;=</c>.</summary>
    public static FilterDefinition<Product> Search(ProductSearchFilter criteria)
    {
        var filter = Filter.Empty;

        if (criteria.Query is { } text)
        {
            // Não é p.Name.ToLower().Contains(text) em LINQ: o driver geraria a regex com o escape dele.
            // O construtor de DOIS argumentos importa: com um só, um texto que começa com "/" seria lido como /padrão/opções.
            filter &= Filter.Regex(p => p.Name, new BsonRegularExpression(RegexEscaper.Escape(text), "i"));
        }

        if (criteria.MinPrice is { } minPrice)
        {
            filter &= Filter.Gte(p => p.Price, minPrice);
        }

        if (criteria.MaxPrice is { } maxPrice)
        {
            // Dois limites no mesmo campo: o driver junta tudo em { price: { $gte, $lte } }.
            filter &= Filter.Lte(p => p.Price, maxPrice);
        }

        if (criteria.InStock is { } inStock)
        {
            filter &= inStock ? Filter.Gt(p => p.Stock, 0) : Filter.Eq(p => p.Stock, 0);
        }

        return filter;
    }

    /// <summary>Peça 2: a ordem pedida, com o desempate por <c>_id</c>.</summary>
    public static SortDefinition<Product> Sort(IReadOnlyList<SortOrder> sort) =>
        Builders<Product>.Sort.Combine(ProductSort.WithTieBreaker(sort).Select(order => order.Descending
            ? Builders<Product>.Sort.Descending(ProductSort.Fields[order.Property])
            : Builders<Product>.Sort.Ascending(ProductSort.Fields[order.Property])));

    /// <summary>
    /// Peça 4: a agregação inteira em LINQ. O driver traduz para <c>$group</c> + <c>$project</c>, e renomear uma propriedade
    /// quebra a compilação. No Java é um pipeline em texto, e quem confere os nomes é um teste.
    /// </summary>
    /// <remarks>
    /// O <c>Math.Round</c> vira <c>$round</c> e roda NO BANCO, com a regra do banco (metade para o par). O <c>(long)</c> vira
    /// <c>$toLong</c>: com <c>int</c>, um total acima de 2^31 estouraria na leitura.
    /// </remarks>
    public static IQueryable<ProductStats> Stats(IQueryable<Product> products) =>
        products
            .GroupBy(_ => 1)
            .Select(g => new ProductStats
            {
                Count = g.Count(),
                TotalStock = g.Sum(p => (long)p.Stock),
                AvgPrice = Math.Round(g.Average(p => p.Price), 2),
                MinPrice = g.Min(p => p.Price),
                MaxPrice = g.Max(p => p.Price),
            });

    /// <summary>
    /// Peça 5, À MÃO: o que o <c>@Version</c> do Spring Data faz sozinho no <c>save()</c>. Só casa se o documento ainda
    /// estiver na versão que o cliente leu.
    /// </summary>
    /// <remarks>
    /// PEGADINHA: um documento dos posts #1 a #6 não tem <c>version</c>. Na leitura ela vira 0, mas o filtro
    /// <c>{ version: 0 }</c> não casa com campo ausente, e o PUT daria 409 para sempre.
    /// </remarks>
    public static FilterDefinition<Product> ByIdAndVersion(string id, long expectedVersion)
    {
        var version = Filter.Eq(p => p.Version, expectedVersion);
        if (expectedVersion == 0)
        {
            version |= Filter.Exists(p => p.Version, false);
        }

        return ById(id) & version;
    }

    public static UpdateDefinition<Product> Replace(ProductChanges changes, DateTime now) =>
        Builders<Product>.Update
            .Set(p => p.Name, changes.Name)
            .Set(p => p.Sku, changes.Sku)
            .Set(p => p.Price, changes.Price)
            .Set(p => p.Stock, changes.Stock)
            .Set(p => p.UpdatedAt, now)
            .Inc(p => p.Version, 1L);

    /// <summary>Peça 6: só casa se o estoque DEPOIS do movimento continuar em 0..100000.</summary>
    public static FilterDefinition<Product> CanMoveStock(string id, int delta) =>
        ById(id)
        & Filter.Gte(p => p.Stock, -delta)
        & Filter.Lte(p => p.Stock, MaxStock - delta);

    /// <remarks>
    /// No Java o <c>$inc</c> da versão não é escrito: a entidade tem <c>@Version</c>, e o Spring Data o acrescenta. Os dois
    /// mandam int64 (aqui, porque a propriedade é <c>long</c>).
    /// </remarks>
    public static UpdateDefinition<Product> MoveStock(int delta, DateTime now) =>
        Builders<Product>.Update
            .Inc(p => p.Stock, delta)
            .Inc(p => p.Version, 1L)
            .Set(p => p.UpdatedAt, now);
}
