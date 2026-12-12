using System.Globalization;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public enum SituacaoOrcamento
{
    Folga,
    Atencao,
    Estourado
}

/// <param name="Agendado">Parte do gasto com data depois de hoje (contas do mês ainda por vencer).</param>
public sealed record AcompanhamentoOrcamento(Orcamento Orcamento, decimal Gasto, SituacaoOrcamento Situacao, decimal Agendado = 0)
{
    public decimal Disponivel => Orcamento.LimiteMensal - Gasto;
    public decimal Percentual => Gasto / Orcamento.LimiteMensal;
}

public sealed record ProgressoMeta(Meta Meta, decimal Atual, decimal? PorMes, bool Atingida, bool PrazoVencido)
{
    public decimal Percentual => Math.Min(1, Math.Max(0, Atual / Meta.ValorAlvo));
}

/// <summary>Algo do financeiro que pede atenção. Calculado (não fica gravado): some sozinho quando resolvido. A
/// <see cref="Chave"/> muda quando a situação piora (de "vence em breve" para "atrasado"), para avisar de novo.</summary>
public sealed record PendenciaFinanceira(string Chave, string Titulo, string Mensagem, DateOnly? Prazo, bool Critico);

/// <summary>Orçamento mensal por categoria (e por pessoa), metas de dinheiro guardado e as pendências do financeiro.</summary>
public sealed class PlanejamentoFinanceiro(FonteFinanceira fonte, IRepositorioOrcamento orcamentos, IRepositorioMeta metas)
{
    public const decimal PercentualAtencao = 0.8m;
    public static int DiasAvisoVencimento => Dominio.Compartilhado.Antecedencias.Atual.Financeiro;
    private const string MoedaOrcamento = "BRL";
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    private readonly IRepositorioOrcamento _orcamentos = orcamentos ?? throw new ArgumentNullException(nameof(orcamentos));
    private readonly IRepositorioMeta _metas = metas ?? throw new ArgumentNullException(nameof(metas));

    /// <summary>Cria (sem <paramref name="id"/>) ou altera o orçamento. Um por categoria e pessoa.</summary>
    public Orcamento DefinirOrcamento(OrcamentoId? id, CategoriaId categoria, BemId? titular, decimal limiteMensal)
    {
        var escolhida = _fonte.Categorias.Listar().FirstOrDefault(c => c.Id == categoria) ?? throw new RecursoNaoEncontradoExcecao("categoria não encontrada.");
        if (escolhida.Tipo != TipoCategoria.Despesa)
        {
            throw new ArgumentException("o orçamento é para categorias de despesa.");
        }

        if (titular is not null)
        {
            ApoioCasosUso.ExigirResponsavel(_fonte.Bens, titular, new BemId(Guid.Empty));
        }

        var todos = _orcamentos.Listar();
        if (todos.Any(o => o.CategoriaId == categoria && o.TitularId == titular && o.Id != id))
        {
            throw new InvalidOperationException($"já existe um orçamento para \"{escolhida.Nome}\"{(titular is null ? "" : " desta pessoa")} — edite-o.");
        }

        var orcamento = id is { } existente ? todos.FirstOrDefault(o => o.Id == existente) ?? throw new RecursoNaoEncontradoExcecao("orçamento não encontrado.") : null;
        if (orcamento is null)
        {
            orcamento = Orcamento.Criar(categoria, titular, limiteMensal);
        }
        else
        {
            orcamento.Atualizar(categoria, titular, limiteMensal);
        }

        _orcamentos.Salvar(orcamento);
        return orcamento;
    }

    public void ExcluirOrcamento(OrcamentoId id) => _orcamentos.Excluir(id);

    /// <summary>Quanto foi gasto no mês em cada orçamento: despesas em reais com data no mês (pagas ou não), na categoria ou
    /// numa subcategoria dela, da pessoa do orçamento (ou de todos).</summary>
    public IReadOnlyList<AcompanhamentoOrcamento> Acompanhar(DateOnly mes, IReadOnlyList<MovimentoFinanceiro>? movimentos = null, DateOnly? hoje = null)
    {
        var inicio = new DateOnly(mes.Year, mes.Month, 1);
        var fim = inicio.AddMonths(1).AddDays(-1);
        var pai = _fonte.Categorias.Listar().Where(c => c.PaiId is not null).ToDictionary(c => c.Id, c => c.PaiId!.Value);
        var doMes = (movimentos ?? new LivroCaixa(_fonte).Movimentos())
            .Where(m => m.Tipo == TipoLancamento.Despesa && m.Moeda == MoedaOrcamento && m.Data >= inicio && m.Data <= fim && m.Categoria is not null)
            .ToList();

        return _orcamentos.Listar().Select(o =>
        {
            var doOrcamento = doMes.Where(m => (m.Categoria == o.CategoriaId || pai.GetValueOrDefault(m.Categoria!.Value) == o.CategoriaId)
                                               && (o.TitularId is null || m.Titular == o.TitularId)).ToList();
            var gasto = doOrcamento.Sum(m => m.Valor);
            var situacao = gasto > o.LimiteMensal ? SituacaoOrcamento.Estourado
                : gasto >= o.LimiteMensal * PercentualAtencao ? SituacaoOrcamento.Atencao
                : SituacaoOrcamento.Folga;
            return new AcompanhamentoOrcamento(o, gasto, situacao, hoje is { } dia ? doOrcamento.Where(m => m.Data > dia).Sum(m => m.Valor) : 0);
        }).ToList();
    }

