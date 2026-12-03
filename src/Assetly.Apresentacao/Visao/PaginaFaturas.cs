using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record FaturaLinha(
    string Chave, string Cartao, string Vencimento, string Fechamento, string Total, string Pago, string Restante, string Status, string StatusClasse,
    string LinhaClasse, Fatura Origem, ContaFinanceira Conta)
{
    public DateOnly VencimentoOrdenacao => Origem.Vencimento;
    public decimal TotalOrdenacao => Origem.Total;
    public decimal RestanteOrdenacao => Origem.Restante;
}

/// <summary>Faturas dos cartões de crédito: compras do ciclo (inclusive parcelas e o que vem dos outros módulos), o que já
/// foi pago e quanto falta. Pagar a fatura é uma transferência da conta escolhida para o cartão.</summary>
internal sealed class PaginaFaturas : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<FaturaLinha> _filtro;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Cartões";
    public UIElement Conteudo { get; }

    internal PaginaFaturas(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por cartão", "Novo cartão", () => PaginaContas.AbrirFormulario(_contexto, null, TipoConta.CartaoCredito));

        _filtro = new FiltroTabela<FaturaLinha>(_tabela, l => l.Chave, l => $"{l.Cartao} {l.Status}",
        [
            new("A pagar", l => l.Origem.Status != StatusFatura.Paga),
            new("Vencidas", l => l.Origem.Status == StatusFatura.Vencida),
            new("Pagas", l => l.Origem.Status == StatusFatura.Paga),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma fatura. Cadastre um cartão (com os dias de fechamento e vencimento) e lance as compras nele — as faturas aparecem aqui." };
        _filtro.ConectarBusca(busca);

        var contextual = BarraContextual(_tabela,
        [
            ("Pagar fatura", () => Pagar(Selecionada())),
            ("Ver compras", () => VerCompras(Selecionada()))
        ], []);

        Conteudo = TelaComTabela(Titulo, "Faturas dos cartões de crédito: o que fecha, o que vence e o que já foi pago.", direita,
            _filtro.Barra, _tabela, contextual, BarraResumoTabela(_resumoEsquerda, _resumoDireita), _indicadores);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => PaginaContas.AbrirFormulario(_contexto, null, TipoConta.CartaoCredito), () => Pagar(Selecionada()), null);
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var movimentos = _contexto.LivroCaixa().Movimentos();
        var cartoes = _contexto.RepositorioContaFinanceira.Listar().Where(c => c.EhCartao).ToList();
        var faturas = cartoes.SelectMany(c => LivroCaixa.Faturas(c, movimentos, hoje).Select(f => (Cartao: c, Fatura: f))).ToList();

        var aPagar = faturas.Where(f => f.Fatura.Status is StatusFatura.Fechada or StatusFatura.Vencida).ToList();
        _resumoEsquerda.Text = $"Fechadas a pagar: {Formatador.TotalComSinal(aPagar.Select(f => (f.Fatura.Restante, f.Cartao.Moeda)))}"
            + $" · em aberto (ainda somando): {Formatador.TotalComSinal(faturas.Where(f => f.Fatura.Status == StatusFatura.Aberta).Select(f => (f.Fatura.Total, f.Cartao.Moeda)))}";
        var comLimite = cartoes.Where(c => c.Limite is not null && !c.Arquivada).ToList();
        var devido = comLimite.ToDictionary(c => c.Id, c => -LivroCaixa.Saldo(c, movimentos, DateOnly.MaxValue));
        _resumoDireita.Text = comLimite.Count == 0 ? string.Empty
            : "Limite livre: " + string.Join(" · ", comLimite.Select(c => $"{c.Nome} {Formatador.Valor(c.Limite!.Value - devido[c.Id], c.Moeda)}"));

        var vencidas = faturas.Count(f => f.Fatura.Status == StatusFatura.Vencida);
        var limiteTotal = comLimite.Where(c => c.Moeda == ApoioFichas.MoedaPadrao).Sum(c => c.Limite!.Value);
        var usado = comLimite.Where(c => c.Moeda == ApoioFichas.MoedaPadrao).Sum(c => Math.Max(0, devido[c.Id]));
        var uso = limiteTotal > 0 ? usado / limiteTotal : (decimal?)null;
        _indicadores.Mostrar(
            new Indicador("Fechadas a pagar", Formatador.TotalComSinal(aPagar.Select(f => (f.Fatura.Restante, f.Cartao.Moeda))),
                vencidas == 0 ? "nenhuma vencida" : $"{vencidas} vencida(s) — juros do rotativo", vencidas > 0 ? "StatusPerigo" : null),
            new Indicador("Faturas abertas", Formatador.TotalComSinal(faturas.Where(f => f.Fatura.Status == StatusFatura.Aberta).Select(f => (f.Fatura.Total, f.Cartao.Moeda))), "ainda somando compras"),
            new Indicador("Uso do limite", uso is null ? "—" : uso.Value.ToString("P0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
                uso is null ? "cadastre o limite dos cartões" : $"livre {Formatador.Valor(limiteTotal - usado, ApoioFichas.MoedaPadrao)}", uso > 0.8m ? "StatusAviso" : null,
                Dica: "Quanto do limite total dos cartões está comprometido, somando faturas e parcelas futuras."));

        _filtro.AtualizarDados(faturas.Select(f =>
        {
            var (texto, classe, linha) = Status(f.Fatura.Status);
            var moeda = f.Cartao.Moeda;
            return new FaturaLinha($"{f.Cartao.Id.Valor}:{f.Fatura.Vencimento:yyyyMMdd}", f.Cartao.Nome, Formatador.Data(f.Fatura.Vencimento),
                Formatador.Data(f.Fatura.Fechamento), Formatador.Valor(f.Fatura.Total, moeda), Formatador.Valor(f.Fatura.Pago, moeda),
                Formatador.Valor(f.Fatura.Restante, moeda), texto, classe, linha, f.Fatura, f.Cartao);
        }).OrderByDescending(l => l.Origem.Vencimento).ToList());
    }

    private FaturaLinha Selecionada() => Selecionado<FaturaLinha>(_tabela, "Selecione uma fatura.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Cartão", nameof(FaturaLinha.Cartao), Estrela(1.4), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Status", nameof(FaturaLinha.Status), nameof(FaturaLinha.StatusClasse), new DataGridLength(100)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Fecha em", nameof(FaturaLinha.Fechamento), new DataGridLength(100)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vence em", nameof(FaturaLinha.Vencimento), new DataGridLength(100), nameof(FaturaLinha.VencimentoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Total", nameof(FaturaLinha.Total), new DataGridLength(124), nameof(FaturaLinha.TotalOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Pago", nameof(FaturaLinha.Pago), new DataGridLength(124)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Falta", nameof(FaturaLinha.Restante), new DataGridLength(124), nameof(FaturaLinha.RestanteOrdenacao)));
        TabelaApoio.ConfigurarLinhas<FaturaLinha>(_tabela, l => l.LinhaClasse, null, VerCompras);
    }

    private void Pagar(FaturaLinha linha)
    {
        if (linha.Origem.Restante <= 0)
        {
            throw new InvalidOperationException("esta fatura não tem nada a pagar.");
        }

        var origem = ComboContas(_contexto, linha.Conta.ContaPagamentoId, filtro: c => !c.EhCartao && c.Moeda == linha.Conta.Moeda);
        var valor = CampoTexto("Valor pago", TextoValor(linha.Origem.Restante));
        var data = DataPicker(Hoje());
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Pagar com a conta *", origem, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Valor (parcial é aceito) *", valor);
        AdicionarCampo(grade, 1, 1, "Data do pagamento *", data);
        if (MostrarFormulario($"Pagar fatura {linha.Cartao} — vence {linha.Vencimento}", grade, () =>
                _contexto.Lancamentos().PagarFatura(linha.Conta.Id, linha.Origem.Vencimento, ContaObrigatoria(origem, "escolha a conta que paga a fatura."),
                    DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor pago."), DataObrigatoria(data, "pagamento")), 560))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void VerCompras(FaturaLinha linha)
    {
        var moeda = linha.Conta.Moeda;
        var compras = linha.Origem.Movimentos.Select(m =>
            $"{Formatador.Data(m.Data)}   {Formatador.Valor(ValorComSinal(m), moeda),14}   {m.Descricao}{(m.TotalParcelas is { } total ? $" ({m.Parcela}/{total})" : string.Empty)}");
        var texto = linha.Origem.Movimentos.Count == 0 ? "Nenhuma compra neste ciclo." : string.Join("\n", compras);
        MostrarInformacao($"Fatura {linha.Cartao} — vence {linha.Vencimento}",
            $"{texto}\n\nTotal {linha.Total} · pago {linha.Pago} · falta {linha.Restante}");
    }
}
