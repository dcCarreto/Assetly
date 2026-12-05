using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class PainelTests
{
    [Theory]
    [InlineData("Conta vencida em 25/11/2026: IPVA (2/3).", "IPVA (2/3)")]
    [InlineData("Manutenção atrasada desde 02/12/2026: Revisar sensor e lente.", "Revisar sensor e lente")]
    [InlineData("Garantia vencida em 30/11/2026.", "Garantia vencida")]
    [InlineData("Convênio Resgate Demo vencido em 01/12/2026.", "Convênio Resgate Demo vencido")]
    [InlineData("Lembrete sem data", "Lembrete sem data")]
    public void TituloCurtoFicaComOQueVence(string mensagem, string esperado) => ModuloPainel.TituloCurto(mensagem).ShouldBe(esperado);
}
