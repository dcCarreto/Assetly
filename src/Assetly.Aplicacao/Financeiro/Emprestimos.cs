using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public sealed record EmprestimoComando(string? Descricao, TipoEmprestimo Tipo, string? Credor, SistemaAmortizacao Sistema, decimal ValorFinanciado,
    decimal TaxaMensal, int Parcelas, DateOnly PrimeiroVencimento, ContaFinanceiraId Conta, BemId? Titular = null, BemId? Bem = null);

public sealed record SituacaoEmprestimo(Emprestimo Emprestimo, IReadOnlyList<ParcelaEmprestimo> Cronograma, int Pagas, decimal SaldoDevedor,
    ParcelaEmprestimo? Proxima, decimal JurosPagos)
{
    public decimal JurosTotais => Cronograma.Sum(p => p.Juros);
    public bool Quitado => Pagas >= Cronograma.Count;
}

/// <summary>Empréstimos e financiamentos: cadastro, parcelas como lançamentos a pagar e o saldo devedor.</summary>
public sealed class Emprestimos(FonteFinanceira fonte, IRepositorioEmprestimo repositorio)
{
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    private readonly IRepositorioEmprestimo _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));

    public Emprestimo Criar(EmprestimoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var emprestimo = Emprestimo.Criar(comando.Descricao, comando.Tipo, comando.Credor, comando.Sistema, comando.ValorFinanciado, comando.TaxaMensal,
            comando.Parcelas, comando.PrimeiroVencimento, Conta(comando.Conta), Titular(comando.Titular), comando.Bem);
        var parcelas = MontarParcelas(emprestimo, new HashSet<int>()); // valida antes de gravar: nada fica órfão se uma parcela for inválida
        _repositorio.Salvar(emprestimo);
        _fonte.Lancamentos.SalvarTodos(parcelas);
        return emprestimo;
    }

    /// <summary>Altera o empréstimo e refaz as parcelas ainda não pagas (as pagas ficam como estão).</summary>
    public Emprestimo Editar(EmprestimoId id, EmprestimoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var emprestimo = Exigir(id);
        emprestimo.Atualizar(comando.Descricao, comando.Tipo, comando.Credor, comando.Sistema, comando.ValorFinanciado, comando.TaxaMensal,
            comando.Parcelas, comando.PrimeiroVencimento, Conta(comando.Conta), Titular(comando.Titular), comando.Bem);
        var lancamentos = DoEmprestimo(id);
        // Monta (e valida) as parcelas novas antes de gravar ou apagar qualquer coisa: um valor inválido não pode sumir com as antigas.
        var parcelas = MontarParcelas(emprestimo, lancamentos.Where(l => l.PagoEm is not null).Select(l => l.Parcela ?? 0).ToHashSet());
        _repositorio.Salvar(emprestimo);
        _fonte.Lancamentos.ExcluirTodos(lancamentos.Where(l => l.PagoEm is null).Select(l => l.Id));
        _fonte.Lancamentos.SalvarTodos(parcelas);
        return emprestimo;
    }

    /// <summary>Exclui o empréstimo e as parcelas em aberto; as já pagas continuam no histórico.</summary>
    public void Excluir(EmprestimoId id)
    {
        Exigir(id);
        _fonte.Lancamentos.ExcluirTodos(DoEmprestimo(id).Where(l => l.PagoEm is null).Select(l => l.Id));
        _repositorio.Excluir(id);
    }

    public IReadOnlyList<SituacaoEmprestimo> Situacao()
    {
        var lancamentos = _fonte.Lancamentos.Listar().Where(l => l.Origem == OrigemLancamento.Emprestimo).ToList();
        return _repositorio.Listar().Select(e =>
        {
            var cronograma = e.Cronograma();
            var pagas = lancamentos.Where(l => l.OrigemId == e.Id.Valor && l.PagoEm is not null).Select(l => l.Parcela ?? 0).ToHashSet();
            var saldo = cronograma.Where(p => !pagas.Contains(p.Numero)).Sum(p => p.Amortizacao);
            return new SituacaoEmprestimo(e, cronograma, pagas.Count, saldo, cronograma.FirstOrDefault(p => !pagas.Contains(p.Numero)),
                cronograma.Where(p => pagas.Contains(p.Numero)).Sum(p => p.Juros));
        }).ToList();
    }

    private List<Lancamento> MontarParcelas(Emprestimo emprestimo, ISet<int> pagas)
    {
        var conta = _fonte.Contas.BuscarPorId(emprestimo.ContaId)!;
        var categoria = CategoriasPadrao.Id(CategoriasPadrao.Parcelas);
        return emprestimo.Cronograma().Where(p => !pagas.Contains(p.Numero)).Select(p =>
        {
            if (p.Valor < 0.01m)
            {
                throw new ArgumentException("com esse valor e esse prazo a parcela fica abaixo de R$ 0,01 — aumente o valor ou reduza o número de parcelas.");
            }

            var lancamento = Lancamento.Criar(TipoLancamento.Despesa, emprestimo.ContaId, null, Dinheiro.De(p.Valor, conta.Moeda), p.Vencimento,
                $"{emprestimo.Descricao} {p.Numero}/{emprestimo.Parcelas}", categoria, emprestimo.TitularId ?? conta.TitularId, emprestimo.BemId,
                $"Juros {p.Juros:N2} · amortização {p.Amortizacao:N2} · saldo devedor depois {p.SaldoDevedor:N2}");
            lancamento.DefinirParcela(p.Numero, emprestimo.Parcelas, emprestimo.Id.Valor);
            lancamento.DefinirOrigem(OrigemLancamento.Emprestimo, emprestimo.Id.Valor);
            return lancamento;
        }).ToList();
    }

    private List<Lancamento> DoEmprestimo(EmprestimoId id) =>
        _fonte.Lancamentos.Listar().Where(l => l.Origem == OrigemLancamento.Emprestimo && l.OrigemId == id.Valor).ToList();

    private Emprestimo Exigir(EmprestimoId id) =>
        _repositorio.Listar().FirstOrDefault(e => e.Id == id) ?? throw new RecursoNaoEncontradoExcecao("empréstimo não encontrado.");

    private ContaFinanceiraId Conta(ContaFinanceiraId conta)
    {
        var encontrada = _fonte.Contas.BuscarPorId(conta) ?? throw new RecursoNaoEncontradoExcecao("conta não encontrada.");
        return encontrada.Arquivada ? throw new InvalidOperationException($"a conta \"{encontrada.Nome}\" está arquivada.") : conta;
    }

    private BemId? Titular(BemId? titular) =>
        titular is null ? null : ApoioCasosUso.ExigirResponsavel(_fonte.Bens, titular, new BemId(Guid.Empty));
}

