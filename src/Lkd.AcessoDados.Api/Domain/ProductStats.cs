using MongoDB.Bson.Serialization.Attributes;

namespace Lkd.AcessoDados.Api.Domain;

/// <summary>
/// Peça 4: o resultado da agregação. É o alvo do <c>Select</c> do LINQ em <c>ProductQueries.Stats</c>, então os nomes
/// abaixo são os que saem no <c>$project</c>.
/// </summary>
/// <remarks>
/// Os preços são anuláveis porque <c>$avg</c>, <c>$min</c> e <c>$max</c> devolvem <c>null</c> se nenhum documento tiver
/// <c>price</c>.
/// </remarks>
public sealed class ProductStats
{
    [BsonElement("count")]
    public int Count { get; init; }

    /// <summary>A soma de <c>int32</c> pode passar de 2^31.</summary>
    [BsonElement("totalStock")]
    public long TotalStock { get; init; }

    [BsonElement("avgPrice")]
    public decimal? AvgPrice { get; init; }

    [BsonElement("minPrice")]
    public decimal? MinPrice { get; init; }

    [BsonElement("maxPrice")]
    public decimal? MaxPrice { get; init; }
}