    public Meta SalvarMeta(MetaId? id, string? nome, decimal valorAlvo, DateOnly? prazo, ContaFinanceiraId? conta, decimal guardado)
    {
        if (conta is { } idConta && _fonte.Contas.BuscarPorId(idConta) is null)
        {
            throw new RecursoNaoEncontradoExcecao("conta não encontrada.");
        }

        // O saldo de uma conta é o guardado de uma meta só: duas metas na mesma conta contavam o mesmo dinheiro duas vezes.
        if (conta is not null && _metas.Listar().FirstOrDefault(m => m.ContaId == conta && m.Id != id) is { } outra)
        {
            throw new InvalidOperationException($"a conta \"{_fonte.Contas.BuscarPorId(conta.Value)!.Nome}\" já guarda a meta \"{outra.Nome}\". " +
                                                "Use outra conta ou informe o valor guardado.");
        }

        var meta = id is { } existente ? _metas.Listar().FirstOrDefault(m => m.Id == existente) ?? throw new RecursoNaoEncontradoExcecao("meta não encontrada.") : null;
        if (meta is null)
        {
            meta = Meta.Criar(nome, valorAlvo, prazo, conta, guardado);
        }
        else
        {
            meta.Atualizar(nome, valorAlvo, prazo, conta, guardado);
        }

        _metas.Salvar(meta);
        return meta;
    }

    public void ExcluirMeta(MetaId id) => _metas.Excluir(id);

    public IReadOnlyList<ProgressoMeta> Metas(DateOnly hoje, IReadOnlyList<MovimentoFinanceiro>? movimentos = null)
    {
        var lista = movimentos ?? new LivroCaixa(_fonte).Movimentos();
        var contas = _fonte.Contas.Listar().ToDictionary(c => c.Id);
        return _metas.Listar().Select(m =>
        {
            var atual = m.ContaId is { } conta && contas.TryGetValue(conta, out var ligada) ? LivroCaixa.Saldo(ligada, lista, hoje) : m.Guardado;
            var atingida = atual >= m.ValorAlvo;
            return new ProgressoMeta(m, atual, m.PorMes(atual, hoje), atingida, !atingida && m.Prazo < hoje);
        }).OrderBy(p => p.Atingida).ThenBy(p => p.Meta.Prazo ?? DateOnly.MaxValue).ToList();
    }

