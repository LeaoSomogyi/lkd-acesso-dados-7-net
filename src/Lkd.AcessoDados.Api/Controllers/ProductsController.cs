using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Dtos;
using Lkd.AcessoDados.Api.Paging;
using Lkd.AcessoDados.Api.Services;
using Lkd.AcessoDados.Api.Web;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.AcessoDados.Api.Controllers;

/// <summary>
/// O catálogo. Nenhum <c>try/catch</c> aqui: cada erro nasce no lugar certo e vira ProblemDetails no caminho de volta
/// (post #6).
/// </summary>
/// <remarks>
/// As rotas literais (<c>search</c>, <c>stats</c>...) convivem com <c>{id}</c> sem cuidado especial: o roteamento prefere o
/// segmento literal, seja qual for a ordem dos métodos.
/// </remarks>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductService productService) : ControllerBase
{
    private const int DefaultThreshold = 5;

    private const string PageDescription = "Página, a partir de 0. Inválida ou negativa: 0.";
    private const string SizeDescription = "Itens por página, até 100. Inválido ou menor que 1: 20.";
    private const string SortDescription =
        "Campo e direção, como price,desc. Pode repetir. Campos: createdAt, id, name, price, stock. Padrão: id.";

    /// <summary>
    /// Peça 2. Java: um único parâmetro <c>Pageable</c>. Aqui são três textos, que o <see cref="PageRequestParser"/> interpreta.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    public async Task<ActionResult<PagedResponse<ProductResponse>>> GetPage(
        [FromQuery, Description(PageDescription)] string? page,
        [FromQuery, Description(SizeDescription)] string? size,
        [FromQuery, Description(SortDescription)] string?[]? sort,
        CancellationToken cancellationToken)
    {
        var request = PageRequestParser.Parse(page, size, sort);
        return Ok(await productService.GetPageAsync(request, cancellationToken));
    }

    /// <summary>Peça 3. Todos os filtros são opcionais e se somam.</summary>
    [HttpGet("search")]
    [ProducesResponseType<PagedResponse<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    public async Task<ActionResult<PagedResponse<ProductResponse>>> Search(
        [FromQuery, Description("Trecho do nome, sem diferenciar maiúsculas.")]
        [MaxLength(100, ErrorMessage = "q must have at most 100 characters")]
        string? q,
        [FromQuery, Description("Preço mínimo, inclusive.")]
        [Range(0d, double.MaxValue, ErrorMessage = "minPrice must be greater than or equal to 0")]
        decimal? minPrice,
        [FromQuery, Description("Preço máximo, inclusive.")]
        [Range(0d, double.MaxValue, ErrorMessage = "maxPrice must be greater than or equal to 0")]
        decimal? maxPrice,
        [FromQuery, Description("true: com estoque. false: estoque zerado.")] bool? inStock,
        [FromQuery, Description(PageDescription)] string? page,
        [FromQuery, Description(SizeDescription)] string? size,
        [FromQuery, Description(SortDescription)] string?[]? sort,
        CancellationToken cancellationToken)
    {
        // "?q=" (vazio ou só espaços) chega aqui como null: o MVC converte, e vale como ausente.
        var criteria = new ProductSearchFilter(q, minPrice, maxPrice, inStock);
        var request = PageRequestParser.Parse(page, size, sort);
        return Ok(await productService.SearchAsync(criteria, request, cancellationToken));
    }

    [HttpGet("by-sku/{sku}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductResponse>> GetBySku(string sku, CancellationToken cancellationToken) =>
        Ok(await productService.GetBySkuAsync(sku, cancellationToken));

    /// <remarks>Anulável por causa do <c>?threshold=</c> vazio: com <c>int</c> seria 400 aqui e 200 no Spring (post #6).</remarks>
    [HttpGet("low-stock")]
    [ProducesResponseType<IReadOnlyList<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetLowStock(
        [FromQuery, Description("Traz os produtos com estoque ABAIXO deste valor (até 20).")]
        [Range(0, 100000, ErrorMessage = "threshold must be between 0 and 100000")]
        int? threshold = DefaultThreshold,
        CancellationToken cancellationToken = default) =>
        Ok(await productService.GetLowStockAsync(threshold ?? DefaultThreshold, cancellationToken));

    /// <summary>Peça 4: contagem, estoque total e preços médio, mínimo e máximo da coleção inteira.</summary>
    [HttpGet("stats")]
    [ProducesResponseType<ProductStatsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductStatsResponse>> GetStats(CancellationToken cancellationToken) =>
        Ok(await productService.GetStatsAsync(cancellationToken));

    [HttpGet("{id}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductResponse>> GetById(string id, CancellationToken cancellationToken) =>
        Ok(await productService.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    [RequireApiKey]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ProductResponse>> Create(
        [FromBody] ProductRequest request,
        CancellationToken cancellationToken)
    {
        var created = await productService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Peça 5: só grava se a <c>version</c> do corpo ainda for a atual.</summary>
    [HttpPut("{id}")]
    [RequireApiKey]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ProductResponse>> Update(
        string id,
        [FromBody] ProductUpdateRequest request,
        CancellationToken cancellationToken) =>
        Ok(await productService.UpdateAsync(id, request, cancellationToken));

    /// <summary>Peça 6: entrada (<c>delta</c> positivo) ou saída (negativo) de estoque, atômica.</summary>
    [HttpPost("{id}/stock-movements")]
    [RequireApiKey]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ProductResponse>> MoveStock(
        string id,
        [FromBody] StockMovementRequest request,
        CancellationToken cancellationToken) =>
        Ok(await productService.MoveStockAsync(id, request, cancellationToken));

    [HttpDelete("{id}")]
    [RequireApiKey]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        await productService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
