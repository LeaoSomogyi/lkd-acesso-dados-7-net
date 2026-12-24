using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Dtos;
using Lkd.AcessoDados.Api.Paging;
using Lkd.AcessoDados.Api.Repositories;

namespace Lkd.AcessoDados.Api.Services;

/// <summary>Regras do catálogo. <b>Scoped</b> (convenção da série para services no .NET).</summary>
/// <remarks>
/// Peça 8, a auditoria À MÃO: <c>createdAt</c> e <c>updatedAt</c> saem do <see cref="TimeProvider"/> (o relógio injetável do
/// .NET 8+), e nenhuma gravação pode esquecer deles. No Java, <c>@CreatedDate</c> e <c>@LastModifiedDate</c> fazem isso no
/// <c>save()</c>, mas não no <c>findAndModify</c>.
/// </remarks>
public sealed class ProductService(IProductRepository repository, TimeProvider timeProvider) : IProductService
{
    public async Task<PagedResponse<ProductResponse>> GetPageAsync(
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = await repository.GetPageAsync(request, cancellationToken);
        return page.ToResponse();
    }

    public async Task<PagedResponse<ProductResponse>> SearchAsync(
        ProductSearchFilter criteria,
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = await repository.SearchAsync(criteria, request, cancellationToken);
        return page.ToResponse();
    }

    public async Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);
        return product.ToResponse();
    }

    public async Task<ProductResponse> GetBySkuAsync(string sku, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetBySkuAsync(sku, cancellationToken)
            ?? throw ProductNotFoundException.BySku(sku);

        return product.ToResponse();
    }

    public async Task<IReadOnlyList<ProductResponse>> GetLowStockAsync(
        int threshold,
        CancellationToken cancellationToken = default)
    {
        var products = await repository.GetLowStockAsync(threshold, cancellationToken);
        return products.Select(product => product.ToResponse()).ToList();
    }

    public async Task<ProductStatsResponse> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        // Sem documentos, o $group não devolve linha nenhuma: os zeros são por nossa conta.
        var stats = await repository.GetStatsAsync(cancellationToken) ?? new ProductStats();
        return stats.ToResponse();
    }

    // Os "!" do request, daqui para baixo: a validação já rodou, então nada é nulo de verdade.
    public async Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default)
    {
        var now = UtcNowMillis();

        var created = await repository.AddAsync(
            new Product
            {
                Name = request.Name!,
                Sku = request.Sku!,
                Price = request.Price!.Value,
                Stock = request.Stock!.Value,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 0,
            },
            cancellationToken);

        return created.ToResponse();
    }

    /// <summary>
    /// Peça 5. Não lê antes de gravar: a versão é conferida pelo próprio update. Só quando nada casou é que uma leitura decide
    /// entre "não existe" (404) e "alguém alterou antes" (409).
    /// </summary>
    public async Task<ProductResponse> UpdateAsync(
        string id,
        ProductUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        var expectedVersion = request.Version!.Value;
        var changes = new ProductChanges(request.Name!, request.Sku!, request.Price!.Value, request.Stock!.Value);

        var updated = await repository.UpdateAsync(id, changes, expectedVersion, UtcNowMillis(), cancellationToken);
        if (updated is null)
        {
            await FindAsync(id, cancellationToken);
            throw new VersionConflictException(id, expectedVersion);
        }

        return updated.ToResponse();
    }

    /// <summary>
    /// Peça 6. Ler, somar e gravar perderia movimentos simultâneos; aqui a condição e a soma são uma operação só no banco. O
    /// cliente não manda versão, porque dois movimentos não se atropelam: os dois valem.
    /// </summary>
    public async Task<ProductResponse> MoveStockAsync(
        string id,
        StockMovementRequest request,
        CancellationToken cancellationToken = default)
    {
        var delta = request.Delta!.Value;

        var moved = await repository.ApplyStockMovementAsync(id, delta, UtcNowMillis(), cancellationToken);
        if (moved is null)
        {
            var current = await FindAsync(id, cancellationToken);
            throw new StockMovementRejectedException(id, current.Stock, delta);
        }

        return moved.ToResponse();
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!await repository.DeleteAsync(id, cancellationToken))
        {
            throw ProductNotFoundException.ById(id);
        }
    }

    private async Task<Product> FindAsync(string id, CancellationToken cancellationToken) =>
        await repository.GetByIdAsync(id, cancellationToken)
            ?? throw ProductNotFoundException.ById(id);

    /// <summary>
    /// O BSON date do Mongo guarda MILISSEGUNDOS. Truncamos aqui para que a resposta do POST
    /// seja idêntica à de um GET posterior (sem os 7 dígitos de ticks do .NET).
    /// </summary>
    private DateTime UtcNowMillis()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