/// <summary>Tudo o que se tem menos tudo o que se deve, em reais: bens (valor estimado hoje), saldo das contas e valor dos
/// investimentos, menos financiamentos de bens, saldo devedor dos empréstimos e o devido nos cartões.</summary>
public sealed record PatrimonioConsolidado(decimal Bens, decimal Contas, decimal Investimentos, decimal FinanciamentosBens, decimal Emprestimos, decimal Cartoes)
{
    public decimal TotalAtivos => Bens + Contas + Investimentos;
    public decimal TotalDividas => FinanciamentosBens + Emprestimos + Cartoes;
    public decimal Liquido => TotalAtivos - TotalDividas;

    /// <param name="cambio">Câmbio obtido: contas e investimentos em outra moeda entram convertidos (sem câmbio, ficam de fora).</param>
    public static PatrimonioConsolidado Calcular(ResumoPatrimonio bens, IReadOnlyList<SaldoConta> saldos, IReadOnlyList<PosicaoAtivo> carteira,
        IReadOnlyList<SituacaoEmprestimo> emprestimos, IReadOnlyDictionary<string, Servico.CotacaoCambio>? cambio = null)
    {
        ArgumentNullException.ThrowIfNull(bens);
        decimal? Fator(string moeda) => moeda == CalcularPatrimonio.MoedaTotais ? 1m : cambio is not null && cambio.TryGetValue(moeda, out var c) ? c.Valor : null;
        var contas = saldos.Where(s => !s.Conta.Arquivada && Fator(s.Conta.Moeda) is not null).ToList();
        return new PatrimonioConsolidado(
            bens.ValorAtual,
            contas.Where(s => !s.Conta.EhCartao).Sum(s => s.Atual * Fator(s.Conta.Moeda)!.Value),
            carteira.Where(p => !p.Encerrada && Fator(p.Ativo.Moeda) is not null).Sum(p => p.ValorAtual * Fator(p.Ativo.Moeda)!.Value),
            bens.Dividas,
            emprestimos.Sum(e => e.SaldoDevedor),
            contas.Where(s => s.Conta.EhCartao).Sum(s => Math.Max(0, -s.Atual) * Fator(s.Conta.Moeda)!.Value));
    }
}
