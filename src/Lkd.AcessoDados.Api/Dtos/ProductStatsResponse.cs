namespace Lkd.AcessoDados.Api.Dtos;

/// <summary>Resposta de <c>GET /api/products/stats</c>. Coleção vazia: zeros e preços <c>null</c>.</summary>
public sealed record ProductStatsResponse(
    int Count,
    long TotalStock,
    decimal? AvgPrice,
    decimal? MinPrice,
    decimal? MaxPrice);
