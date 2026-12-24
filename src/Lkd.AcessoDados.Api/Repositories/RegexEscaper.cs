using System.Text;

namespace Lkd.AcessoDados.Api.Repositories;

/// <summary>
/// Peça 3: escapa o <c>q</c> para ele virar texto literal na <c>$regex</c>. O repo Java tem a mesma função e a mesma tabela
/// de testes, para as duas stacks mandarem ao Mongo exatamente o mesmo padrão.
/// </summary>
/// <remarks>
/// Por que não <c>Regex.Escape</c>? Ele foi feito para a regex do .NET: escapa também espaço e <c>#</c>. O
/// <c>Pattern.quote</c> do Java usa outra técnica (<c>\Q...\E</c>). Os dois funcionariam, mas seriam consultas diferentes.
/// </remarks>
public static class RegexEscaper
{
    private const string Metacharacters = @"\^$.|?*+()[]{}-";

    public static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (Metacharacters.Contains(character))
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }
}
