using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public sealed record ContaComando(string? Nome, TipoConta Tipo, string? Instituicao, string? Moeda, decimal SaldoInicial, DateOnly SaldoInicialEm,
    BemId? Titular, decimal? Limite = null, int? DiaFechamento = null, int? DiaVencimento = null, ContaFinanceiraId? ContaPagamento = null);

/// <summary>Contas e cartões: criar, editar, arquivar e excluir (só sem movimentos — com histórico, arquive).</summary>
public sealed class GerenciarContas(FonteFinanceira fonte)
{
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));

    public ContaFinanceira Criar(ContaComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var conta = ContaFinanceira.Criar(comando.Nome, comando.Tipo, comando.Instituicao, comando.Moeda, comando.SaldoInicial, comando.SaldoInicialEm,
            Titular(comando.Titular));
        conta.DefinirCartao(comando.Limite, comando.DiaFechamento, comando.DiaVencimento, comando.ContaPagamento);
        _fonte.Contas.Salvar(conta);
        return conta;
    }

    public ContaFinanceira Editar(ContaFinanceiraId id, ContaComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var conta = Exigir(id);
        conta.Atualizar(comando.Nome, comando.Tipo, comando.Instituicao, comando.Moeda, comando.SaldoInicial, comando.SaldoInicialEm, Titular(comando.Titular));
        conta.DefinirCartao(comando.Limite, comando.DiaFechamento, comando.DiaVencimento, comando.ContaPagamento);
        _fonte.Contas.Salvar(conta);
        return conta;
    }

    public void Arquivar(ContaFinanceiraId id, bool arquivar)
    {
        var conta = Exigir(id);
        if (arquivar)
        {
            conta.Arquivar();
        }
        else
        {
            conta.Reativar();
        }

        _fonte.Contas.Salvar(conta);
    }

    public void Excluir(ContaFinanceiraId id)
    {
        var conta = Exigir(id);
        if (_fonte.Lancamentos.Listar().Any(l => l.ContaId == id || l.ContaDestinoId == id))
        {
            throw new InvalidOperationException($"\"{conta.Nome}\" tem lançamentos. Para tirá-la de uso sem perder o histórico, arquive a conta.");
        }

        if (_fonte.Configuracao.Obter().ContaPadrao == id)
        {
            _fonte.Configuracao.Salvar(_fonte.Configuracao.Obter() with { ContaPadrao = null });
        }

        _fonte.Contas.Excluir(id);
    }

    internal ContaFinanceira Exigir(ContaFinanceiraId id) =>
        _fonte.Contas.BuscarPorId(id) ?? throw new RecursoNaoEncontradoExcecao("conta não encontrada.");

    private BemId? Titular(BemId? titular) =>
        titular is null ? null : ApoioCasosUso.ExigirResponsavel(_fonte.Bens, titular, new BemId(Guid.Empty));
}

/// <summary>Categorias: as do sistema sempre existem (e são criadas na primeira vez); o usuário cria, renomeia e oculta.</summary>
public sealed class GerenciarCategorias(IRepositorioCategoria repositorio, IRepositorioLancamento lancamentos, IRepositorioVinculoFinanceiro vinculos)
{
    private readonly IRepositorioCategoria _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));

    /// <summary>Cria as categorias do sistema que faltam (sem desfazer o que o usuário renomeou ou ocultou).</summary>
    public void GarantirPadrao()
    {
        var existentes = _repositorio.Listar().Select(c => c.Id).ToHashSet();
        var faltando = CategoriasPadrao.Todas.Select(CategoriasPadrao.Criar).Where(c => !existentes.Contains(c.Id)).ToList();
        if (faltando.Count > 0)
        {
            _repositorio.SalvarTodos(faltando);
        }
    }

    public Categoria Criar(string? nome, TipoCategoria tipo, CategoriaId? pai)
    {
        if (pai is { } idPai && Exigir(idPai) is { } categoriaPai && (categoriaPai.PaiId is not null || categoriaPai.Tipo != tipo))
        {
            throw new ArgumentException("a subcategoria precisa ficar numa categoria principal do mesmo tipo (receita ou despesa).");
        }

        var categoria = Categoria.Criar(nome, tipo, pai);
        _repositorio.Salvar(categoria);
        return categoria;
    }

    public void Renomear(CategoriaId id, string? nome)
    {
        var categoria = Exigir(id);
        categoria.Renomear(nome);
        _repositorio.Salvar(categoria);
    }

    public void Ocultar(CategoriaId id, bool ocultar)
    {
        var categoria = Exigir(id);
        if (ocultar)
        {
            categoria.Ocultar();
        }
        else
        {
            categoria.Mostrar();
        }

        _repositorio.Salvar(categoria);
    }

    public void Excluir(CategoriaId id)
    {
        var categoria = Exigir(id);
        if (categoria.Sistema)
        {
            throw new InvalidOperationException("categorias do sistema não podem ser excluídas — oculte-a se não usar.");
        }

        var todas = _repositorio.Listar();
        var ids = todas.Where(c => c.PaiId == id).Select(c => c.Id).Append(id).ToHashSet();
        if (lancamentos.Listar().Any(l => l.CategoriaId is { } c && ids.Contains(c)) || vinculos.Listar().Any(v => v.Categoria is { } c && ids.Contains(c)))
        {
            throw new InvalidOperationException($"\"{categoria.Nome}\" está em uso por lançamentos. Mude a categoria deles ou oculte esta.");
        }

        foreach (var excluir in ids)
        {
            _repositorio.Excluir(excluir);
        }
    }

    private Categoria Exigir(CategoriaId id) =>
        _repositorio.Listar().FirstOrDefault(c => c.Id == id) ?? throw new RecursoNaoEncontradoExcecao("categoria não encontrada.");
}