    /// <summary>O que pede ação no financeiro: contas a pagar atrasadas ou vencendo, faturas, orçamento estourado, saldo
    /// negativo, cartão acima do limite e metas com prazo vencido. As contas de bens ficam de fora (já viram alerta do bem).</summary>
    public IReadOnlyList<PendenciaFinanceira> Pendencias(DateOnly hoje)
    {
        var movimentos = new LivroCaixa(_fonte).Movimentos();
        var contas = _fonte.Contas.Listar().Where(c => !c.Arquivada).ToList();
        var nomes = contas.ToDictionary(c => c.Id, c => c.Nome);
        var pendencias = new List<PendenciaFinanceira>();

        foreach (var m in movimentos.Where(m => m.Origem == OrigemMovimento.Lancamento && m.PagoEm is null && m.Tipo != TipoLancamento.Receita
                                                && m.Data <= hoje.AddDays(DiasAvisoVencimento)))
        {
            var atrasado = m.Data < hoje;
            pendencias.Add(new PendenciaFinanceira($"lancamento:{m.Id}:{(atrasado ? "atrasado" : "vence")}", atrasado ? "Conta atrasada" : "Conta a pagar",
                $"{m.Descricao}: {Valor(m.Valor, m.Moeda)} — {(atrasado ? "venceu" : "vence")} em {Data(m.Data)}", m.Data, atrasado));
        }

        foreach (var cartao in contas.Where(c => c.EhCartao))
        {
            foreach (var fatura in LivroCaixa.Faturas(cartao, movimentos, hoje).Where(f => f.Restante > 0))
            {
                if (fatura.Status == StatusFatura.Vencida)
                {
                    pendencias.Add(new PendenciaFinanceira($"fatura:{cartao.Id.Valor}:{fatura.Vencimento:yyyyMMdd}:vencida", "Fatura vencida",
                        $"{cartao.Nome}: falta pagar {Valor(fatura.Restante, cartao.Moeda)} da fatura que venceu em {Data(fatura.Vencimento)}", fatura.Vencimento, true));
                }
                else if (fatura.Status == StatusFatura.Fechada && fatura.Vencimento <= hoje.AddDays(DiasAvisoVencimento))
                {
                    pendencias.Add(new PendenciaFinanceira($"fatura:{cartao.Id.Valor}:{fatura.Vencimento:yyyyMMdd}:vence", "Fatura a pagar",
                        $"{cartao.Nome}: {Valor(fatura.Restante, cartao.Moeda)} vence em {Data(fatura.Vencimento)}", fatura.Vencimento, false));
                }
            }

            var devido = -LivroCaixa.Saldo(cartao, movimentos, DateOnly.MaxValue);
            if (cartao.Limite is { } limite && devido > limite)
            {
                pendencias.Add(new PendenciaFinanceira($"limite:{cartao.Id.Valor}", "Limite do cartão",
                    $"{cartao.Nome}: {Valor(devido, cartao.Moeda)} usados de um limite de {Valor(limite, cartao.Moeda)}", null, false));
            }
        }

        foreach (var conta in contas.Where(c => !c.EhCartao))
        {
            var saldo = LivroCaixa.Saldo(conta, movimentos, hoje);
            if (saldo < 0)
            {
                pendencias.Add(new PendenciaFinanceira($"saldo:{conta.Id.Valor}", "Saldo negativo", $"{conta.Nome} está com {Valor(saldo, conta.Moeda)}", null, false));
            }
        }

        var categorias = _fonte.Categorias.Listar().ToDictionary(c => c.Id, c => c.Nome);
        var pessoas = _fonte.Bens.Listar().ToDictionary(b => b.Id, b => b.Nome.Valor);
        foreach (var estourado in Acompanhar(hoje, movimentos).Where(a => a.Situacao == SituacaoOrcamento.Estourado))
        {
            var o = estourado.Orcamento;
            var de = o.TitularId is { } titular && pessoas.TryGetValue(titular, out var pessoa) ? $" ({pessoa})" : string.Empty;
            pendencias.Add(new PendenciaFinanceira($"orcamento:{o.Id.Valor}:{hoje:yyyyMM}", "Orçamento estourado",
                $"{categorias.GetValueOrDefault(o.CategoriaId, "Categoria")}{de}: {Valor(estourado.Gasto, MoedaOrcamento)} de {Valor(o.LimiteMensal, MoedaOrcamento)} neste mês",
                null, false));
        }

        // DARF da renda variável do mês passado (e de antes, ainda sem pagamento lançado na categoria DARF).
        var vendas = _fonte.Ativos.Listar().Select(a => Carteira.Posicao(a, _fonte.Operacoes.Listar(), _ => [], hoje)).SelectMany(p => p.Vendas).ToList();
        if (vendas.Count > 0)
        {
            var darfsPagos = movimentos.Where(m => m.Categoria == CategoriasPadrao.Id(CategoriasPadrao.Darf) && m.PagoEm is not null).ToList();
            var meses = ImpostoRenda.Apurar(vendas, hoje.Year).Concat(hoje.Month == 1 ? ImpostoRenda.Apurar(vendas, hoje.Year - 1) : []);
            foreach (var mes in meses.Where(m => m.Darf6015 + m.Darf4600 > 0 && m.Mes < new DateOnly(hoje.Year, hoje.Month, 1)
                                                 && m.Vencimento >= hoje.AddDays(-60) && m.Vencimento <= hoje.AddDays(10)))
            {
                var pago = darfsPagos.Any(d => d.PagoEm >= mes.Mes.AddMonths(1) && d.PagoEm <= mes.Vencimento.AddDays(60));
                if (!pago)
                {
                    var vencido = mes.Vencimento < hoje;
                    pendencias.Add(new PendenciaFinanceira($"darf:{mes.Mes:yyyyMM}:{(vencido ? "vencido" : "vence")}", vencido ? "DARF vencido" : "DARF a pagar",
                        $"Imposto sobre investimentos de {mes.Mes:MM/yyyy}: {Valor(mes.Darf6015 + mes.Darf4600, MoedaOrcamento)} — vence em {Data(mes.Vencimento)}"
                        + " (lance o pagamento na categoria DARF)", mes.Vencimento, vencido));
                }
            }
        }

        foreach (var meta in Metas(hoje, movimentos).Where(p => p.PrazoVencido))
        {
            pendencias.Add(new PendenciaFinanceira($"meta:{meta.Meta.Id.Valor}", "Meta com prazo vencido",
                $"{meta.Meta.Nome}: {Valor(meta.Atual, MoedaOrcamento)} de {Valor(meta.Meta.ValorAlvo, MoedaOrcamento)}", meta.Meta.Prazo, false));
        }

        return pendencias.OrderByDescending(p => p.Critico).ThenBy(p => p.Prazo ?? DateOnly.MaxValue).ToList();
    }

    private static string Valor(decimal valor, string moeda) =>
        moeda == "BRL" ? valor.ToString("C2", Cultura) : $"{moeda} {valor.ToString("N2", Cultura)}";

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
