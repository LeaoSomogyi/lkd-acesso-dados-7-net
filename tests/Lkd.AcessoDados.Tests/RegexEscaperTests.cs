using Lkd.AcessoDados.Api.Repositories;

namespace Lkd.AcessoDados.Tests;

/// <summary>Peça 3: a mesma tabela do repo Java. As duas stacks têm de mandar ao Mongo o mesmo padrão.</summary>
public sealed class RegexEscaperTests
{
    [Theory]
    [InlineData("a.b", @"a\.b")]
    [InlineData("(x)", @"\(x\)")]
    [InlineData("c++", @"c\+\+")]
    [InlineData("50%", "50%")]
    [InlineData("[A-Z]", @"\[A\-Z\]")]
    [InlineData(@"x\y", @"x\\y")]
    [InlineData("ção", "ção")]
    [InlineData("", "")]
    [InlineData("a b#c", "a b#c")] // o Regex.Escape do .NET escaparia o espaço e o #
    [InlineData(@"\^$.|?*+()[]{}-", @"\\\^\$\.\|\?\*\+\(\)\[\]\{\}\-")]
    public void Escape(string text, string expected) => Assert.Equal(expected, RegexEscaper.Escape(text));
}
