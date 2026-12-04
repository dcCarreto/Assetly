using System.Windows;
using System.Windows.Controls;
using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class EntradaCampoTests
{
    /// <summary>Ao sair do campo, o valor aparece como foi entendido; o que não confere fica como está e marcado.</summary>
    [Theory]
    [InlineData("Dinheiro", "1234,5", "1.234,50")]
    [InlineData("Dinheiro", "89.90", "89,90")]
    [InlineData("DinheiroComSinal", "-350", "-350,00")]
    [InlineData("Numero", "0,005", "0,005")]
    [InlineData("Inteiro", "52300", "52.300")]
    [InlineData("Dia", "07", "7")]
    [InlineData("CpfCnpj", "52998224725", "529.982.247-25")]
    [InlineData("Cep", "01310100", "01310-100")]
    [InlineData("Uf", "sp", "SP")]
    [InlineData("Placa", "abc1234", "ABC-1234")]
    [InlineData("Placa", "ABC1D23", "ABC1D23")]
    [InlineData("CodigoFipe", "0010049", "001004-9")]
    public void FormataAoSairDoCampo(string entrada, string digitado, string esperado) => InterfaceWpf.Executar(() =>
    {
        var campo = SairDoCampo(entrada, digitado);
        campo.Text.ShouldBe(esperado);
        campo.ReadLocalValue(Control.BorderBrushProperty).ShouldBe(DependencyProperty.UnsetValue);
    });

    [Theory]
    [InlineData("Dinheiro", "-5")]
    [InlineData("Dia", "32")]
    [InlineData("Ano", "1850")]
    [InlineData("CpfCnpj", "11111111111")]
    [InlineData("Cep", "0131")]
    [InlineData("Uf", "XX")]
    [InlineData("Chassi", "9BW")]
    public void MarcaOQueNaoConfere(string entrada, string digitado) => InterfaceWpf.Executar(() =>
    {
        var campo = SairDoCampo(entrada, digitado);
        campo.Text.ShouldBe(digitado);
        campo.ReadLocalValue(Control.BorderBrushProperty).ShouldNotBe(DependencyProperty.UnsetValue);
    });

    private static TextBox SairDoCampo(string entrada, string digitado)
    {
        var campo = DialogoApoio.CampoTexto("dica", digitado, Enum.Parse<Entrada>(entrada));
        campo.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
        return campo;
    }
}
