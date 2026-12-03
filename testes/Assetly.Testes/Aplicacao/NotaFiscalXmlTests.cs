using Assetly.Aplicacao.CasoDeUso;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class NotaFiscalXmlTests
{
    private static string Chave()
    {
        // UF 35, 03/2026, CNPJ fictício, modelo 55, série 1, número 4567, emissão normal, código 12345678.
        var semDigito = "35" + "2603" + "11222333000181" + "55" + "001" + "000004567" + "1" + "12345678";
        var soma = 0;
        var peso = 2;
        for (var i = semDigito.Length - 1; i >= 0; i--)
        {
            soma += (semDigito[i] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        var digito = 11 - soma % 11;
        return semDigito + (digito >= 10 ? 0 : digito);
    }

    private static string Xml(string chave) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <NFe><infNFe Id="NFe{chave}" versao="4.00">
            <ide><mod>55</mod><dhEmi>2026-03-14T10:22:00-03:00</dhEmi></ide>
            <emit><CNPJ>11222333000181</CNPJ><xNome>LOJA EXEMPLO LTDA</xNome><xFant>Loja Exemplo</xFant></emit>
            <det nItem="1"><prod><cProd>123</cProd><xProd>SMART TV LED 55 POL</xProd><uCom>UN</uCom><qCom>1.0000</qCom><vProd>2899.90</vProd><vDesc>100.00</vDesc></prod></det>
            <det nItem="2"><prod><cProd>456</cProd><xProd>CADEIRA ESCRITORIO</xProd><uCom>UN</uCom><qCom>2.0000</qCom><vProd>900.00</vProd></prod></det>
            <det nItem="3"><prod><cProd>789</cProd><xProd>CABO HDMI</xProd><uCom>UN</uCom><qCom>1.0000</qCom><vProd>39.90</vProd></prod></det>
            <total><ICMSTot><vNF>3739.80</vNF></ICMSTot></total>
          </infNFe></NFe>
        </nfeProc>
        """;

    [Fact]
    public void XmlDaNotaViraUmBemPorProdutoEscolhidoComANotaAnexada()
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var chave = Chave();
        var arquivo = Path.Combine(Path.GetTempPath(), $"nfe-{Guid.NewGuid()}.xml");
        File.WriteAllText(arquivo, Xml(chave));

        var nota = ImportarNotaFiscalXml.Ler(arquivo);
        nota.Chave.ShouldBe(chave);
        nota.Emissao.ShouldBe(new DateOnly(2026, 3, 14));
        nota.Emitente.ShouldBe("Loja Exemplo");
        nota.ValorTotal.ShouldBe(3739.80m);
        nota.Itens.Select(i => i.Valor).ShouldBe([2799.90m, 900m, 39.90m]);
        ImportarNotaFiscalXml.SugerirTipo(nota.Itens[0].Descricao).ShouldBe(TipoBem.Eletronico);
        ImportarNotaFiscalXml.SugerirTipo(nota.Itens[1].Descricao).ShouldBe(TipoBem.Movel);

        var importar = contexto.ImportarNotaFiscalXml();
        importar.JaImportada(nota).ShouldBeFalse();
        var bens = importar.Executar(arquivo, [new ItemParaBem(0, "TV da sala", TipoBem.Eletronico), new ItemParaBem(1, "Cadeiras", TipoBem.Movel)], "Sala", null);

        bens.Count.ShouldBe(2);
        bens[0].PrecoCompra!.Valor.ShouldBe(2799.90m);
        bens[0].CompradoEm.ShouldBe(new DateOnly(2026, 3, 14));
        bens[0].Inventario.Loja.ShouldBe("Loja Exemplo");
        bens[1].Observacoes.ShouldContain("2 UN");
        var documentos = contexto.ListarDocumentos().Executar();
        documentos.Count.ShouldBe(2);
        documentos.ShouldAllBe(d => d.Tipo == TipoDocumento.NotaFiscal && d.ChaveAcesso == chave);
        importar.JaImportada(nota).ShouldBeTrue();
    }

    [Fact]
    public void ArquivoQueNaoENotaEhRecusado()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"outro-{Guid.NewGuid()}.xml");
        File.WriteAllText(arquivo, "<raiz><a>1</a></raiz>");
        Should.Throw<ArgumentException>(() => ImportarNotaFiscalXml.Ler(arquivo));
        File.WriteAllText(arquivo, "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><x>&e;</x>");
        Should.Throw<ArgumentException>(() => ImportarNotaFiscalXml.Ler(arquivo)); // DTD proibida: nada de ler arquivos do disco
    }
}
