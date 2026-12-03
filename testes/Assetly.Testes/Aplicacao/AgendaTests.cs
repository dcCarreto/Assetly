using System.Text;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Financeiro;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Garantia;
using Assetly.Dominio.Manutencao;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class AgendaTests
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Now);

    [Fact]
    public void AgendaJuntaOsVencimentosDeTodosOsModulos()
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV sala", TipoBem.Eletronico, Hoje.AddYears(-1), 3000m, "BRL", null));
        contexto.RegistrarGarantia().Executar(new RegistrarGarantiaComando(tv.Id, TipoGarantia.Fabricante, "Samsung", Hoje.AddYears(-1), Hoje.AddDays(10), null));
        contexto.AgendarManutencao().Executar(new AgendarManutencaoComando(tv.Id, TipoManutencao.Limpeza, "Limpeza", Hoje.AddDays(-3)));
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, Hoje.AddMonths(-1), null));
        contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 120m, Hoje.AddDays(5), null, "Internet; fibra", null));
        contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 50m, Hoje.AddDays(2), Hoje, "Já paga", null));

        var eventos = contexto.AgendaVencimentos().Eventos(Hoje, Hoje.AddDays(30));

        eventos.ShouldContain(e => e.Titulo == "Fim da garantia: TV sala" && e.Modulo == "Garantias");
        eventos.ShouldContain(e => e.Titulo == "Manutenção: Limpeza" && e.Data < Hoje && e.Pendente); // atrasada entra
        eventos.Single(e => e.Titulo.StartsWith("Pagar: Internet", StringComparison.Ordinal)).Modulo.ShouldBe("Finanças");
        eventos.Single(e => e.Titulo.StartsWith("Pagar: Já paga", StringComparison.Ordinal)).Pendente.ShouldBeFalse();
        eventos.Select(e => e.Data).ShouldBeInOrder();

        var ics = AgendaVencimentos.ParaIcs(eventos, new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        ics.ShouldStartWith("BEGIN:VCALENDAR\r\n");
        ics.ShouldEndWith("END:VCALENDAR\r\n");
        ics.ShouldContain("Internet\\; fibra");
        ics.ShouldNotContain("Já paga");
        ics.ShouldContain("TRIGGER:-P1D");
        ics.Split("\r\n").ShouldAllBe(linha => Encoding.UTF8.GetByteCount(linha) <= 75);
        ics.Split("BEGIN:VEVENT").Length.ShouldBe(eventos.Count(e => e.Pendente) + 1);
    }

    [Fact]
    public void AluguelDoImovelViraReceitaMensalUmaVezSo()
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var apartamento = contexto.CadastrarBem().Executar(new CadastrarBemComando("Apartamento", TipoBem.Imovel, null, null, null, null));
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, Hoje, null));

        var aluguel = contexto.Lancamentos().ProgramarAluguel(apartamento.Id, conta.Id, 2500m, Hoje.AddDays(5), "João");

        aluguel.Tipo.ShouldBe(TipoLancamento.Receita);
        aluguel.Recorrente.ShouldBeTrue();
        aluguel.BemId.ShouldBe(apartamento.Id);
        aluguel.Descricao.ShouldBe("Aluguel — João");
        aluguel.CategoriaId.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido));
        Should.Throw<InvalidOperationException>(() => contexto.Lancamentos().ProgramarAluguel(apartamento.Id, conta.Id, 2500m, Hoje.AddDays(5), null));
    }
}
