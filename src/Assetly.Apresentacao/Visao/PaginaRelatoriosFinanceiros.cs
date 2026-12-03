using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record RelatorioLinha(string Chave, string Rotulo, string A, string B, string C, string Barra, string LinhaClasse, decimal Ordenacao);

internal enum TipoRelatorio
{
    Fluxo,
    GastosPorCategoria,
    ReceitasPorCategoria,
    PorPessoa,
    Projecao,
    OrcadoRealizado
}

/// <summary>Relatórios do financeiro: fluxo de caixa, categorias, pessoas, projeção e orçado × realizado, com período e pessoa.</summary>
internal sealed class PaginaRelatoriosFinanceiros : IPagina
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<RelatorioLinha> _filtro;
    private readonly ComboBox _relatorio;
    private readonly ComboBox _periodo;
    private readonly ComboBox _pessoa;
    private readonly DataGridColumn[] _colunas;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();

    public string Titulo => "Relatórios";
    public UIElement Conteudo { get; }

    internal PaginaRelatoriosFinanceiros(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        _relatorio = ApoioFichas.ComboItens(new List<ItemValor<TipoRelatorio>>
        {
            new(TipoRelatorio.Fluxo, "Fluxo de caixa (12 meses)"),
            new(TipoRelatorio.GastosPorCategoria, "Gastos por categoria"),
            new(TipoRelatorio.ReceitasPorCategoria, "Receitas por categoria"),
            new(TipoRelatorio.PorPessoa, "Por pessoa"),
            new(TipoRelatorio.Projecao, "Projeção (6 meses)"),
            new(TipoRelatorio.OrcadoRealizado, "Orçado × realizado (ano)")
        });
        _relatorio.Width = 200;
        System.Windows.Automation.AutomationProperties.SetName(_relatorio, "Relatório");
        _periodo = ApoioFichas.ComboItens(new List<ItemValor<int>> { new(0, "Este mês"), new(1, "Mês passado"), new(2, "Este ano"), new(3, "Ano passado"), new(4, "Últimos 12 meses") });
        System.Windows.Automation.AutomationProperties.SetName(_periodo, "Período");
        _periodo.Width = 140;
        var pessoas = contexto.RepositorioBem.Listar().Where(b => b.Tipo == TipoBem.Pessoa).OrderBy(b => b.Nome.Valor, StringComparer.CurrentCulture)
            .Select(b => new ItemValor<BemId?>(b.Id, b.Nome.Valor)).Prepend(new ItemValor<BemId?>(null, "(todas as pessoas)")).ToList();
        _pessoa = ApoioFichas.ComboItens(pessoas);
        System.Windows.Automation.AutomationProperties.SetName(_pessoa, "Pessoa");
        _pessoa.Width = 140;
        foreach (var combo in new[] { _relatorio, _periodo, _pessoa })
        {
            combo.SelectionChanged += (_, _) => AcoesApoio.ExecutarComTratamento(Atualizar);
        }

        TabelaApoio.AplicarEstiloBase(_tabela);
        _colunas =
        [
            TabelaApoio.ColunaTexto("Item", nameof(RelatorioLinha.Rotulo), Estrela(1.4), 140, estiloBase: "CelulaDestaqueStyle"),
            TabelaApoio.ColunaTextoMono("A", nameof(RelatorioLinha.A), new DataGridLength(130), nameof(RelatorioLinha.Ordenacao)),
            TabelaApoio.ColunaTextoMono("B", nameof(RelatorioLinha.B), new DataGridLength(130)),
            TabelaApoio.ColunaTextoMono("C", nameof(RelatorioLinha.C), new DataGridLength(130)),
            TabelaApoio.ColunaTexto("", nameof(RelatorioLinha.Barra), Estrela(1), 80, estiloBase: "CelulaSecundariaStyle")
        ];
        foreach (var coluna in _colunas)
        {
            _tabela.Columns.Add(coluna);
        }

        TabelaApoio.ColunasOpcionais(_tabela, _colunas[4]);
        TabelaApoio.ConfigurarLinhas<RelatorioLinha>(_tabela, l => l.LinhaClasse);
        _filtro = new FiltroTabela<RelatorioLinha>(_tabela, l => l.Chave, l => l.Rotulo, [new("Tudo", _ => true)])
        { TextoSemRegistros = "Nada no período. Os relatórios usam os lançamentos e os gastos dos outros módulos, em reais." };

        var direita = UiApoio.Linha(8, _relatorio, _periodo, _pessoa);
        Conteudo = TelaComTabela(Titulo, "Para onde vai o dinheiro.", direita,
            _filtro.Barra, _tabela, new System.Windows.Controls.Border(), BarraResumoTabela(_resumoEsquerda, _resumoDireita));
    }

    public void Atualizar()
    {
        var tipo = _relatorio.SelectedItem is ItemValor<TipoRelatorio> r ? r.Valor : TipoRelatorio.Fluxo;
        var pessoa = TitularEscolhido(_pessoa);
        var hoje = Hoje();
        var (inicio, fim) = (_periodo.SelectedItem as ItemValor<int>)?.Valor switch
        {
            1 => (InicioMes(hoje).AddMonths(-1), InicioMes(hoje).AddDays(-1)),
            2 => (new DateOnly(hoje.Year, 1, 1), new DateOnly(hoje.Year, 12, 31)),
            3 => (new DateOnly(hoje.Year - 1, 1, 1), new DateOnly(hoje.Year - 1, 12, 31)),
            4 => (InicioMes(hoje).AddMonths(-11), FimMes(hoje)),
            _ => (InicioMes(hoje), FimMes(hoje))
        };
        _periodo.IsEnabled = tipo is TipoRelatorio.GastosPorCategoria or TipoRelatorio.ReceitasPorCategoria or TipoRelatorio.PorPessoa;
        _pessoa.IsEnabled = tipo != TipoRelatorio.PorPessoa && tipo != TipoRelatorio.OrcadoRealizado;
        var relatorios = new RelatoriosFinanceiros(_contexto.FonteFinanceira(), _contexto.PlanejamentoFinanceiro());
        var categoria = NomesCategorias(_contexto.RepositorioCategoria.Listar());
        var nomeBem = NomesBens(_contexto);
        string R(decimal valor) => Formatador.Valor(valor, ApoioFichas.MoedaPadrao);
        string Mes(DateOnly mes) => mes.ToString("MMM/yyyy", Cultura);

        IReadOnlyList<RelatorioLinha> linhas;
        switch (tipo)
        {
            case TipoRelatorio.Fluxo:
                Cabecalhos("Mês", "Receitas", "Despesas", "Resultado");
                var fluxo = relatorios.Fluxo(hoje, 12, pessoa);
                var maior = Math.Max(1, fluxo.Max(f => Math.Max(f.Receitas, f.Despesas)));
                linhas = fluxo.Select(f => new RelatorioLinha(Mes(f.Mes), Mes(f.Mes), R(f.Receitas), R(f.Despesas), R(f.Resultado), Barra(f.Despesas, maior),
                    f.Resultado < 0 ? "linha-aviso" : "linha-ok", f.Receitas)).ToList();
                _resumoEsquerda.Text = $"12 meses: receitas {R(fluxo.Sum(f => f.Receitas))} · despesas {R(fluxo.Sum(f => f.Despesas))}";
                _resumoDireita.Text = $"resultado {R(fluxo.Sum(f => f.Resultado))} · média de gastos {R(fluxo.Average(f => f.Despesas))}/mês";
                break;
            case TipoRelatorio.GastosPorCategoria:
            case TipoRelatorio.ReceitasPorCategoria:
                Cabecalhos("Categoria", "Total", "%", "Maior subcategoria");
                var porCategoria = relatorios.PorCategoria(inicio, fim, tipo == TipoRelatorio.GastosPorCategoria ? TipoLancamento.Despesa : TipoLancamento.Receita, pessoa);
                var topo = Math.Max(1, porCategoria.FirstOrDefault()?.Total ?? 1);
                linhas = porCategoria.Select(c => new RelatorioLinha(c.Categoria?.Valor.ToString() ?? "-", c.Categoria is null ? "(sem categoria)" : categoria(c.Categoria),
                    R(c.Total), c.Percentual.ToString("P1", Cultura),
                    c.Subcategorias.FirstOrDefault() is { Subcategoria: { } sub } s ? $"{categoria(sub).Split(" › ").Last()} {R(s.Total)}" : "—",
                    Barra(c.Total, topo), "linha-informativa", c.Total)).ToList();
                _resumoEsquerda.Text = $"Total: {R(porCategoria.Sum(c => c.Total))} de {Formatador.Data(inicio)} a {Formatador.Data(fim)}";
                _resumoDireita.Text = $"{porCategoria.Count} categoria(s)";
                break;
            case TipoRelatorio.PorPessoa:
                Cabecalhos("Pessoa", "Receitas", "Despesas", "Resultado");
                var porPessoa = relatorios.PorPessoa(inicio, fim);
                var maiorPessoa = Math.Max(1, porPessoa.Max(p => p.Despesas as decimal?) ?? 1);
                linhas = porPessoa.Select(p => new RelatorioLinha(p.Pessoa?.Valor.ToString() ?? "-", p.Pessoa is { } id ? nomeBem(id) : "(sem pessoa)",
                    R(p.Receitas), R(p.Despesas), R(p.Receitas - p.Despesas), Barra(p.Despesas, maiorPessoa), "linha-informativa", p.Despesas)).ToList();
                _resumoEsquerda.Text = $"De {Formatador.Data(inicio)} a {Formatador.Data(fim)}";
                _resumoDireita.Text = $"{porPessoa.Count} pessoa(s)";
                break;
            case TipoRelatorio.Projecao:
                Cabecalhos("Mês", "Entradas", "Saídas", "Saldo no fim");
                var projecao = relatorios.Projecao(hoje, 6, pessoa);
                linhas = projecao.Select(p => new RelatorioLinha(Mes(p.Mes), Mes(p.Mes), R(p.Entradas), R(p.Saidas), R(p.Saldo), string.Empty,
                    p.Saldo < 0 ? "linha-perigo" : "linha-ok", p.Saldo)).ToList();
                _resumoEsquerda.Text = "Previstos, parcelas, faturas e recorrentes a partir do saldo de hoje das contas.";
                _resumoDireita.Text = projecao.FirstOrDefault(p => p.Saldo < 0) is { } negativo ? $"Fica negativo em {Mes(negativo.Mes)}" : "Saldo positivo no período";
                break;
            default:
                Cabecalhos("Orçamento", "Orçado", "Gasto", "Média por mês");
                var orcado = relatorios.OrcadoVersusRealizado(hoje.Year, hoje);
                linhas = orcado.Select(o => new RelatorioLinha(o.Orcamento.Id.Valor.ToString(),
                    $"{categoria(o.Orcamento.CategoriaId)}{(o.Orcamento.TitularId is { } t ? $" ({nomeBem(t)})" : string.Empty)}",
                    R(o.OrcadoNoPeriodo), R(o.Realizado), R(o.MediaMensal), Barra(o.Realizado, Math.Max(1, o.OrcadoNoPeriodo)),
                    o.Diferenca < 0 ? "linha-perigo" : "linha-ok", o.Realizado)).ToList();
                _resumoEsquerda.Text = $"{hoje.Year} até {Mes(hoje)}: orçado {R(orcado.Sum(o => o.OrcadoNoPeriodo))} · gasto {R(orcado.Sum(o => o.Realizado))}";
                _resumoDireita.Text = $"{orcado.Count(o => o.Diferenca < 0)} acima do orçado";
                break;
        }

        _filtro.AtualizarDados(linhas);
    }

    private void Cabecalhos(string item, string a, string b, string c)
    {
        _colunas[0].Header = item;
        _colunas[1].Header = a;
        _colunas[2].Header = b;
        _colunas[3].Header = c;
    }

    /// <summary>Barra proporcional em texto (até 20 blocos) — dá a escala sem um gráfico.</summary>
    private static string Barra(decimal valor, decimal maximo) => new('█', (int)Math.Round(Math.Clamp(valor / maximo, 0, 1.5m) * 20));
}
