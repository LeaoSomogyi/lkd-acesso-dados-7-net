namespace Lkd.AcessoDados.Api.Domain;

/// <summary>
/// Peça 6: o movimento deixaria o estoque fora de 0..100000. Vira 409 com as extensões <c>stock</c> e <c>delta</c>.
/// </summary>
public sealed class StockMovementRejectedException(string id, int stock, int delta)
    : Exception($"Product '{id}' has {stock} in stock; a movement of {delta} would leave it outside 0..100000.")
{
    /// <summary>O estoque lido logo depois da recusa.</summary>
    public int Stock { get; } = stock;

    public int Delta { get; } = delta;
}
