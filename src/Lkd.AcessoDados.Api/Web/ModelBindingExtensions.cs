using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Lkd.AcessoDados.Api.Web;

public static class ModelBindingExtensions
{
    /// <summary>O que este repo ajusta na entrada do MVC: o nome das chaves do 400, o formato dele e o decimal da URL.</summary>
    public static IServiceCollection AddLkdModelBinding(this IServiceCollection services)
    {
        services.Configure<MvcOptions>(options =>
        {
            // Chaves com o nome JSON ("name") e não o do C# ("Name").
            options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());

            // No início da lista: vence o provider padrão de decimal.
            options.ModelBinderProviders.Insert(0, new StrictDecimalModelBinderProvider());
        });

        // O 400 do [ApiController] já vem pronto; a fábrica só ajusta detalhes (post #6).
        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = InvalidModelStateResponse.Create);

        return services;
    }

    /// <summary>
    /// PEGADINHA: o binder padrão de <c>decimal</c> aceita separador de milhar, então <c>?minPrice=19,90</c> vira 1990, sem
    /// erro. Este recusa a vírgula (400), como o <c>new BigDecimal("19,90")</c> do Java. É o próprio binder do MVC, só com
    /// outro <see cref="NumberStyles"/>.
    /// </summary>
    private sealed class StrictDecimalModelBinderProvider : IModelBinderProvider
    {
        public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
            context.Metadata.UnderlyingOrModelType == typeof(decimal)
                ? new DecimalModelBinder(NumberStyles.Float, context.Services.GetRequiredService<ILoggerFactory>())
                : null;
    }
}
