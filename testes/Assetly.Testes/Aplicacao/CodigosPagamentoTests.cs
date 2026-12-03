using System.Globalization;
using Assetly.Aplicacao.Financeiro;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class CodigosPagamentoTests
{
    private static string Barras(string bancoMoeda, int fator, string valor, string livre)
    {
        var semDigito = bancoMoeda + fator.ToString("D4", CultureInfo.InvariantCulture) + valor + livre;
        return bancoMoeda + CodigosPagamento.Modulo11Bancario(semDigito) + semDigito[4..];
    }

    [Fact]
    public void BoletoBancarioPelaLinhaOuPeloCodigoDeBarras()
    {
        var hoje = new DateOnly(2026, 3, 1);
        // Fator 1381 no ciclo novo (recomeçou em 1000 em 22/02/2025) = 10/03/2026.
        var barras = Barras("3419", 1381, "0000012345", "1092345678901234567890123");

        var pelaBarra = CodigosPagamento.LerBoleto(barras, hoje);
        pelaBarra.Valor.ShouldBe(123.45m);
        pelaBarra.Vencimento.ShouldBe(new DateOnly(2026, 3, 10));
        pelaBarra.Emissor.ShouldBe("Itaú");

        var linha = CodigosPagamento.FormatarLinha(pelaBarra);
        var pelaLinha = CodigosPagamento.LerBoleto(linha, hoje);
        pelaLinha.CodigoBarras.ShouldBe(barras);
        CodigosPagamento.Reconhecer(linha, hoje).ShouldBeOfType<DadosBoleto>().Valor.ShouldBe(123.45m);

        var errada = linha.Replace(linha[2], linha[2] == '9' ? '8' : '9');
        Should.Throw<ArgumentException>(() => CodigosPagamento.LerBoleto(errada, hoje));
        Should.Throw<ArgumentException>(() => CodigosPagamento.LerBoleto(barras[..10] + (barras[10] == '1' ? '2' : '1') + barras[11..], hoje));
    }

    [Fact]
    public void FatorDeVencimentoUsaOCicloMaisPertoDeHoje()
    {
        CodigosPagamento.Vencimento(1000, new DateOnly(2025, 3, 1)).ShouldBe(new DateOnly(2025, 2, 22));
        CodigosPagamento.Vencimento(1000, new DateOnly(2000, 7, 1)).ShouldBe(new DateOnly(2000, 7, 3));
        CodigosPagamento.Vencimento(9999, new DateOnly(2025, 2, 20)).ShouldBe(new DateOnly(2025, 2, 21));
        CodigosPagamento.Vencimento(0, new DateOnly(2026, 1, 1)).ShouldBeNull();
    }

    [Fact]
    public void ContaDeConsumoComValorEfetivo()
    {
        var semDigito = "836" + "00000015090" + "00010012345678901234567890123";
        var barras = semDigito[..3] + CodigosPagamento.Modulo10(semDigito) + semDigito[3..];
        barras.Length.ShouldBe(44);

        var conta = CodigosPagamento.LerBoleto(barras, new DateOnly(2026, 3, 1));
        conta.Tipo.ShouldBe(TipoBoleto.Arrecadacao);
        conta.Valor.ShouldBe(150.90m);
        conta.Emissor.ShouldBe("Energia elétrica e gás");
        conta.LinhaDigitavel.Length.ShouldBe(48);
        CodigosPagamento.LerBoleto(conta.LinhaDigitavel, new DateOnly(2026, 3, 1)).CodigoBarras.ShouldBe(barras);
    }

    private static string Campo(string id, string valor) => id + valor.Length.ToString("D2", CultureInfo.InvariantCulture) + valor;

    [Fact]
    public void PixCopiaEColaComValorEChave()
    {
        var conteudo = Campo("00", "01") + Campo("26", Campo("00", "br.gov.bcb.pix") + Campo("01", "fulano@exemplo.com") + Campo("02", "Aluguel")) +
                       Campo("52", "0000") + Campo("53", "986") + Campo("54", "25.50") + Campo("58", "BR") + Campo("59", "FULANO DE TAL") +
                       Campo("60", "SAO PAULO") + Campo("62", Campo("05", "***")) + "6304";
        var pix = conteudo + CodigosPagamento.Crc16(conteudo).ToString("X4", CultureInfo.InvariantCulture);

        var dados = CodigosPagamento.LerPix(pix);
        dados.Recebedor.ShouldBe("FULANO DE TAL");
        dados.Cidade.ShouldBe("SAO PAULO");
        dados.Chave.ShouldBe("fulano@exemplo.com");
        dados.Valor.ShouldBe(25.50m);
        dados.Descricao.ShouldBe("Aluguel");
        dados.Identificador.ShouldBeNull();
        CodigosPagamento.Reconhecer(pix, new DateOnly(2026, 1, 1)).ShouldBeOfType<DadosPix>();
        Should.Throw<ArgumentException>(() => CodigosPagamento.LerPix(pix.Replace("25.50", "95.50")));
    }

    [Fact]
    public void CrcDoExemploDoManualDoBancoCentral() =>
        CodigosPagamento.LerPix("00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D")
            .Recebedor.ShouldBe("Fulano de Tal");

    [Fact]
    public void CodigoDeBarrasDoBoletoLidoDeUmaImagemViraLancamento()
    {
        var barras = Barras("3419", 1381, "0000012345", "1092345678901234567890123");
        var escritor = new ZXing.BarcodeWriterPixelData
        {
            Format = ZXing.BarcodeFormat.ITF,
            Options = new ZXing.Common.EncodingOptions { Width = 900, Height = 160, Margin = 20 }
        };
        var imagem = escritor.Write(barras);

        var lido = Assetly.Infraestrutura.Leitura.LeitorQrCode.LerCodigoPagamento(imagem.Pixels, imagem.Width, imagem.Height);

        lido.ShouldBe(barras);
        var sugestao = Assetly.Apresentacao.Visao.CodigoPagamentoDialogo.Interpretar(lido!, new DateOnly(2026, 3, 1));
        sugestao.Valor.ShouldBe(123.45m);
        sugestao.Data.ShouldBe(new DateOnly(2026, 3, 10));
        sugestao.Descricao.ShouldBe("Boleto Itaú");
        sugestao.Observacoes.ShouldStartWith("Linha digitável: 34191.09230 ");
    }
}
