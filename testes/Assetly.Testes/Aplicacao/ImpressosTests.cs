using System.Windows.Documents;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Apresentacao.Visao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Documento;
using Assetly.Testes.Apresentacao;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ImpressosTests
{
    [Theory]
    [InlineData("1", "um real")]
    [InlineData("21", "vinte e um reais")]
    [InlineData("100", "cem reais")]
    [InlineData("101", "cento e um reais")]
    [InlineData("1001", "mil e um reais")]
    [InlineData("2500", "dois mil e quinhentos reais")]
    [InlineData("1234.56", "mil duzentos e trinta e quatro reais e cinquenta e seis centavos")]
    [InlineData("1000000", "um milhão de reais")]
    [InlineData("2000300", "dois milhões e trezentos reais")]
    [InlineData("0.01", "um centavo")]
    public void ValorPorExtensoComoNoRecibo(string valor, string esperado) =>
        ValorPorExtenso.Reais(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(esperado);

    [Fact]
    public void InventarioSeparaPorComodoEMostraOQueFaltaParaOSeguro() => InterfaceWpf.Executar(() =>
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var hoje = new DateOnly(2026, 6, 1);
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, new DateOnly(2025, 6, 1), 3000m, "BRL", null,
            Inventario: new InventarioBem("Samsung", "QN55", "SN123", "Loja X", "Sala")));
        var geladeira = contexto.CadastrarBem().Executar(new CadastrarBemComando("Geladeira", TipoBem.Eletrodomestico, new DateOnly(2024, 1, 1), 5000m, "BRL", null,
            Inventario: new InventarioBem("Brastemp", null, null, null, "Cozinha")));
        contexto.CadastrarBem().Executar(new CadastrarBemComando("Furadeira", TipoBem.Ferramenta, null, null, null, null));
        var nota = Path.Combine(Path.GetTempPath(), $"nota-{Guid.NewGuid()}.pdf");
        File.WriteAllText(nota, "nf");
        contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(tv.Id, TipoDocumento.NotaFiscal, "NF", nota, hoje));

        var inventario = contexto.Impressos().Inventario(hoje);

        inventario.Comodos.Select(c => c.Comodo).ShouldBe(["Cozinha", "Sala", "Sem cômodo informado"]);
        inventario.Quantidade.ShouldBe(3);
        inventario.SemNotaFiscal.ShouldBe(2);
        inventario.TotalCompra.ShouldBe(8000m);
        var itemTv = inventario.Comodos.Single(c => c.Comodo == "Sala").Itens.Single();
        itemTv.MarcaModelo.ShouldBe("Samsung QN55");
        itemTv.TemNotaFiscal.ShouldBeTrue();

        // Foto: só imagem anexada ao próprio bem.
        var pdf = contexto.ListarDocumentos().Executar().Single();
        Should.Throw<ArgumentException>(() => contexto.Impressos().DefinirFoto(tv.Id, pdf.Id));
        var imagem = Path.Combine(Path.GetTempPath(), $"foto-{Guid.NewGuid()}.png");
        var png = ImpressaoApoio.QrCode("teste", 64);
        using (var arquivo = File.Create(imagem))
        {
            var codificador = new System.Windows.Media.Imaging.PngBitmapEncoder();
            codificador.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(png));
            codificador.Save(arquivo);
        }

        var foto = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(tv.Id, TipoDocumento.Foto, "Foto", imagem, hoje));
        Should.Throw<ArgumentException>(() => contexto.Impressos().DefinirFoto(geladeira.Id, foto.Id));
        contexto.Impressos().DefinirFoto(tv.Id, foto.Id);
        contexto.Impressos().Fotos()[tv.Id].ShouldBe(foto.CaminhoLocal.Valor);
        ImpressaoApoio.Imagem(foto.CaminhoLocal.Valor, 48).ShouldNotBeNull();
        contexto.ExportarDados().Executar().ShouldContain("\"fotos\"");

        // Os documentos impressos se paginam sem erro (inventário, ficha com foto, etiquetas, recibo).
        var documentos = new[]
        {
            ImpressaoApoio.Inventario(inventario),
            ImpressaoApoio.Ficha(contexto.Impressos().Ficha(tv.Id, hoje)),
            ImpressaoApoio.Etiquetas(inventario.Comodos.SelectMany(c => c.Itens).ToList()),
            ImpressaoApoio.Recibo(new ReciboAluguel("Ana", "João", "Rua A, 10", 2500m, hoje, hoje, "São Paulo"))
        };
        foreach (var documento in documentos)
        {
            var paginador = ((IDocumentPaginatorSource)documento).DocumentPaginator;
            paginador.ComputePageCount();
            paginador.PageCount.ShouldBeGreaterThan(0);
        }

        new ReciboAluguel("Ana", "João", "Rua A, 10", 2500m, hoje, hoje, "São Paulo").Texto().ShouldContain("dois mil e quinhentos reais");
        contexto.BuscaGeral().Executar(Impressos.CodigoEtiqueta(tv.Id)).ShouldContain(r => r.Titulo == "TV");
    });
}
