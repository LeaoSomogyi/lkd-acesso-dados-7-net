using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Paging;

namespace Lkd.AcessoDados.Api.Repositories;

/// <summary>
/// Peça 1: o contrato do repositório, implementado À MÃO pelo <see cref="MongoProductRepository"/> (nos testes, por um fake em
/// memória). No Java, <c>ProductRepository extends MongoRepository&lt;Product, String&gt;</c> não tem implementação: o Spring
/// Data gera uma, e métodos como <c>findFirstBySkuOrderByIdAsc</c> viram consulta a partir do próprio nome.
/// </summary>
/// <remarks>Em todos os métodos, um id que não é ObjectId se comporta como "não existe".</remarks>
public interface IProductRepository
{
    Task<Page<Product>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default);

    Task<Page<Product>> SearchAsync(
        ProductSearchFilter criteria,
        PageRequest request,
        CancellationToken cancellationToken = default);

    Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<Product?> GetBySkuAsync(string sku, CancellationToken cancellationToken = default);

    /// <summary>Até 20 produtos com estoque ABAIXO de <paramref name="threshold"/>, do menor estoque para o maior.</summary>
    Task<IReadOnlyList<Product>> GetLowStockAsync(int threshold, CancellationToken cancellationToken = default);

    /// <summary><c>null</c>: a coleção está vazia.</summary>
    Task<ProductStats?> GetStatsAsync(CancellationToken cancellationToken = default);

    /// <exception cref="DuplicateSkuException">Já existe um produto com este SKU.</exception>
    Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default);

    /// <summary>
    /// Peça 5: altera só se o produto ainda estiver em <paramref name="expectedVersion"/>, e devolve o documento já
    /// alterado. <c>null</c>: nada casou (não existe, ou está em outra versão).
    /// </summary>
    /// <exception cref="DuplicateSkuException">O SKU pertence a OUTRO produto.</exception>
    Task<Product?> UpdateAsync(
        string id,
        ProductChanges changes,
        long expectedVersion,
        DateTime now,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Peça 6: soma <paramref name="delta"/> ao estoque numa operação atômica e devolve o documento já alterado.
    /// <c>null</c>: nada casou (não existe, ou o estoque sairia de 0..100000).
    /// </summary>
    Task<Product?> ApplyStockMovementAsync(
        string id,
        int delta,
        DateTime now,
        CancellationToken cancellationToken = default);

    /// <summary><c>false</c> se não encontrou.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
