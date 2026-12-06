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
        var internet = eventos.Single(e => e.Titulo == "Internet; fibra");
        internet.Modulo.ShouldBe("Finanças");
        internet.Valor.ShouldBe(120m); // o valor vai à parte, não no título (nem no .ics)
        eventos.Single(e => e.Titulo == "Já paga").Pendente.ShouldBeFalse();
        eventos.Select(e => e.Data).ShouldBeInOrder();

        var ics = AgendaVencimentos.ParaIcs(eventos, new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        ics.ShouldStartWith("BEGIN:VCALENDAR\r\n");
        ics.ShouldEndWith("END:VCALENDAR\r\n");
        ics.ShouldContain("Internet\\; fibra");
        ics.ShouldNotContain("Já paga");
        ics.ShouldContain("TRIGGER:-P1D");
        ics.ShouldNotContain("R$");
        ics.Split("\r\n").ShouldAllBe(linha => Encoding.UTF8.GetByteCount(linha) <= 75);
        ics.Split("BEGIN:VEVENT").Length.ShouldBe(eventos.Count(e => e.Pendente) + 1);
    }

    [Fact]
    public void AgrupaOQueEstaEmAbertoPorUrgencia()
    {
        var hoje = new DateOnly(2026, 12, 5);
        EventoAgenda Evento(int dia, bool pendente = true, int mes = 12) =>
            new($"e{mes}-{dia}-{pendente}", new DateOnly(2026, mes, dia), $"Item {dia}", "", "Finanças", pendente);
        var eventos = new[]
        {
            Evento(25, mes: 11), Evento(3), Evento(4, pendente: false), // vencidos (o pago não conta)
            Evento(5), Evento(12),                                      // hoje e o sétimo dia
            Evento(13), Evento(31),                                     // até o fim do mês
            new EventoAgenda("jan", new DateOnly(2027, 1, 10), "Janeiro", "", "Finanças", true),
            new EventoAgenda("longe", hoje.AddDays(AgendaVencimentos.DiasMaisAdiante + 1), "Longe", "", "Finanças", true)
        };

        var grupos = AgendaVencimentos.Agrupar(eventos, hoje);

        grupos.Select(g => g.Urgencia).ShouldBe([UrgenciaAgenda.Vencido, UrgenciaAgenda.ProximosSeteDias, UrgenciaAgenda.AteOFimDoMes, UrgenciaAgenda.MaisAdiante]);
        grupos[0].Eventos.Select(e => e.Data.Day).ShouldBe([25, 3]);
        grupos[1].Eventos.Select(e => e.Data.Day).ShouldBe([5, 12]);
        grupos[2].Eventos.Select(e => e.Data.Day).ShouldBe([13, 31]);
        grupos[3].Eventos.Single().Titulo.ShouldBe("Janeiro");
        AgendaVencimentos.Agrupar([Evento(20)], new DateOnly(2026, 12, 28)).Single().Urgencia.ShouldBe(UrgenciaAgenda.Vencido);
        AgendaVencimentos.Agrupar([], hoje).ShouldBeEmpty();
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
