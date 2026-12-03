using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Assetly.Infraestrutura.Seguranca;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Assetly.Apresentacao.Leitura;

/// <summary>
/// Texto de dentro de um documento, com o que já vem no Windows (sem internet): OCR em imagens, páginas de PDF desenhadas e
/// lidas pelo OCR, e o conteúdo de arquivos de texto. Documentos cifrados são lidos decifrados, só em memória.
/// </summary>
internal static class ExtratorTextoDocumento
{
    private static readonly string[] ExtensoesTexto = [".txt", ".csv", ".xml", ".json", ".md", ".html", ".htm"];

    /// <summary>Páginas de PDF lidas (o começo de um contrato ou nota basta para a busca).</summary>
    private const int PaginasPdf = 5;

    internal static string? Extrair(string caminho)
    {
        try
        {
            var extensao = Path.GetExtension(caminho).ToLowerInvariant();
            if (ExtensoesTexto.Contains(extensao))
            {
                using var leitor = new StreamReader(CifraDocumentos.AbrirLeitura(caminho), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var buffer = new char[200_000];
                return new string(buffer, 0, leitor.ReadBlock(buffer, 0, buffer.Length));
            }

            if (extensao == ".pdf")
            {
                return Task.Run(() => LerPdfAsync(caminho)).GetAwaiter().GetResult();
            }

            return LeitorNotaImagem.EhImagem(caminho) ? Task.Run(() => LerImagemAsync(caminho)).GetAwaiter().GetResult() : null;
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException)
        {
            return null; // formato que o Windows não abre: fica sem texto, a busca continua pelo nome
        }
    }

    private static OcrEngine? Motor() =>
        OcrEngine.TryCreateFromUserProfileLanguages()
        ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(m => m is not null);

    private static async Task<IRandomAccessStream> Fluxo(string caminho)
    {
        using var origem = CifraDocumentos.AbrirLeitura(caminho);
        using var memoria = new MemoryStream();
        await origem.CopyToAsync(memoria);
        var fluxo = new InMemoryRandomAccessStream();
        await fluxo.WriteAsync(memoria.ToArray().AsBuffer());
        fluxo.Seek(0);
        return fluxo;
    }

    private static async Task<string?> LerImagemAsync(string caminho)
    {
        if (Motor() is not { } motor)
        {
            return null;
        }

        using var fluxo = await Fluxo(caminho);
        var decodificador = await BitmapDecoder.CreateAsync(fluxo);
        return await Reconhecer(motor, decodificador);
    }

    private static async Task<string?> LerPdfAsync(string caminho)
    {
        if (Motor() is not { } motor)
        {
            return null;
        }

        using var fluxo = await Fluxo(caminho);
        var pdf = await PdfDocument.LoadFromStreamAsync(fluxo);
        var texto = new StringBuilder();
        for (uint indice = 0; indice < Math.Min(pdf.PageCount, PaginasPdf); indice++)
        {
            using var pagina = pdf.GetPage(indice);
            using var imagem = new InMemoryRandomAccessStream();
            await pagina.RenderToStreamAsync(imagem, new PdfPageRenderOptions { DestinationWidth = 1600 });
            imagem.Seek(0);
            texto.AppendLine(await Reconhecer(motor, await BitmapDecoder.CreateAsync(imagem)));
        }

        return texto.ToString();
    }

    private static async Task<string> Reconhecer(OcrEngine motor, BitmapDecoder decodificador)
    {
        var maximo = OcrEngine.MaxImageDimension;
        var escala = Math.Min(1.0, Math.Min((double)maximo / decodificador.OrientedPixelWidth, (double)maximo / decodificador.OrientedPixelHeight));
        var transformacao = new BitmapTransform
        {
            ScaledWidth = (uint)(decodificador.OrientedPixelWidth * escala),
            ScaledHeight = (uint)(decodificador.OrientedPixelHeight * escala)
        };
        using var bitmap = await decodificador.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transformacao,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        var resultado = await motor.RecognizeAsync(bitmap);
        return string.Join('\n', resultado.Lines.Select(l => l.Text));
    }
}
