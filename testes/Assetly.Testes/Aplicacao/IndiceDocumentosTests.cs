using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Apresentacao.Leitura;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Assetly.Testes.Apresentacao;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class IndiceDocumentosTests
{
    private static bool OcrDisponivel() =>
        Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() is not null || Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Count > 0;

    [Fact]
    public void BuscaGeralAchaPalavraDeDentroDoDocumento()
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var bem = contexto.CadastrarBem().Executar(new CadastrarBemComando("Cozinha nova", TipoBem.Outro, null, null, null, null));
        var arquivo = Path.Combine(Path.GetTempPath(), $"orcamento-{Guid.NewGuid()}.txt");
        File.WriteAllText(arquivo, "Orçamento da marcenaria: armário planejado em MDF, entrega em 30 dias.");
        contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(bem.Id, TipoDocumento.Contrato, "Orçamento", arquivo, new DateOnly(2026, 1, 1)));
        contexto.BuscaGeral().Executar("marcenaria").ShouldBeEmpty();

        var indice = contexto.IndiceDocumentos();
        indice.Pendentes().Count.ShouldBe(1);
        indice.IndexarProximos(10).ShouldBe(1);
        indice.Pendentes().ShouldBeEmpty(); // não lê de novo enquanto o arquivo não mudar

        contexto.BuscaGeral().Executar("armario marcenaria").Single().Titulo.ShouldBe("Orçamento");
    }

    [Fact]
    public void ImagemEPdfSaoLidosPeloOcrDoWindows() => InterfaceWpf.Executar(() =>
    {
        if (!OcrDisponivel())
        {
            return; // computador sem reconhecedor de texto instalado (o Assetly só não indexa imagens nele)
        }

        var imagem = Path.Combine(Path.GetTempPath(), $"nota-{Guid.NewGuid()}.png");
        var visual = new DrawingVisual();
        using (var desenho = visual.RenderOpen())
        {
            desenho.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1200, 300));
            desenho.DrawText(new FormattedText("GELADEIRA FROST FREE", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Arial"), 72, Brushes.Black, 1), new Point(40, 100));
        }

        var bitmap = new RenderTargetBitmap(1200, 300, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        using (var saida = File.Create(imagem))
        {
            var codificador = new PngBitmapEncoder();
            codificador.Frames.Add(BitmapFrame.Create(bitmap));
            codificador.Save(saida);
        }

        ExtratorTextoDocumento.Extrair(imagem)!.ToUpperInvariant().ShouldContain("GELADEIRA");

        var pdf = Path.Combine(Path.GetTempPath(), $"contrato-{Guid.NewGuid()}.pdf");
        File.WriteAllBytes(pdf, PdfMinimo("CONTRATO DE LOCACAO"));
        ExtratorTextoDocumento.Extrair(pdf)!.ToUpperInvariant().ShouldContain("CONTRATO");
    });

    /// <summary>Um PDF de uma página com uma linha de texto grande (Helvetica), com a tabela de referências correta.</summary>
    private static byte[] PdfMinimo(string texto)
    {
        var conteudo = $"BT /F1 48 Tf 40 700 Td ({texto}) Tj ET";
        var objetos = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {conteudo.Length} >>\nstream\n{conteudo}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var posicoes = new List<int>();
        for (var i = 0; i < objetos.Length; i++)
        {
            posicoes.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objetos[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objetos.Length + 1}\n0000000000 65535 f \n");
        foreach (var posicao in posicoes)
        {
            pdf.Append($"{posicao:D10} 00000 n \n");
        }

        pdf.Append($"trailer\n<< /Size {objetos.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
