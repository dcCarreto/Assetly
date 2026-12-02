using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Manutencao;
using Assetly.Dominio.Saude;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Repositórios que o financeiro usa: os dele e os dos módulos cujos registros também são dinheiro.</summary>
public sealed record FonteFinanceira(
    IRepositorioContaFinanceira Contas,
    IRepositorioCategoria Categorias,
    IRepositorioLancamento Lancamentos,
    IRepositorioVinculoFinanceiro Vinculos,
    IRepositorioConfiguracaoFinanceira Configuracao,
    IRepositorioBem Bens,
    IRepositorioDespesa Despesas,
    IRepositorioManutencao Manutencoes,
    IRepositorioAbastecimento Abastecimentos,
    IRepositorioGastoSaude GastosSaude,
    IRepositorioAtivo Ativos,
    IRepositorioOperacaoInvestimento Operacoes);

/// <summary>Uma linha do livro-caixa: um lançamento do financeiro ou um registro de outro módulo visto como lançamento.</summary>
public sealed record MovimentoFinanceiro(
    OrigemMovimento Origem,
    Guid Id,
    TipoLancamento Tipo,
    ContaFinanceiraId? Conta,
    ContaFinanceiraId? ContaDestino,
    decimal Valor,
    string Moeda,
    DateOnly Data,
    DateOnly? PagoEm,
    string Descricao,
    CategoriaId? Categoria,
    BemId? Titular,
    BemId? Bem,
    int? Parcela = null,
    int? TotalParcelas = null,
    bool Recorrente = false,
    DateOnly? FaturaReferencia = null)
{
    public StatusLancamento StatusEm(DateOnly hoje) =>
        PagoEm is not null ? StatusLancamento.Pago : Data < hoje ? StatusLancamento.Atrasado : StatusLancamento.Previsto;

    /// <summary>Data em que o dinheiro saiu ou entrou (o pagamento; sem ele, o vencimento).</summary>
    public DateOnly DataEfetiva => PagoEm ?? Data;

    /// <summary>Já mexeu no saldo até <paramref name="data"/>.</summary>
    public bool EfetivadoAte(DateOnly data) => PagoEm is { } pago && pago <= data;

    /// <summary>Efeito no saldo de uma conta: + entrada, − saída, 0 se não envolve a conta.</summary>
    public decimal EfeitoEm(ContaFinanceiraId conta) => Tipo switch
    {
        TipoLancamento.Receita when Conta == conta => Valor,
        TipoLancamento.Despesa when Conta == conta => -Valor,
        TipoLancamento.Transferencia when Conta == conta => -Valor,
        TipoLancamento.Transferencia when ContaDestino == conta => Valor,
        _ => 0m
    };
}

public enum StatusFatura
{
    Aberta,
    Fechada,
    Paga,
    Vencida
}

/// <summary>Fatura de um cartão: compras e estornos do ciclo, o que já foi pago e quanto falta.</summary>
public sealed record Fatura(ContaFinanceiraId Cartao, DateOnly Fechamento, DateOnly Vencimento, decimal Compras, decimal Estornos, decimal Pago,
    IReadOnlyList<MovimentoFinanceiro> Movimentos, StatusFatura Status)
{
    public decimal Total => Compras - Estornos;
    public decimal Restante => Math.Max(0, Total - Pago);
}

public sealed record SaldoConta(ContaFinanceira Conta, decimal Atual, decimal PrevistoFimDoMes);

