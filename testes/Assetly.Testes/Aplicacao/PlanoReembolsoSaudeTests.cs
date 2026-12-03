using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Saude;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class PlanoReembolsoSaudeTests
{
    private static ContextoAplicacao Contexto() =>
        ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);

    [Fact]
    public void MensalidadesDoConvenioViramGastosDedutiveisUmaVezSo()
    {
        var contexto = Contexto();
        var ana = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ana", TipoBem.Pessoa, null, null, null, null));
        var convenio = contexto.RegistrarSaude().Executar(new RegistrarSaudeComando(ana.Id, TipoSaude.Convenio, "Unimed",
            new DateOnly(2026, 1, 15), new DateOnly(2026, 12, 31), null));
        contexto.DefinirPlanoConvenio().Executar(convenio.Id, new PlanoConvenio(Dinheiro.De(850m, "BRL"), 31, new DateOnly(2026, 1, 1),
            "Ana e Bia", "parto até 03/2027", "33.000.167/0001-01"));

        contexto.LancarMensalidadesConvenios().Executar(new DateOnly(2026, 4, 29)).ShouldBe(3); // 31/01, 28/02, 31/03
        contexto.LancarMensalidadesConvenios().Executar(new DateOnly(2026, 4, 29)).ShouldBe(0);

        var gastos = contexto.ListarGastosSaude().Executar().OrderBy(g => g.Data).ToList();
        gastos.Select(g => g.Data).ShouldBe([new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31)]);
        gastos.ShouldAllBe(g => g.Tipo == TipoGastoSaude.PlanoDeSaude && g.DedutivelNoIrpf && g.Prestador == "Unimed" && g.DocumentoPrestador == "33000167000101");

        contexto.ExcluirGastoSaude().Executar(gastos[1].Id); // excluída não volta
        contexto.LancarMensalidadesConvenios().Executar(new DateOnly(2026, 5, 31)).ShouldBe(2); // abril e maio
        contexto.ListarGastosSaude().Executar().Count.ShouldBe(4);

        var cancelado = contexto.ListarSaude().Executar().Single();
        contexto.CancelarSaude().Executar(cancelado.Id, new DateOnly(2026, 6, 10));
        contexto.LancarMensalidadesConvenios().Executar(new DateOnly(2026, 12, 31)).ShouldBe(0);
    }

    [Fact]
    public void RelatorioDoIrDescontaOReembolsoEContaOPlano()
    {
        var contexto = Contexto();
        var ana = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ana", TipoBem.Pessoa, null, null, null, null));
        var consulta = contexto.RegistrarGastoSaude().Executar(new RegistrarGastoSaudeComando(ana.Id, TipoGastoSaude.Consulta, "Consulta",
            new DateOnly(2025, 3, 10), 500m, "BRL", "Dr. Silva", "529.982.247-25"));
        contexto.RegistrarGastoSaude().Executar(new RegistrarGastoSaudeComando(ana.Id, TipoGastoSaude.PlanoDeSaude, "Mensalidade",
            new DateOnly(2025, 3, 5), 900m, "BRL", "Unimed", "33000167000101"));
        var exame = contexto.RegistrarGastoSaude().Executar(new RegistrarGastoSaudeComando(ana.Id, TipoGastoSaude.Exame, "Exame",
            new DateOnly(2025, 4, 1), 200m, "BRL", "Lab", "33000167000101"));

        Should.Throw<ArgumentException>(() => contexto.DefinirReembolsoGastoSaude().Executar(consulta.Id, new DateOnly(2025, 3, 11), 600m));
        contexto.DefinirReembolsoGastoSaude().Executar(consulta.Id, new DateOnly(2025, 3, 11), 300m).Reembolso.ShouldBe(SituacaoReembolso.Recebido);
        contexto.DefinirReembolsoGastoSaude().Executar(exame.Id, new DateOnly(2025, 4, 2), null).Reembolso.ShouldBe(SituacaoReembolso.Aguardando);

        var relatorio = contexto.GerarRelatorioIrpf().Executar(2025);

        relatorio.TotalDedutivel.ShouldBe(200m + 900m + 200m);
        relatorio.Pagamentos.Single(p => p.Prestador == "Dr. Silva").Reembolsado.ShouldBe(300m);
        relatorio.ReembolsosAguardando.ShouldBe(1);
        relatorio.ParaTexto().ShouldContain("reembolsado");

        var json = contexto.ExportarDados().Executar();
        var outro = Contexto();
        outro.ImportarDados().Executar(json);
        outro.ListarGastosSaude().Executar().Single(g => g.Id == consulta.Id).ValorReembolsado.ShouldBe(300m);
    }
}
