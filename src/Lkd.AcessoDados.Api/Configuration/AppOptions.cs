using System.ComponentModel.DataAnnotations;

namespace Lkd.AcessoDados.Api.Configuration;

/// <summary>
/// Seção <c>App</c> do appsettings. Sobrescrevível por variável de ambiente: <c>App__ApiKey</c>. Validada no STARTUP
/// (<see cref="AppOptionsExtensions.AddAppOptions"/>).
/// </summary>
/// <remarks>Java: <c>@ConfigurationProperties("app") @Validated record AppProperties(@NotBlank String apiKey)</c>.</remarks>
public sealed class AppOptions
{
    public const string SectionName = "App";

    [Required(ErrorMessage = "App:ApiKey é obrigatória (env App__ApiKey).")]
    public string ApiKey { get; set; } = string.Empty;
}

public static class AppOptionsExtensions
{
    /// <summary>
    /// Bind + validação. Sem o <c>ValidateOnStart</c>, a configuração errada só apareceria na primeira requisição que
    /// lesse as options; com ele, o app NÃO SOBE.
    /// </summary>
    public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}
