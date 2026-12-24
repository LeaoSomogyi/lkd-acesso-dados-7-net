using Lkd.AcessoDados.Api.Domain;
using Lkd.AcessoDados.Api.Paging;
using Lkd.AcessoDados.Api.Repositories;
using MongoDB.Bson;

namespace Lkd.AcessoDados.Tests.Infrastructure;

/// <summary>
/// Fake em memória do repository: os testes exercitam o pipeline HTTP completo sem precisar de um MongoDB. Imita o
/// comportamento do repo real, inclusive o índice único. As consultas de verdade são conferidas em
/// <c>ProductQueriesTests</c>, pelo BSON que elas geram.
/// </summary>
public sealed class InMemoryProductRepository : IProductRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Product> _store = new();

    /// <summary>O último filtro que chegou à busca.</summary>
    public ProductSearchFilter? LastCriteria { get; private set; }

    /// <summary>A última página pedida, já interpretada pela API.</summary>
    public PageRequest? LastRequest { get; private set; }

    /// <summary>Grava direto, sem passar pela API: serve para montar um documento dos posts antigos.</summary>
    public Product Seed(Product product)
    {
        lock (_gate)
        {
            product.Id ??= ObjectId.GenerateNewId().ToString();
            _store[product.Id] = Clone(product);
            return product;
        }
    }

    public Task<Page<Product>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default) =>
        SearchAsync(ProductSearchFilter.None, request, cancellationToken);

    public Task<Page<Product>> SearchAsync(
        ProductSearchFilter criteria,
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            LastCriteria = criteria;
            LastRequest = request;

            var matches = _store.Values
                .Where(p => criteria.Query is null || p.Name.Contains(criteria.Query, StringComparison.OrdinalIgnoreCase))
                .Where(p => criteria.MinPrice is null || p.Price >= criteria.MinPrice)
                .Where(p => criteria.MaxPrice is null || p.Price <= criteria.MaxPrice)
                .Where(p => criteria.InStock is null || p.Stock > 0 == criteria.InStock)
                .ToList();

            var content = Sort(matches, request.Sort)
                .Skip((int)Math.Min(request.Offset, int.MaxValue))
                .Take(request.Size)
                .Select(Clone)
                .ToList();

            return Task.FromResult(new Page<Product>(content, request, matches.Count));
        }
    }

    public Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_store.TryGetValue(id, out var product) ? Clone(product) : null);
        }
    }

    public Task<Product?> GetBySkuAsync(string sku, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var product = _store.Values.FirstOrDefault(p => p.Sku == sku);
            return Task.FromResult(product is null ? null : Clone(product));
        }
    }

    public Task<IReadOnlyList<Product>> GetLowStockAsync(int threshold, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<Product>>(_store.Values
                .Where(p => p.Stock < threshold)
                .OrderBy(p => p.Stock)
                .ThenBy(p => p.Id, StringComparer.Ordinal)
                .Take(20)
                .Select(Clone)
                .ToList());
        }
    }

    public Task<ProductStats?> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(ProductQueries.Stats(_store.Values.AsQueryable()).FirstOrDefault());
        }
    }

    public Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            product.Id ??= ObjectId.GenerateNewId().ToString();
            EnsureUniqueSku(product.Id, product.Sku);
            _store[product.Id] = Clone(product);
            return Task.FromResult(product);
        }
    }

    public Task<Product?> UpdateAsync(
        string id,
        ProductChanges changes,
        long expectedVersion,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_store.TryGetValue(id, out var product) || product.Version != expectedVersion)
            {
                return Task.FromResult<Product?>(null);
            }

            EnsureUniqueSku(id, changes.Sku);
            product.Name = changes.Name;
            product.Sku = changes.Sku;
            product.Price = changes.Price;
            product.Stock = changes.Stock;
            product.UpdatedAt = now;
            product.Version++;
            return Task.FromResult<Product?>(Clone(product));
        }
    }

    public Task<Product?> ApplyStockMovementAsync(
        string id,
        int delta,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_store.TryGetValue(id, out var product) || product.Stock + delta is < 0 or > ProductQueries.MaxStock)
            {
                return Task.FromResult<Product?>(null);
            }

            product.Stock += delta;
            product.UpdatedAt = now;
            product.Version++;
            return Task.FromResult<Product?>(Clone(product));
        }
    }

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_store.Remove(id));
        }
    }

    /// <summary>O papel do <c>sku_unique</c>.</summary>
    private void EnsureUniqueSku(string id, string sku)
    {
        if (_store.Values.Any(other => other.Sku == sku && other.Id != id))
        {
            throw new DuplicateSkuException(sku);
        }
    }

    /// <summary>Usa a lista branca de produção (as mesmas expressões), com texto em ordem binária, como no Mongo.</summary>
    private static IEnumerable<Product> Sort(IEnumerable<Product> products, IReadOnlyList<SortOrder> sort)
    {
        // Ordenações estáveis, da última chave para a primeira.
        foreach (var order in ProductSort.WithTieBreaker(sort).Reverse())
        {
            var key = ProductSort.Fields[order.Property].Compile();
            products = order.Descending
                ? products.OrderByDescending(key, BinaryComparer)
                : products.OrderBy(key, BinaryComparer);
        }

        return products;
    }

    private static readonly Comparer<object?> BinaryComparer = Comparer<object?>.Create((left, right) =>
        left is string a && right is string b
            ? string.CompareOrdinal(a, b)
            : Comparer<object?>.Default.Compare(left, right));

    private static Product Clone(Product p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        Sku = p.Sku,
        Price = p.Price,
        Stock = p.Stock,
        CreatedAt = p.CreatedAt,
        UpdatedAt = p.UpdatedAt,
        Version = p.Version,
    };
}
