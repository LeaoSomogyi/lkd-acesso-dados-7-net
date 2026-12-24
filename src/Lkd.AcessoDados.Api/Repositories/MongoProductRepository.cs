using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Paging;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Linq;

namespace Lkd.AcessoDados.Api.Repositories;

/// <summary>
/// Implementação com o driver oficial <c>MongoDB.Driver</c>: um método por operação, cada um à vista. Scoped; o
/// <see cref="IMongoClient"/> e o <see cref="IMongoDatabase"/> são singleton (pool de conexões, thread-safe).
/// </summary>
/// <remarks>
/// O ÚNICO lugar do repo com <c>try/catch</c> de negócio: ele traduz "chave duplicada" em <see cref="DuplicateSkuException"/>.
/// No Java o Spring Data já entrega <c>DuplicateKeyException</c>, venha de qual operação vier.
/// </remarks>
public sealed class MongoProductRepository(IMongoDatabase database) : IProductRepository
{
    public const string CollectionName = "products";

    private const int LowStockLimit = 20;

    // O padrão do driver é Before: sem isto, o PUT responderia o documento ANTIGO. Java: FindAndModifyOptions.returnNew(true).
    private static readonly FindOneAndUpdateOptions<Product> ReturnUpdated = new() { ReturnDocument = ReturnDocument.After };

    private readonly IMongoCollection<Product> _collection = database.GetCollection<Product>(CollectionName);

    public Task<Page<Product>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default) =>
        SearchAsync(ProductSearchFilter.None, request, cancellationToken);

    public async Task<Page<Product>> SearchAsync(
        ProductSearchFilter criteria,
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        var filter = ProductQueries.Search(criteria);

        // O skip do driver é int. Uma página tão distante está vazia de qualquer jeito: nem consulta, só conta.
        var products = request.Offset > int.MaxValue
            ? new List<Product>()
            : await _collection
                .Find(filter)
                .Sort(ProductQueries.Sort(request.Sort))
                .Skip((int)request.Offset)
                .Limit(request.Size)
                .ToListAsync(cancellationToken);

        var total = await PageTotals.ResolveAsync(
            request,
            products.Count,
            () => _collection.CountDocumentsAsync(filter, cancellationToken: cancellationToken));

        return new Page<Product>(products, request, total);
    }

    public async Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        // Id que não é ObjectId => tratamos como "não encontrado" (404), igual ao repo Java.
        if (!ObjectId.TryParse(id, out _))
        {
            return null;
        }

        return await _collection.Find(ProductQueries.ById(id)).FirstOrDefaultAsync(cancellationToken);
    }

    /// <remarks>
    /// Java: só a assinatura <c>findFirstBySkuOrderByIdAsc(String sku)</c>. A ordem só importa num volume antigo com SKUs
    /// repetidos: os dois repos devolvem o mesmo produto.
    /// </remarks>
    public async Task<Product?> GetBySkuAsync(string sku, CancellationToken cancellationToken = default) =>
        await _collection
            .Find(p => p.Sku == sku)
            .Sort(Builders<Product>.Sort.Ascending(p => p.Id))
            .FirstOrDefaultAsync(cancellationToken);

    /// <remarks>Java: só a assinatura <c>findTop20ByStockLessThanOrderByStockAscIdAsc(int threshold)</c>.</remarks>
    public async Task<IReadOnlyList<Product>> GetLowStockAsync(int threshold, CancellationToken cancellationToken = default) =>
        await _collection
            .Find(p => p.Stock < threshold)
            .Sort(Builders<Product>.Sort.Ascending(p => p.Stock).Ascending(p => p.Id))
            .Limit(LowStockLimit)
            .ToListAsync(cancellationToken);

    public async Task<ProductStats?> GetStatsAsync(CancellationToken cancellationToken = default) =>
        await ProductQueries.Stats(_collection.AsQueryable()).FirstOrDefaultAsync(cancellationToken);

    public async Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        // Gera o ObjectId no cliente (explícito, sem depender de convenção do driver).
        product.Id ??= ObjectId.GenerateNewId().ToString();

        try
        {
            await _collection.InsertOneAsync(product, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            throw new DuplicateSkuException(product.Sku, ex);
        }

        return product;
    }

    public async Task<Product?> UpdateAsync(
        string id,
        ProductChanges changes,
        long expectedVersion,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            return null;
        }

        try
        {
            // Conferir a versão, gravar e devolver o resultado numa ida só. O UpdateOneAsync não devolve o documento.
            return await _collection.FindOneAndUpdateAsync(
                ProductQueries.ByIdAndVersion(id, expectedVersion),
                ProductQueries.Replace(changes, now),
                ReturnUpdated,
                cancellationToken);
        }
        // PEGADINHA: aqui a duplicidade chega como MongoCommandException, e não como MongoWriteException (a do insert):
        // findAndModify é um COMANDO, não uma operação de escrita. Capturar só a outra transformaria o 409 em 500.
        catch (MongoCommandException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            throw new DuplicateSkuException(changes.Sku, ex);
        }
    }

    public async Task<Product?> ApplyStockMovementAsync(
        string id,
        int delta,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            return null;
        }

        return await _collection.FindOneAndUpdateAsync(
            ProductQueries.CanMoveStock(id, delta),
            ProductQueries.MoveStock(delta, now),
            ReturnUpdated,
            cancellationToken);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            return false;
        }

        var result = await _collection.DeleteOneAsync(ProductQueries.ById(id), cancellationToken);

        return result.DeletedCount > 0;
    }
}
