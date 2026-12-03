using System.Text.RegularExpressions;
using Shouldly;

namespace Assetly.Testes;

public partial class CodificacaoFontesTests
{
    /// <summary>"Saúde" virando "Sa" + "Ã" + "º" + "de": um texto em UTF-8 lido como Windows-1252 e gravado de novo (o Windows PowerShell 5.1 faz isso com arquivos
    /// sem BOM). Os acentos aparecem quebrados na tela sem nenhum teste de comportamento perceber.</summary>
    [GeneratedRegex("[ÃÂ][\u0080-¿]")]
    private static partial Regex AcentoCorrompido();

    [Fact]
    public void NenhumArquivoDoProjetoTemAcentosCorrompidos()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "Assetly.slnx")))
        {
            raiz = raiz.Parent;
        }

        raiz.ShouldNotBeNull("raiz do repositório não encontrada");
        var extensoes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".sql", ".xaml", ".md", ".iss" };
        var arquivos = new[] { "src", "testes", "instalador" }.Select(p => Path.Combine(raiz.FullName, p)).Where(Directory.Exists)
            .SelectMany(p => Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(raiz.FullName, "*.md"))
            .Where(a => extensoes.Contains(Path.GetExtension(a)) && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        arquivos.Count.ShouldBeGreaterThan(100);
        arquivos.Where(a => AcentoCorrompido().IsMatch(File.ReadAllText(a))).Select(a => Path.GetRelativePath(raiz.FullName, a)).ShouldBeEmpty();
    }
}
