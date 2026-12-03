using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Assetly.Aplicacao.Financeiro;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Lançamento a partir de um boleto ou Pix: cola a linha digitável / o "copia e cola", ou lê da foto. Tudo no
/// computador, sem internet.</summary>
internal sealed record SugestaoLancamento(decimal? Valor, DateOnly? Data, string Descricao, string Observacoes);

internal static class CodigoPagamentoDialogo
{
    internal static SugestaoLancamento? Pedir()
    {
        var texto = AreaTexto(string.Empty);
        texto.MinHeight = 70;
        var situacao = UiApoio.Texto("Cole a linha digitável do boleto (47 ou 48 números, com ou sem pontos) ou o Pix copia e cola. " +
            "Também dá para ler o código de barras ou o QR Code de uma foto.", 11.5, FontWeights.Normal, (Brush)Application.Current.Resources["TextMuted"]);
        situacao.TextWrapping = TextWrapping.Wrap;
        var lerFoto = AcoesApoio.BotaoSecundario("Ler de uma foto…", () =>
        {
            var caminho = SelecionarImagem();
            if (caminho is null)
            {
                return;
            }

            texto.Text = LerDaImagem(caminho) ?? throw new InvalidOperationException(
                "nenhum código de barras de boleto nem QR Code de Pix foi achado na imagem. Tente uma foto mais próxima, reta e iluminada.");
        });
        lerFoto.HorizontalAlignment = HorizontalAlignment.Left;
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Boleto ou Pix *", texto, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Ou", UiApoio.Coluna(6, lerFoto, situacao), ocupaLinhaToda: true);

        SugestaoLancamento? sugestao = null;
        return MostrarFormulario("Lançar boleto ou Pix", grade, () => sugestao = Interpretar(texto.Text, ContextoApoio.Hoje()), 560) ? sugestao : null;
    }

    internal static SugestaoLancamento Interpretar(string texto, DateOnly hoje) => CodigosPagamento.Reconhecer(texto, hoje) switch
    {
        DadosBoleto boleto => new SugestaoLancamento(boleto.Valor, boleto.Vencimento,
            boleto.Tipo == TipoBoleto.Bancario ? $"Boleto {boleto.Emissor}" : $"Conta: {boleto.Emissor}",
            $"Linha digitável: {CodigosPagamento.FormatarLinha(boleto)}"),
        DadosPix pix => new SugestaoLancamento(pix.Valor, hoje,
            $"Pix para {(pix.Recebedor.Length > 0 ? pix.Recebedor : pix.Chave ?? "recebedor")}{(pix.Descricao is { Length: > 0 } d ? $" — {d}" : string.Empty)}",
            $"Pix{(pix.Chave is { } chave ? $" · chave {chave}" : string.Empty)}{(pix.Cidade.Length > 0 ? $" · {pix.Cidade}" : string.Empty)}" +
            $"{(pix.Identificador is { } id ? $" · identificador {id}" : string.Empty)}"),
        _ => throw new ArgumentException("não reconheci um boleto (47 ou 48 números) nem um Pix copia e cola (começa com 000201).")
    };

    private static string? LerDaImagem(string caminho)
    {
        using var arquivo = File.OpenRead(caminho);
        var quadro = BitmapFrame.Create(arquivo, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var convertido = new FormatConvertedBitmap(quadro, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[convertido.PixelWidth * convertido.PixelHeight * 4];
        convertido.CopyPixels(pixels, convertido.PixelWidth * 4, 0);
        return Infraestrutura.Leitura.LeitorQrCode.LerCodigoPagamento(pixels, convertido.PixelWidth, convertido.PixelHeight);
    }
}
