namespace Lkd.AcessoDados.Api.Domain;

/// <summary>
/// O produto não existe (ou o id não é um ObjectId válido). O <c>GlobalExceptionHandler</c> traduz para 404; a mensagem
/// vira o <c>detail</c> do ProblemDetails (mesmo texto do repo Java).
/// </summary>
public sealed class ProductNotFoundException : Exception
{
    private ProductNotFoundException(string message)
        : base(message)
    {
    }

    public static ProductNotFoundException ById(string id) => new($"Product '{id}' was not found.");

    public static ProductNotFoundException BySku(string sku) => new($"Product with SKU '{sku}' was not found.");
}
