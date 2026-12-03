using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Financeiro;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Financeiro;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class DesfazerExclusoesTests
{
    private static readonly DateOnly Hoje = new(2026, 6, 10);
    private static readonly DateTimeOffset Agora = new(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);

    private static ContextoAplicacao Contexto() =>
        ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);

    [Fact]
    public void ParcelasExcluidasEContaPadraoVoltamAoDesfazer()
    {
        var contexto = Contexto();
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, Hoje, null));
        var cartao = contexto.GerenciarContas().Criar(new ContaComando("Reserva", TipoConta.Poupanca, null, "BRL", 0, Hoje, null));
        contexto.RepositorioConfiguracaoFinanceira.Salvar(contexto.RepositorioConfiguracaoFinanceira.Obter() with { ContaPadrao = cartao.Id });
        var parcelas = contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 1200m, Hoje, null, "Geladeira", null,
            Parcelas: 10));

        using (contexto.ExclusoesRecentes().Iniciar("Lançamento: Geladeira", Agora))
        {
            contexto.Lancamentos().Excluir(parcelas[0].Id, tambemProximasParcelas: true).ShouldBe(10);
        }

        using (contexto.ExclusoesRecentes().Iniciar("Conta: Reserva", Agora.AddMinutes(1)))
        {
            contexto.GerenciarContas().Excluir(cartao.Id);
        }

        contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao.ShouldBeNull();
        contexto.FonteFinanceira().Lancamentos.Listar().ShouldBeEmpty();
        contexto.Lancamentos().Excluir(contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 5m, Hoje, null,
            "Fora de um lote", null))[0].Id); // não vira exclusão desfazível

        var recentes = contexto.ExclusoesRecentes().Listar();
        recentes.Select(e => e.Descricao).ShouldBe(["Conta: Reserva", "Lançamento: Geladeira"]);
        recentes.Single(e => e.Descricao.StartsWith("Lançamento", StringComparison.Ordinal)).Registros.ShouldBe(10);

        contexto.ExclusoesRecentes().Desfazer(recentes[0].Lote);
        contexto.ExclusoesRecentes().Desfazer(recentes[1].Lote);

        contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao.ShouldBe(cartao.Id);
        var devolvidas = contexto.FonteFinanceira().Lancamentos.Listar();
        devolvidas.Count.ShouldBe(10);
        devolvidas.Sum(l => l.Valor.Valor).ShouldBe(1200m);
        contexto.ExclusoesRecentes().Listar().ShouldBeEmpty();
        Should.Throw<Exception>(() => contexto.ExclusoesRecentes().Desfazer(recentes[0].Lote));
    }

    [Fact]
    public void DocumentoExcluidoGuardaOArquivoAteVencer()
    {
        var contexto = Contexto();
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, null, null, null, null));
        var origem = Path.Combine(Path.GetTempPath(), $"nota-{Guid.NewGuid()}.pdf");
        File.WriteAllText(origem, "nota");
        var documento = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(tv.Id, TipoDocumento.NotaFiscal, "Nota", origem, Hoje));
        var arquivo = documento.CaminhoLocal.Valor;
        File.Exists(arquivo).ShouldBeTrue();

        using (contexto.ExclusoesRecentes().Iniciar("Documento: Nota", Agora))
        {
            contexto.ExcluirDocumento().Executar(documento.Id);
        }

        File.Exists(arquivo).ShouldBeTrue();
        contexto.ExclusoesRecentes().ArquivosGuardados().ShouldBe([arquivo]);
        contexto.ExclusoesRecentes().Desfazer(contexto.ExclusoesRecentes().Listar().Single().Lote);
        contexto.RepositorioDocumento.BuscarPorId(documento.Id)!.CaminhoLocal.Valor.ShouldBe(arquivo);

        using (contexto.ExclusoesRecentes().Iniciar("Documento: Nota", Agora))
        {
            contexto.ExcluirDocumento().Executar(documento.Id);
        }

        contexto.ExclusoesRecentes().EsvaziarVencidas(Agora.AddDays(29)).ShouldBe(0);
        contexto.ExclusoesRecentes().EsvaziarVencidas(Agora.AddDays(30)).ShouldBe(1);
        File.Exists(arquivo).ShouldBeFalse();
    }

    [Fact]
    public void ExclusaoEmCascataDoBancoTambemVolta()
    {
        var contexto = Contexto();
        var ana = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ana", TipoBem.Pessoa, null, null, null, null));
        var categoria = contexto.GerenciarCategorias().Criar("Mercado", TipoCategoria.Despesa, null);
        contexto.PlanejamentoFinanceiro().DefinirOrcamento(null, categoria.Id, ana.Id, 800m);

        using (contexto.ExclusoesRecentes().Iniciar("Categoria: Mercado", Agora))
        {
            contexto.GerenciarCategorias().Excluir(categoria.Id); // o orçamento vai junto, pelo banco
        }

        contexto.PlanejamentoFinanceiro().Acompanhar(Hoje).ShouldBeEmpty();
        contexto.ExclusoesRecentes().Desfazer(contexto.ExclusoesRecentes().Listar().Single().Lote);
        contexto.PlanejamentoFinanceiro().Acompanhar(Hoje).Single().Orcamento.LimiteMensal.ShouldBe(800m);
    }

    [Fact]
    public void VinculoFipeVaiNaExportacaoEVoltaDaLixeira()
    {
        var contexto = Contexto();
        var carro = contexto.CadastrarBem().Executar(new CadastrarBemComando("Gol", TipoBem.Veiculo, null, null, null, null));
        contexto.RepositorioFipe.Salvar(new Assetly.Aplicacao.Repositorio.VinculoFipe(carro.Id, Assetly.Aplicacao.Servico.TipoVeiculoFipe.Carro,
            "005340-6", "2015-1", "Gol 1.0", 32000m, "junho de 2026", Hoje));

        contexto.ExportarDados().Executar().ShouldContain("005340-6");
        contexto.ExcluirBem().Executar(carro.Id);
        contexto.RepositorioFipe.Listar().ShouldBeEmpty();

        contexto.LixeiraBens().Restaurar(contexto.LixeiraBens().Listar().Single().Id);
        contexto.RepositorioFipe.Listar().Single().CodigoFipe.ShouldBe("005340-6");
    }
}
