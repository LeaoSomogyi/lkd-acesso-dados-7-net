using System.ComponentModel.DataAnnotations;

namespace Lkd.AcessoDados.Api.Dtos;

/// <summary>Peça 6: corpo de <c>POST /api/products/{id}/stock-movements</c>. Zero vale: só incrementa a versão.</summary>
public sealed class StockMovementRequest
{
    [Required(ErrorMessage = "delta is required")]
    [Range(-1000, 1000, ErrorMessage = "delta must be between -1000 and 1000")]
    public int? Delta { get; init; }
}
