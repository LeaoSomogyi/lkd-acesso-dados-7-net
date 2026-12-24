namespace Lkd.AcessoDados.Api.Domain;

/// <summary>Peça 3: os critérios da busca. Cada <c>null</c> é um filtro que não entra na consulta.</summary>
public sealed record ProductSearchFilter(
    string? Query = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    bool? InStock = null)
{
    /// <summary>Sem critério nenhum: a coleção inteira.</summary>
    public static ProductSearchFilter None { get; } = new();
}
