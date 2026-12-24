using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Dtos;
using Lkd.AcessoDados.Api.Paging;

namespace Lkd.AcessoDados.Api.Services;

/// <summary>
/// Regras do catálogo. Os erros saem como exceção de domínio: <see cref="ProductNotFoundException"/> (404),
/// <see cref="DuplicateSkuException"/>, <see cref="VersionConflictException"/> e
/// <see cref="StockMovementRejectedException"/> (409). Quem fala HTTP é o <c>GlobalExceptionHandler</c>.
/// </summary>
public interface IProductService
{
    Task<PagedResponse<ProductResponse>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default);

    Task<PagedResponse<ProductResponse>> SearchAsync(
        ProductSearchFilter criteria,
        PageRequest request,
        CancellationToken cancellationToken = default);

    Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<ProductResponse> GetBySkuAsync(string sku, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProductResponse>> GetLowStockAsync(int threshold, CancellationToken cancellationToken = default);

    Task<ProductStatsResponse> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default);

    Task<ProductResponse> UpdateAsync(string id, ProductUpdateRequest request, CancellationToken cancellationToken = default);

    Task<ProductResponse> MoveStockAsync(string id, StockMovementRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
