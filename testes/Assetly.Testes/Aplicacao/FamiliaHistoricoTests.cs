using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Repositorio;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class FamiliaHistoricoTests
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Today);

    private static ContextoAplicacao Contexto() =>
        ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);

    [Fact]
    public void DadosDaPessoaDependentesEAgendaDeSaude()
    {
        var contexto = Contexto();
        var bia = contexto.CadastrarBem().Executar(new CadastrarBemComando("Bia", TipoBem.Pessoa, null, null, null, null));
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, null, null, null, null));
        var familia = contexto.Familia();

        Should.Throw<ArgumentException>(() => familia.SalvarDados(new DadosPessoa(bia.Id, "123", null, "filha", true), Hoje));
        Should.Throw<ArgumentException>(() => familia.SalvarDados(new DadosPessoa(tv.Id, string.Empty, null, string.Empty, false), Hoje));
        var nascimento = Hoje.AddYears(-21).AddDays(10); // faz 21 anos daqui a 10 dias
        familia.SalvarDados(new DadosPessoa(bia.Id, "529.982.247-25", nascimento, "filha", true), Hoje);
        familia.Dados(bia.Id).Cpf.ShouldBe("52998224725");
        familia.Dados(bia.Id).IdadeEm(Hoje).ShouldBe(20);
        familia.DependentesNoIr().ShouldBe(1);
        familia.DependentesParaTexto(Hoje.Year).ShouldContain("529.982.247-25");

        familia.SalvarCompromisso(new CompromissoSaude(Guid.Empty, bia.Id, TipoCompromissoSaude.Vacina, "Reforço antitetânica", Hoje.AddDays(5), null, "Posto", false));
        var receita = familia.SalvarCompromisso(new CompromissoSaude(Guid.Empty, bia.Id, TipoCompromissoSaude.Receita, "Remédio controlado", Hoje.AddDays(-2),
            Hoje.AddDays(28), "Dra. Ana", false));
        Should.Throw<ArgumentException>(() => familia.SalvarCompromisso(receita with { ValidoAte = Hoje.AddDays(-10) }));

        var eventos = contexto.AgendaVencimentos().Eventos(Hoje, Hoje.AddDays(60));
        eventos.ShouldContain(e => e.Titulo == "Vacina: Reforço antitetânica" && e.Modulo == "Saúde da família");
        eventos.ShouldContain(e => e.Titulo == "Vence: Remédio controlado");
        eventos.ShouldContain(e => e.Titulo == "Bia faz 21 anos");

        var json = contexto.ExportarDados().Executar();
        var outro = Contexto();
        outro.ImportarDados().Executar(json);
        outro.Familia().Dados(bia.Id).DependenteIr.ShouldBeTrue();
        outro.Familia().Compromissos().Count.ShouldBe(2);
    }

    [Fact]
    public void HistoricoAnotaCriacaoAlteracaoEExclusaoComOComputador()
    {
        var contexto = Contexto();
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, null, null, null, null));
        contexto.EditarBem().Executar(new EditarBemComando(tv.Id, "TV da sala", TipoBem.Eletronico, null, null, null, null));
        contexto.RegistrarGarantia().Executar(new RegistrarGarantiaComando(tv.Id, Assetly.Dominio.Garantia.TipoGarantia.Fabricante, "Samsung", Hoje.AddYears(-1),
            Hoje.AddYears(1), null));
        contexto.ExcluirBem().Executar(tv.Id);

        var doBem = contexto.RepositorioHistorico.Listar(bem: tv.Id);
        doBem.Select(e => (e.Tabela, e.Acao)).ShouldContain(("bens", 'I'));
        doBem.Select(e => (e.Tabela, e.Acao)).ShouldContain(("bens", 'U'));
        doBem.Select(e => (e.Tabela, e.Acao)).ShouldContain(("garantias", 'I'));
        doBem.Select(e => (e.Tabela, e.Acao)).ShouldContain(("bens", 'D'));
        doBem.ShouldAllBe(e => e.Dispositivo == Environment.MachineName);
        contexto.RepositorioHistorico.Listar().ShouldNotContain(e => e.Tabela == "alertas");
    }
}