/// <summary>
/// O livro-caixa único: os lançamentos do financeiro mais as contas de veículos e imóveis, as manutenções concluídas com
/// custo, os abastecimentos e os gastos de saúde — esses entram como lançamentos sem ser digitados de novo (o valor e a
/// data continuam no módulo de origem; aqui só se escolhe conta, categoria e titular). Calcula saldos e faturas.
/// </summary>
public sealed class LivroCaixa(FonteFinanceira fonte)
{
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));

    public IReadOnlyList<MovimentoFinanceiro> Movimentos()
    {
        var bens = _fonte.Bens.Listar().ToDictionary(b => b.Id);
        var vinculos = _fonte.Vinculos.Listar().ToDictionary(v => (v.Origem, v.OrigemId));
        var contaPadrao = _fonte.Configuracao.Obter().ContaPadrao is { } idPadrao ? _fonte.Contas.BuscarPorId(idPadrao) : null;

        BemId? Responsavel(BemId bem) =>
            bens.TryGetValue(bem, out var b) ? b.Tipo == TipoBem.Pessoa ? b.Id : b.ResponsavelId : null;

        MovimentoFinanceiro Projetado(OrigemMovimento origem, Guid id, decimal valor, string moeda, DateOnly data, DateOnly? pagoEm, string descricao,
            string chaveCategoria, BemId bem, bool recorrente = false)
        {
            vinculos.TryGetValue((origem, id), out var vinculo);
            // A conta padrão só vale para registros na mesma moeda dela.
            var conta = vinculo?.Conta ?? (contaPadrao is not null && !contaPadrao.Arquivada && contaPadrao.Moeda == moeda ? contaPadrao.Id : null);
            return new MovimentoFinanceiro(origem, id, TipoLancamento.Despesa, conta, null, valor, moeda, data, pagoEm, descricao,
                vinculo?.Categoria ?? CategoriasPadrao.Id(chaveCategoria), vinculo?.Titular ?? Responsavel(bem), bem, Recorrente: recorrente);
        }

        var movimentos = _fonte.Lancamentos.Listar().Select(l => new MovimentoFinanceiro(OrigemMovimento.Lancamento, l.Id.Valor, l.Tipo, l.ContaId,
            l.ContaDestinoId, l.Valor.Valor, l.Valor.CodigoMoeda, l.Data, l.PagoEm, l.Descricao, l.CategoriaId, l.TitularId, l.BemId, l.Parcela,
            l.TotalParcelas, l.Recorrente, l.FaturaReferencia)).ToList();

        movimentos.AddRange(_fonte.Despesas.Listar().Select(d => Projetado(OrigemMovimento.DespesaBem, d.Id.Valor, d.Valor.Valor, d.Valor.CodigoMoeda,
            d.Vencimento, d.PagaEm, d.Descricao, ChaveCategoria(d.Tipo), d.BemId, d.Recorrente)));

        movimentos.AddRange(_fonte.Manutencoes.Listar()
            .Where(m => m.Status == StatusManutencao.Concluida && m.Custo is not null && m.ConcluidaEm is not null)
            .Select(m => Projetado(OrigemMovimento.Manutencao, m.Id.Valor, m.Custo!.Valor, m.Custo.CodigoMoeda, m.ConcluidaEm!.Value, m.ConcluidaEm,
                $"Manutenção: {m.Descricao}", ChaveManutencao(bens.GetValueOrDefault(m.BemId)?.Tipo), m.BemId)));

        movimentos.AddRange(_fonte.Abastecimentos.Listar().Select(a => Projetado(OrigemMovimento.Abastecimento, a.Id.Valor, a.Valor.Valor,
            a.Valor.CodigoMoeda, a.Data, a.Data, string.IsNullOrWhiteSpace(a.Posto) ? "Abastecimento" : $"Abastecimento — {a.Posto}",
            CategoriasPadrao.Combustivel, a.BemId)));

        movimentos.AddRange(_fonte.GastosSaude.Listar().Select(g => Projetado(OrigemMovimento.GastoSaude, g.Id.Valor, g.Valor.Valor,
            g.Valor.CodigoMoeda, g.Data, g.Data, g.Prestador.Length > 0 ? $"{g.Descricao} — {g.Prestador}" : g.Descricao,
            ChaveSaude(g.Tipo), g.BemId)));

        // Investimentos: compra tira dinheiro da conta da corretora e venda devolve (transferência para/de o investimento, não é
        // despesa nem receita); proventos são receita.
        var ativos = _fonte.Ativos.Listar().Where(a => a.ContaId is not null).ToDictionary(a => a.Id);
        movimentos.AddRange(_fonte.Operacoes.Listar().Where(o => ativos.ContainsKey(o.AtivoId)).Select(o =>
        {
            var ativo = ativos[o.AtivoId];
            var nome = ativo.Codigo.Length > 0 ? ativo.Codigo : ativo.Nome;
            var (tipo, conta, destino, descricao, categoria) = o.Tipo switch
            {
                TipoOperacao.Compra => (TipoLancamento.Transferencia, ativo.ContaId, (ContaFinanceiraId?)null, $"Compra {nome} ({o.Quantidade:0.########})", (CategoriaId?)null),
                TipoOperacao.Venda => (TipoLancamento.Transferencia, null, ativo.ContaId, $"Venda {nome} ({o.Quantidade:0.########})", null),
                TipoOperacao.Amortizacao => (TipoLancamento.Transferencia, null, ativo.ContaId, $"Amortização {nome}", null),
                TipoOperacao.Rendimento => (TipoLancamento.Receita, ativo.ContaId, null, $"Rendimento {nome}", CategoriasPadrao.Id(CategoriasPadrao.Rendimentos)),
                TipoOperacao.Jcp => (TipoLancamento.Receita, ativo.ContaId, null, $"JCP {nome}", CategoriasPadrao.Id(CategoriasPadrao.Dividendos)),
                _ => (TipoLancamento.Receita, ativo.ContaId, null, $"Dividendo {nome}", CategoriasPadrao.Id(CategoriasPadrao.Dividendos))
            };
            return new MovimentoFinanceiro(OrigemMovimento.Investimento, o.Id.Valor, tipo, conta, destino, Math.Abs(o.EfeitoNaConta), ativo.Moeda,
                o.Data, o.Data, descricao, categoria, ativo.TitularId, null);
        }));

        return movimentos.OrderByDescending(m => m.Data).ThenBy(m => m.Descricao, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Saldo da conta até a data (pagamentos feitos até ela, a partir da data do saldo inicial).</summary>
    public static decimal Saldo(ContaFinanceira conta, IEnumerable<MovimentoFinanceiro> movimentos, DateOnly ate) =>
        conta.SaldoInicial + movimentos
            .Where(m => m.EfetivadoAte(ate) && m.DataEfetiva >= conta.SaldoInicialEm)
            .Sum(m => m.EfeitoEm(conta.Id));

    public IReadOnlyList<SaldoConta> Saldos(DateOnly hoje)
    {
        var movimentos = Movimentos();
        var fimDoMes = new DateOnly(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month));
        return _fonte.Contas.Listar().Select(conta =>
        {
            var atual = Saldo(conta, movimentos, hoje);
            // Previsto: o atual mais o que ainda vence (ou já venceu sem pagamento) até o fim do mês.
            var aVencer = movimentos.Where(m => m.PagoEm is null && m.Data <= fimDoMes && m.Data >= conta.SaldoInicialEm).Sum(m => m.EfeitoEm(conta.Id))
                + movimentos.Where(m => m.PagoEm is { } pago && pago > hoje && pago <= fimDoMes).Sum(m => m.EfeitoEm(conta.Id));
            return new SaldoConta(conta, atual, atual + aVencer);
        }).ToList();
    }

    /// <summary>Faturas do cartão, da mais recente para a mais antiga. Compras são as despesas no cartão (pela data da
    /// compra), estornos as receitas, e pagamentos as transferências para o cartão (pela fatura indicada nelas).</summary>
    public static IReadOnlyList<Fatura> Faturas(ContaFinanceira cartao, IEnumerable<MovimentoFinanceiro> movimentos, DateOnly hoje)
    {
        if (!cartao.EhCartao || cartao.DiaFechamento is null)
        {
            return [];
        }

        var lista = movimentos.ToList();
        var noCartao = lista.Where(m => m.Conta == cartao.Id && m.Tipo != TipoLancamento.Transferencia).ToList();
        var pagamentos = lista.Where(m => m.Tipo == TipoLancamento.Transferencia && m.ContaDestino == cartao.Id && m.PagoEm is not null)
            .ToLookup(m => m.FaturaReferencia ?? cartao.VencimentoFatura(m.PagoEm!.Value));
        var vencimentos = noCartao.Select(m => cartao.VencimentoFatura(m.Data)).Concat(pagamentos.Select(p => p.Key)).Distinct();

        return vencimentos.Select(vencimento =>
        {
            var doCiclo = noCartao.Where(m => cartao.VencimentoFatura(m.Data) == vencimento).OrderBy(m => m.Data).ToList();
            var compras = doCiclo.Where(m => m.Tipo == TipoLancamento.Despesa).Sum(m => m.Valor);
            var estornos = doCiclo.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor);
            var pago = pagamentos[vencimento].Sum(m => m.Valor);
            var fechamento = cartao.FechamentoDaFatura(vencimento);
            var total = compras - estornos;
            var status = total > 0 && pago >= total ? StatusFatura.Paga
                : hoje < fechamento ? StatusFatura.Aberta
                : total <= 0 ? StatusFatura.Paga
                : hoje > vencimento ? StatusFatura.Vencida
                : StatusFatura.Fechada;
            return new Fatura(cartao.Id, fechamento, vencimento, compras, estornos, pago, doCiclo, status);
        }).OrderByDescending(f => f.Vencimento).ToList();
    }

    internal static string ChaveCategoria(TipoDespesa tipo) => tipo switch
    {
        TipoDespesa.Ipva => CategoriasPadrao.Ipva,
        TipoDespesa.Licenciamento => CategoriasPadrao.Licenciamento,
        TipoDespesa.SeguroVeiculo => CategoriasPadrao.SeguroVeiculo,
        TipoDespesa.Multa => CategoriasPadrao.Multas,
        TipoDespesa.Pedagio => CategoriasPadrao.Pedagio,
        TipoDespesa.Estacionamento => CategoriasPadrao.Estacionamento,
        TipoDespesa.Lavagem => CategoriasPadrao.Lavagem,
        TipoDespesa.Iptu => CategoriasPadrao.Iptu,
        TipoDespesa.Condominio => CategoriasPadrao.Condominio,
        TipoDespesa.Agua => CategoriasPadrao.Agua,
        TipoDespesa.Energia => CategoriasPadrao.Energia,
        TipoDespesa.Gas => CategoriasPadrao.Gas,
        TipoDespesa.Internet => CategoriasPadrao.Internet,
        TipoDespesa.SeguroImovel => CategoriasPadrao.SeguroResidencial,
        TipoDespesa.Aluguel => CategoriasPadrao.Aluguel,
        TipoDespesa.Reforma => CategoriasPadrao.Reforma,
        TipoDespesa.Financiamento => CategoriasPadrao.Parcelas,
        _ => CategoriasPadrao.Outros
    };

    private static string ChaveManutencao(TipoBem? tipo) => tipo switch
    {
        TipoBem.Veiculo => CategoriasPadrao.ManutencaoVeiculo,
        TipoBem.Imovel => CategoriasPadrao.ManutencaoCasa,
        _ => CategoriasPadrao.ManutencaoBens
    };

    private static string ChaveSaude(TipoGastoSaude tipo) => tipo switch
    {
        TipoGastoSaude.Farmacia => CategoriasPadrao.Farmacia,
        TipoGastoSaude.Consulta => CategoriasPadrao.Consultas,
        TipoGastoSaude.Exame => CategoriasPadrao.Exames,
        TipoGastoSaude.Procedimento => CategoriasPadrao.Procedimentos,
        _ => CategoriasPadrao.Saude
    };
}
