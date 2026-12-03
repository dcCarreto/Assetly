using System.IO;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Miniaturas das fotos dos bens para as tabelas, guardadas em memória enquanto o arquivo não muda.</summary>
internal static class MiniaturaApoio
{
    private static readonly Dictionary<(string Caminho, DateTime Alterado), ImageSource?> Cache = [];

    internal static ImageSource? Carregar(string? caminho)
    {
        if (caminho is null || !File.Exists(caminho))
        {
            return null;
        }

        var chave = (caminho, File.GetLastWriteTimeUtc(caminho));
        if (!Cache.TryGetValue(chave, out var imagem))
        {
            imagem = ImpressaoApoio.Imagem(caminho, 96);
            Cache[chave] = imagem;
        }

        return imagem;
    }
}