/// <param name="Parcelas">1 = à vista. Mais de uma: uma por mês (no cartão, cada uma cai na fatura do mês).</param>
/// <param name="ValorEhDaParcela">Falso: <paramref name="Valor"/> é o total, dividido entre as parcelas (centavos na 1ª).</param>
public sealed record LancamentoComando(
    TipoLancamento Tipo,
    ContaFinanceiraId Conta,
    ContaFinanceiraId? ContaDestino,
    decimal Valor,
    DateOnly Data,
    DateOnly? PagoEm,
    string? Descricao,
    CategoriaId? Categoria,
    BemId? Titular = null,
    BemId? Bem = null,
    string? Observacoes = null,
    int Parcelas = 1,
    bool ValorEhDaParcela = false,
    bool Recorrente = false,
    DateOnly? FaturaReferencia = null);

/// <summary>Lançamentos do financeiro: registrar (à vista, parcelado ou recorrente), editar, pagar, desfazer e excluir. Os
/// registros de outros módulos vistos no livro-caixa são pagos no módulo deles (a conta de bem, aqui também) e têm só conta,
/// categoria e titular escolhidos aqui (<see cref="DefinirVinculo"/>).</summary>
public sealed class Lancamentos(FonteFinanceira fonte)
{
    public const int MaximoParcelas = 420;

    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));

    public IReadOnlyList<Lancamento> Registrar(LancamentoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Parcelas is < 1 or > MaximoParcelas)
        {
            throw new ArgumentException($"número de parcelas deve ser de 1 a {MaximoParcelas}.");
        }

        if (comando.Recorrente && comando.Parcelas > 1)
        {
            throw new ArgumentException("um lançamento recorrente não tem parcelas: o do mês seguinte é gerado quando este é pago.");
        }

        PagoNaoFuturo(comando.PagoEm);
        var conta = Conta(comando.Conta);
        var destino = comando.ContaDestino is { } idDestino ? Conta(idDestino) : null;
        ValidarCategoria(comando.Tipo, comando.Categoria);
        if (destino is not null && destino.Moeda != conta.Moeda)
        {
            throw new ArgumentException("transferências entre contas de moedas diferentes não são suportadas: lance uma despesa numa e uma receita na outra.");
        }

        var titular = comando.Titular ?? conta.TitularId;
        var total = Math.Round(comando.Valor, 2, MidpointRounding.AwayFromZero);
        var valorParcela = comando.ValorEhDaParcela || comando.Parcelas == 1 ? total : Math.Floor(total * 100 / comando.Parcelas) / 100;
        var grupo = Guid.NewGuid();
        var lancamentos = Enumerable.Range(1, comando.Parcelas).Select(numero =>
        {
            var valor = numero == 1 && !comando.ValorEhDaParcela && comando.Parcelas > 1 ? total - valorParcela * (comando.Parcelas - 1) : valorParcela;
            var data = comando.Data.AddMonths(numero - 1);
            var lancamento = Lancamento.Criar(comando.Tipo, conta.Id, destino?.Id, Dinheiro.De(valor, conta.Moeda), data, comando.Descricao,
                comando.Categoria, titular, comando.Bem, comando.Observacoes);
            if (comando.Parcelas > 1)
            {
                lancamento.DefinirParcela(numero, comando.Parcelas, grupo);
            }

            lancamento.DefinirRecorrencia(comando.Recorrente);
            lancamento.DefinirFatura(comando.FaturaReferencia);
            // Compra no cartão já aconteceu: entra na fatura (cada parcela na data dela). Fora do cartão, paga só se informado.
            if (conta.EhCartao && comando.Tipo != TipoLancamento.Transferencia)
            {
                lancamento.Pagar(data);
            }
            else if (comando.PagoEm is { } pagoEm && numero == 1)
            {
                lancamento.Pagar(pagoEm);
            }

            return lancamento;
        }).ToList();

        _fonte.Lancamentos.SalvarTodos(lancamentos);
        return lancamentos;
    }

    public Lancamento Editar(LancamentoId id, LancamentoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var lancamento = Exigir(id);
        PagoNaoFuturo(comando.PagoEm);
        var conta = Conta(comando.Conta);
        if (comando.ContaDestino is { } idDestino)
        {
            Conta(idDestino);
        }

        ValidarCategoria(comando.Tipo, comando.Categoria);
        lancamento.Atualizar(comando.Tipo, conta.Id, comando.ContaDestino, Dinheiro.De(comando.Valor, conta.Moeda), comando.Data, comando.Descricao,
            comando.Categoria, comando.Titular ?? conta.TitularId, comando.Bem, comando.Observacoes);
        lancamento.DefinirRecorrencia(comando.Recorrente && lancamento.TotalParcelas is null);
        lancamento.DefinirFatura(comando.FaturaReferencia);
        if (lancamento.PagoEm != comando.PagoEm)
        {
            if (lancamento.PagoEm is not null)
            {
                lancamento.DesfazerPagamento();
            }

            if (comando.PagoEm is { } pagoEm)
            {
                lancamento.Pagar(pagoEm);
            }
        }

        _fonte.Lancamentos.Salvar(lancamento);
        return lancamento;
    }

    /// <summary>Paga um movimento do livro-caixa: um lançamento (recorrente gera o do mês seguinte) ou uma conta de bem.</summary>
    public void Pagar(OrigemMovimento origem, Guid id, DateOnly pagoEm)
    {
        if (origem == OrigemMovimento.DespesaBem)
        {
            new PagarDespesa(_fonte.Despesas).Executar(new DespesaId(id), pagoEm);
            return;
        }

        if (origem != OrigemMovimento.Lancamento)
        {
            throw new InvalidOperationException("este registro já entra como pago (na data dele).");
        }

        var lancamento = Exigir(new LancamentoId(id));
        PagoNaoFuturo(pagoEm);
        lancamento.Pagar(pagoEm);
        var proximo = lancamento.Recorrente && !_fonte.Lancamentos.Listar().Any(lancamento.EhProximaRecorrencia) ? lancamento.ProximaRecorrencia() : null;
        _fonte.Lancamentos.SalvarTodos(proximo is null ? [lancamento] : [lancamento, proximo]);
    }

    /// <summary>Mesma regra das despesas de bens: o que o usuário marca como pago não pode estar no futuro.</summary>
    private static void PagoNaoFuturo(DateOnly? pagoEm)
    {
        if (pagoEm is { } data)
        {
            Validacao.ExigirDataNaoFutura(data, "data do pagamento", DateOnly.FromDateTime(DateTime.Now));
        }
    }

    public void DesfazerPagamento(OrigemMovimento origem, Guid id)
    {
        if (origem == OrigemMovimento.DespesaBem)
        {
            new DesfazerPagamentoDespesa(_fonte.Despesas).Executar(new DespesaId(id));
            return;
        }

        if (origem != OrigemMovimento.Lancamento)
        {
            throw new InvalidOperationException("este registro é pago na data dele; para mudar, edite-o no módulo de origem.");
        }

        var lancamento = Exigir(new LancamentoId(id));
        lancamento.DesfazerPagamento();
        _fonte.Lancamentos.Salvar(lancamento);
    }

    /// <param name="tambemProximasParcelas">Numa parcela, exclui também as seguintes do mesmo parcelamento.</param>
    public int Excluir(LancamentoId id, bool tambemProximasParcelas = false)
    {
        var lancamento = Exigir(id);
        var ids = tambemProximasParcelas && lancamento.GrupoId is { } grupo
            ? _fonte.Lancamentos.Listar().Where(l => l.GrupoId == grupo && l.Parcela >= lancamento.Parcela).Select(l => l.Id).ToList()
            : [id];
        _fonte.Lancamentos.ExcluirTodos(ids);
        return ids.Count;
    }

    /// <summary>Conta, categoria e titular de um registro de outro módulo no financeiro (nulo = o padrão).</summary>
    public void DefinirVinculo(OrigemMovimento origem, Guid id, ContaFinanceiraId? conta, CategoriaId? categoria, BemId? titular)
    {
        if (origem is OrigemMovimento.Lancamento or OrigemMovimento.Investimento)
        {
            throw new InvalidOperationException(origem == OrigemMovimento.Lancamento
                ? "para um lançamento do financeiro, use Editar."
                : "a conta de um investimento é escolhida no cadastro dele, em Investimentos.");
        }

        if (conta is { } idConta)
        {
            Conta(idConta);
        }

        ValidarCategoria(TipoLancamento.Despesa, categoria);
        _fonte.Vinculos.Salvar(new VinculoFinanceiro(origem, id, conta, categoria, titular));
    }

    /// <summary>Deixa ligados ao bem exatamente os lançamentos de <paramref name="ligados"/>: liga os novos (IPTU, IPVA, seguro
    /// pagos pelo financeiro) e solta os que eram dele e saíram da lista. Devolve quantos mudaram.</summary>
    public int LigarAoBem(BemId bem, IReadOnlyCollection<LancamentoId> ligados)
    {
        _ = _fonte.Bens.BuscarPorId(bem) ?? throw new Excecao.RecursoNaoEncontradoExcecao("bem não encontrado.");
        var mudados = _fonte.Lancamentos.Listar().Where(l => (l.BemId == bem) != ligados.Contains(l.Id)).ToList();
        foreach (var lancamento in mudados)
        {
            lancamento.DefinirBem(ligados.Contains(lancamento.Id) ? bem : null);
        }

        _fonte.Lancamentos.SalvarTodos(mudados);
        return mudados.Count;
    }

    public void DefinirContaPadrao(ContaFinanceiraId? conta)
    {
        if (conta is { } id)
        {
            Conta(id);
        }

        _fonte.Configuracao.Salvar(_fonte.Configuracao.Obter() with { ContaPadrao = conta });
    }

    /// <summary>Aluguel de um imóvel alugado como receita mensal recorrente (pagar gera a do mês seguinte). Um por imóvel.</summary>
    public Lancamento ProgramarAluguel(BemId imovel, ContaFinanceiraId conta, decimal valor, DateOnly primeiroVencimento, string? inquilino)
    {
        var categoria = CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido);
        if (_fonte.Lancamentos.Listar().Any(l => l.BemId == imovel && l.CategoriaId == categoria && l.Recorrente && l.PagoEm is null))
        {
            throw new InvalidOperationException("este imóvel já tem o aluguel programado em Finanças › Lançamentos (edite-o lá).");
        }

        var descricao = string.IsNullOrWhiteSpace(inquilino) ? "Aluguel recebido" : $"Aluguel — {inquilino.Trim()}";
        return Registrar(new LancamentoComando(TipoLancamento.Receita, conta, null, valor, primeiroVencimento, null, descricao, categoria, Bem: imovel,
            Recorrente: true)).Single();
    }

    /// <summary>Paga (total ou parcialmente) a fatura do cartão que vence em <paramref name="vencimentoFatura"/>: uma
    /// transferência da conta escolhida para o cartão.</summary>
    public Lancamento PagarFatura(ContaFinanceiraId cartao, DateOnly vencimentoFatura, ContaFinanceiraId contaOrigem, decimal valor, DateOnly pagoEm)
    {
        var contaCartao = Conta(cartao);
        if (!contaCartao.EhCartao)
        {
            throw new ArgumentException("a conta escolhida não é um cartão de crédito.");
        }

        return Registrar(new LancamentoComando(TipoLancamento.Transferencia, contaOrigem, cartao, valor, pagoEm, pagoEm,
            $"Fatura {contaCartao.Nome} — vence {vencimentoFatura:dd/MM/yyyy}", null, FaturaReferencia: vencimentoFatura)).Single();
    }

    private Lancamento Exigir(LancamentoId id) =>
        _fonte.Lancamentos.BuscarPorId(id) ?? throw new RecursoNaoEncontradoExcecao("lançamento não encontrado.");

    private ContaFinanceira Conta(ContaFinanceiraId id)
    {
        var conta = _fonte.Contas.BuscarPorId(id) ?? throw new RecursoNaoEncontradoExcecao("conta não encontrada.");
        return conta.Arquivada ? throw new InvalidOperationException($"a conta \"{conta.Nome}\" está arquivada. Reative-a para lançar nela.") : conta;
    }

    private void ValidarCategoria(TipoLancamento tipo, CategoriaId? id)
    {
        if (id is null || tipo == TipoLancamento.Transferencia)
        {
            return;
        }

        var categoria = _fonte.Categorias.Listar().FirstOrDefault(c => c.Id == id) ?? throw new RecursoNaoEncontradoExcecao("categoria não encontrada.");
        var esperado = tipo == TipoLancamento.Receita ? TipoCategoria.Receita : TipoCategoria.Despesa;
        if (categoria.Tipo != esperado)
        {
            throw new ArgumentException($"\"{categoria.Nome}\" é uma categoria de {(categoria.Tipo == TipoCategoria.Receita ? "receita" : "despesa")}.");
        }
    }
}
