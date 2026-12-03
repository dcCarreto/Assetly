using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class RelogioTests
{
    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora.ToUniversalTime();
    }

    [Fact]
    public void CasosDeUsoUsamOReloginhoDoContexto()
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var fixo = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        contexto.Relogio = new RelogioFixo(fixo);

        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, null, 2000m, "BRL", null, ValorAtual: 1500m));
        tv.ValorInformadoEm.ShouldBe(DateOnly.FromDateTime(fixo.ToLocalTime().DateTime));
        contexto.ExportarDados().Executar().ShouldContain("2026-01-15");

        contexto.ExcluirBem().Executar(tv.Id);
        contexto.LixeiraBens().Listar().Single().ExcluidoEm.ShouldBe(fixo);
        contexto.GerarRelatorioIrpf().Executar(2025).ParaTexto().ShouldContain("Gerado em 15/01/2026");
    }
}
