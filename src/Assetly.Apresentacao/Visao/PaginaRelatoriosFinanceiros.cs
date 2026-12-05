using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.CartaoApoio;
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

/// <summary>Relatórios do financeiro: fluxo de caixa (totais e gráfico de entradas e saídas por mês), categorias, pessoas, projeção e
/// orçado × realizado (em tabela), com período e pessoa.</summary>
internal sealed class PaginaRelatoriosFinanceiros : IPagina
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<RelatorioLinha> _filtro;
    private readonly List<(RadioButton Botao, TipoRelatorio Tipo)> _segmentos = [];
    private readonly ComboBox _sentido;
    private readonly ComboBox _periodo;
    private readonly FrameworkElement _molduraTabela;
    private readonly StackPanel _fluxo = new();
    private readonly ComboBox _pessoa;
    private readonly DataGridColumn[] _colunas;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();

    public string Titulo => "Relatórios";
    public UIElement Conteudo { get; }

    internal PaginaRelatoriosFinanceiros(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        // Seletor segmentado: um relatório por vez.
        var opcoes = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (texto, tipo) in new[] { ("Fluxo de caixa", TipoRelatorio.Fluxo), ("Categorias", TipoRelatorio.GastosPorCategoria), ("Pessoas", TipoRelatorio.PorPessoa),
                     ("Projeção", TipoRelatorio.Projecao), ("Orçado x realizado", TipoRelatorio.OrcadoRealizado) })
        {
            var botao = new RadioButton { Content = texto, GroupName = "relatorio", Style = (Style)Recursos["SegmentoStyle"], IsChecked = tipo == TipoRelatorio.Fluxo,
                Margin = new Thickness(opcoes.Children.Count == 0 ? 0 : 2, 0, 0, 0) };
            botao.Checked += (_, _) => AcoesApoio.ExecutarComTratamento(Atualizar);
            _segmentos.Add((botao, tipo));
            opcoes.Children.Add(botao);
        }

        var segmentado = new Border { HorizontalAlignment = HorizontalAlignment.Left, Background = Pincel("Ink2"), BorderBrush = Pincel("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(3), Child = opcoes };
        _sentido = ApoioFichas.ComboItens(new List<ItemValor<TipoRelatorio>> { new(TipoRelatorio.GastosPorCategoria, "Despesas"), new(TipoRelatorio.ReceitasPorCategoria, "Receitas") });
        System.Windows.Automation.AutomationProperties.SetName(_sentido, "Despesas ou receitas");
        _sentido.Width = 120;
        _periodo = ApoioFichas.ComboItens(new List<ItemValor<int>> { new(0, "Este mês"), new(1, "Mês passado"), new(2, "Este ano"), new(3, "Ano passado"), new(4, "Últimos 12 meses") });
        _periodo.SelectedIndex = 4;
        System.Windows.Automation.AutomationProperties.SetName(_periodo, "Período");
        _periodo.Width = 160;
        var pessoas = contexto.RepositorioBem.Listar().Where(b => b.Tipo == TipoBem.Pessoa).OrderBy(b => b.Nome.Valor, StringComparer.CurrentCulture)
            .Select(b => new ItemValor<BemId?>(b.Id, b.Nome.Valor)).Prepend(new ItemValor<BemId?>(null, "Todas as pessoas")).ToList();
        _pessoa = ApoioFichas.ComboItens(pessoas);
        System.Windows.Automation.AutomationProperties.SetName(_pessoa, "Pessoa");
        _pessoa.Width = 160;
        foreach (var combo in new[] { _sentido, _periodo, _pessoa })
        {
            combo.Height = 32;
            combo.SelectionChanged += (_, _) => AcoesApoio.ExecutarComTratamento(Atualizar);
        }

        TabelaApoio.AplicarEstiloBase(_tabela);
        _colunas =
        [
            TabelaApoio.ColunaTexto("Item", nameof(RelatorioLinha.Rotulo), Estrela(1.4), 140, estiloBase: "CelulaDestaqueStyle"),
            TabelaApoio.ColunaNumero("A", nameof(RelatorioLinha.A), new DataGridLength(130), nameof(RelatorioLinha.Ordenacao)),
            TabelaApoio.ColunaNumero("B", nameof(RelatorioLinha.B), new DataGridLength(130)),
            TabelaApoio.ColunaNumero("C", nameof(RelatorioLinha.C), new DataGridLength(130)),
            TabelaApoio.ColunaTexto("", nameof(RelatorioLinha.Barra), Estrela(1), 80, estiloBase: "CelulaBarraStyle")
        ];
        foreach (var coluna in _colunas)
        {
            _tabela.Columns.Add(coluna);
        }

        TabelaApoio.ColunasOpcionais(_tabela, _colunas[4]);
        TabelaApoio.ConfigurarLinhas<RelatorioLinha>(_tabela, l => l.LinhaClasse);
        _filtro = new FiltroTabela<RelatorioLinha>(_tabela, l => l.Chave, l => l.Rotulo, [new("Tudo", _ => true)])
        { TextoSemRegistros = "Nada no período. Os relatórios usam os lançamentos e os gastos dos outros módulos, em reais." };

        var filtros = UiApoio.Linha(8, _sentido, _periodo, _pessoa);
        filtros.HorizontalAlignment = HorizontalAlignment.Right;
        filtros.VerticalAlignment = VerticalAlignment.Center;
        var barra = new DockPanel { Children = { segmentado, filtros } };
        DockPanel.SetDock(segmentado, Dock.Left);
        barra.SizeChanged += (_, _) =>
        {
            // Na janela mínima os filtros não cabem ao lado do seletor: descem para a linha de baixo.
            var infinito = new Size(double.PositiveInfinity, double.PositiveInfinity);
            segmentado.Measure(infinito);
            filtros.Measure(infinito);
            var cabe = barra.ActualWidth >= segmentado.DesiredSize.Width + filtros.DesiredSize.Width + 16;
            DockPanel.SetDock(segmentado, cabe ? Dock.Left : Dock.Top);
            segmentado.Margin = cabe ? new Thickness(0) : new Thickness(0, 0, 0, 8);
            filtros.HorizontalAlignment = cabe ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        };
        var raiz = (Grid)TelaComTabela(Titulo, "Para onde vai o dinheiro, mês a mês.", new StackPanel(),
            barra, _tabela, null, BarraResumoTabela(_resumoEsquerda, _resumoDireita));
        // O fluxo de caixa ocupa o lugar da tabela (mesma linha da grade); a tabela continua por trás para o Exportar CSV.
        _molduraTabela = raiz.Children.OfType<Border>().Single(b => Grid.GetRow(b) == 4);
        var rolagem = new ScrollViewer { Content = _fluxo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Grid.SetRow(rolagem, 4);
        raiz.Children.Add(rolagem);
        _fluxo.Tag = rolagem;
        Conteudo = raiz;
    }

    public void Atualizar()
    {
        var tipo = _segmentos.FirstOrDefault(s => s.Botao.IsChecked == true).Tipo;
        if (tipo == TipoRelatorio.GastosPorCategoria && _sentido.SelectedItem is ItemValor<TipoRelatorio> sentido)
        {
            tipo = sentido.Valor;
        }

        _sentido.Visibility = tipo is TipoRelatorio.GastosPorCategoria or TipoRelatorio.ReceitasPorCategoria ? Visibility.Visible : Visibility.Collapsed;
        var ehFluxo = tipo == TipoRelatorio.Fluxo;
        _molduraTabela.Visibility = ehFluxo ? Visibility.Collapsed : Visibility.Visible;
        ((UIElement)_fluxo.Tag).Visibility = ehFluxo ? Visibility.Visible : Visibility.Collapsed;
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
                MostrarFluxo(fluxo);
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

    // ------------------------------------------------------------------ fluxo de caixa

    private void MostrarFluxo(IReadOnlyList<FluxoMes> fluxo)
    {
        var receitas = fluxo.Sum(f => f.Receitas);
        var despesas = fluxo.Sum(f => f.Despesas);
        var resultado = receitas - despesas;
        var totais = new Grid { Margin = new Thickness(0, 0, 0, 20) };
        var cartoes = new (string Rotulo, string? Cor, TextBlock Valor)[]
        {
            ("Receitas", "Teal", Texto(Centavos(receitas), 22, "Text1", FontWeights.SemiBold)),
            ("Despesas", "SerieDespesa", Texto(Centavos(despesas), 22, "Text1", FontWeights.SemiBold)),
            ($"Resultado em {fluxo.Count} meses", null, Texto((resultado > 0 ? "+ " : string.Empty) + Centavos(resultado), 22,
                resultado < 0 ? "StatusVencido" : resultado > 0 ? "StatusEmDia" : "Text1", FontWeights.SemiBold)),
            ("Média de gastos", null, Texto(Centavos(fluxo.Count == 0 ? 0 : despesas / fluxo.Count), 22, "Text1", FontWeights.SemiBold))
        };
        cartoes[3].Valor.Inlines.Add(new System.Windows.Documents.Run(" /mês") { FontSize = 13, FontWeight = FontWeights.Normal, Foreground = Pincel("Text2") });
        foreach (var (rotulo, cor, valor) in cartoes)
        {
            var linha = new StackPanel { Orientation = Orientation.Horizontal };
            if (cor is not null)
            {
                linha.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = Pincel(cor), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            }

            linha.Children.Add(Texto(rotulo, 12, "Text2"));
            var card = Card(new Thickness(20, 16, 20, 16));
            card.Child = new StackPanel { Children = { linha, Margem(Encolher(valor), new Thickness(0, 4, 0, 0)) } };
            card.Margin = new Thickness(0, 0, totais.Children.Count < 3 ? 20 : 0, 0);
            totais.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(card, totais.Children.Count);
            totais.Children.Add(card);
        }

        var titulo = Texto("Entradas e saídas por mês", 17, "Text1", FontWeights.SemiBold);
        var legenda = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (texto, cor, bolinha) in new[] { ("Receitas", "Teal", false), ("Despesas", "SerieDespesa", false), ("Resultado positivo", "StatusEmDia", true), ("Resultado negativo", "StatusVencido", true) })
        {
            legenda.Children.Add(new Border
            {
                Width = bolinha ? 8 : 10,
                Height = bolinha ? 8 : 10,
                CornerRadius = new CornerRadius(bolinha ? 4 : 2),
                Background = Pincel(cor),
                Margin = new Thickness(legenda.Children.Count == 0 ? 0 : 16, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            legenda.Children.Add(Texto(texto, 12, "Text2"));
        }

        DockPanel.SetDock(legenda, Dock.Right);
        var grafico = Card(new Thickness(24, 20, 24, 20));
        grafico.Child = new StackPanel
        {
            Children =
            {
                new DockPanel { Children = { legenda, titulo } },
                Margem(GraficoFluxo(fluxo), new Thickness(0, 10, 0, 0)),
                new Border
                {
                    BorderBrush = Pincel("Line"),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(0, 12, 0, 0),
                    Margin = new Thickness(0, 10, 0, 0),
                    Child = new TextBlock { Text = LeituraFluxo(fluxo), FontSize = 13, Foreground = Pincel("Text2"), TextWrapping = TextWrapping.Wrap }
                }
            }
        };
        _fluxo.Children.Clear();
        _fluxo.Children.Add(totais);
        _fluxo.Children.Add(grafico);
    }

    /// <summary>Barras agrupadas (receita teal, despesa cinza) e o resultado como ponto ligado ao zero por linha tracejada, com o
    /// rótulo em "mil". Desenhado em 1120×310, como no protótipo, e escalado para a largura do card.</summary>
    private static FrameworkElement GraficoFluxo(IReadOnlyList<FluxoMes> fluxo)
    {
        const double zero = 200, topo = 20, fundo = 290;
        var maior = Math.Max(1000m, fluxo.Max(f => Math.Max(f.Receitas, f.Despesas)));
        var passo = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)maior)));
        var teto = Math.Ceiling(maior / passo * 2) / 2 * passo; // 6.656 → 7 mil
        var menor = Math.Min(0, fluxo.Min(f => f.Resultado));
        var k = Math.Min((zero - topo) / (double)teto, menor < 0 ? (fundo - zero) / (double)-menor : double.MaxValue);
        double Y(decimal valor) => zero - (double)valor * k;

        var tela = new Canvas { Width = 1120, Height = 310 };
        foreach (var valor in new[] { teto, teto / 2 })
        {
            tela.Children.Add(new Line { X1 = 40, X2 = 1110, Y1 = Y(valor), Y2 = Y(valor), Stroke = Pincel("Line") });
            Colocar(tela, Texto(EmMil(valor), 11, "Text3"), 34, Y(valor) + 4, 1);
        }

        tela.Children.Add(new Line { X1 = 40, X2 = 1110, Y1 = zero, Y2 = zero, Stroke = new SolidColorBrush((Color)Recursos["HachuraColor"]) });
        Colocar(tela, Texto("0", 11, "Text3"), 34, zero + 4, 1);
        if (menor < 0)
        {
            var negativo = -Math.Ceiling(-menor / 1000) * 1000;
            if (Y(negativo) <= fundo + 2)
            {
                Colocar(tela, Texto(EmMil(negativo), 11, "Text3"), 34, Y(negativo) + 4, 1);
            }
        }

        var largura = 1050.0 / Math.Max(1, fluxo.Count);
        for (var i = 0; i < fluxo.Count; i++)
        {
            var mes = fluxo[i];
            var x = 110 + i * largura;
            tela.Children.Add(Retangulo(x - 24, Y(mes.Receitas), (double)mes.Receitas * k, "Teal"));
            tela.Children.Add(Retangulo(x + 2, Y(mes.Despesas), (double)mes.Despesas * k, "SerieDespesa"));
            var cor = mes.Resultado == 0 ? new SolidColorBrush((Color)Recursos["HachuraColor"]) : Pincel(mes.Resultado < 0 ? "StatusVencido" : "StatusEmDia");
            var y = Y(mes.Resultado);
            tela.Children.Add(new Line { X1 = x, X2 = x, Y1 = zero, Y2 = y, Stroke = cor, StrokeThickness = 2, StrokeDashArray = [1, 1.5] });
            var ponto = new Ellipse { Width = 10, Height = 10, Fill = cor, Stroke = Pincel("Ink2"), StrokeThickness = 2 };
            Canvas.SetLeft(ponto, x - 5);
            Canvas.SetTop(ponto, y - 5);
            tela.Children.Add(ponto);
            if (mes.Resultado != 0)
            {
                var negativo = mes.Resultado < 0;
                var rotulo = (negativo ? "−" : "+") + EmMil(Math.Abs(mes.Resultado), decimais: true);
                var rotuloY = negativo ? y + 18 : Math.Min(y, Y(Math.Max(mes.Receitas, mes.Despesas))) - 10;
                var aoLado = rotuloY > 288; // perto do fundo o rótulo encostaria no mês: vai para o lado do ponto
                Colocar(tela, Texto(rotulo, 11, negativo ? "StatusVencidoText" : "StatusEmDia", FontWeights.SemiBold),
                    aoLado ? x + 9 : x, aoLado ? y + 4 : rotuloY, aoLado ? 0 : 0.5);
            }

            Colocar(tela, Texto(mes.Mes.ToString("MMM", Cultura).TrimEnd('.'), 12, "Text2"), x, 302, 0.5);
        }

        System.Windows.Automation.AutomationProperties.SetName(tela, "Entradas e saídas por mês");
        return new Viewbox { Child = tela, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    }

    private static Rectangle Retangulo(double x, double y, double altura, string cor)
    {
        var retangulo = new Rectangle { Width = 22, Height = Math.Max(0, altura), RadiusX = 3, RadiusY = 3, Fill = Pincel(cor) };
        Canvas.SetLeft(retangulo, x);
        Canvas.SetTop(retangulo, y);
        return retangulo;
    }

    private static string EmMil(decimal valor, bool decimais = false) =>
        valor == 0 ? "0" : $"{(valor / 1000).ToString(decimais || valor % 1000 != 0 ? "#,##0.#" : "#,##0", Cultura)} mil".Replace("-", "−", StringComparison.Ordinal);

    private static void Colocar(Canvas tela, TextBlock texto, double x, double y, double ancora)
    {
        texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(texto, x - texto.DesiredSize.Width * ancora);
        Canvas.SetTop(texto, y - texto.DesiredSize.Height * 0.8);
        tela.Children.Add(texto);
    }

    /// <summary>A frase embaixo do gráfico: os meses que fecharam negativos (e se foi por falta de receita) e o trecho inicial sem
    /// receita lançada.</summary>
    internal static string LeituraFluxo(IReadOnlyList<FluxoMes> fluxo)
    {
        string Nome(FluxoMes mes) => mes.Mes.ToString("MMMM", Cultura);
        static string Lista(IReadOnlyList<string> nomes) => nomes.Count == 1 ? nomes[0] : $"{string.Join(", ", nomes.Take(nomes.Count - 1))} e {nomes[^1]}";
        static string Maiuscula(string texto) => char.ToUpper(texto[0], Cultura) + texto[1..];
        if (fluxo.All(f => f.Receitas == 0 && f.Despesas == 0))
        {
            return "Nada lançado no período.";
        }

        var frases = new List<string>();
        var negativos = fluxo.Where(f => f.Resultado < 0).ToList();
        if (negativos.Count > 0)
        {
            var semReceita = negativos.All(f => f.Receitas == 0);
            frases.Add(Maiuscula($"{Lista(negativos.Select(Nome).ToList())} {(negativos.Count == 1 ? "fechou negativo" : "fecharam negativos")}"
                + (semReceita ? ": houve despesas sem receita registrada." : ".")));
        }
        else
        {
            frases.Add("Todos os meses fecharam no positivo ou no zero.");
        }

        var inicioSemReceita = fluxo.TakeWhile(f => f.Receitas == 0).ToList();
        if (inicioSemReceita.Count == fluxo.Count)
        {
            frases.Add("Nenhuma receita lançada no período.");
        }
        else if (inicioSemReceita.Count >= 2)
        {
            frases.Add($"De {Nome(inicioSemReceita[0])} a {Nome(inicioSemReceita[^1])} não há receita lançada.");
        }

        return string.Join(" ", frases);
    }

    /// <summary>Barra proporcional em texto (até 20 blocos) — dá a escala sem um gráfico.</summary>
    private static string Barra(decimal valor, decimal maximo) => new('█', (int)Math.Round(Math.Clamp(valor / maximo, 0, 1.5m) * 20));
}
