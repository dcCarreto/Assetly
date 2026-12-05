using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Montagem do módulo "Finanças" a partir das suas páginas.</summary>
internal static class ModuloFinancas
{
    internal static ModuloComAbas Criar(ContextoAplicacao contexto, Action<string> irPara)
    {
        var lancamentos = new PaginaLancamentos(contexto);
        var contas = new PaginaContas(contexto);
        return new ModuloComAbas(TituloModulo, "Contas e lançamentos", () => contas.Quantidade,
            new PaginaVisaoFinanceira(contexto, lancamentos, irPara), lancamentos, contas, new PaginaOrcamento(contexto), new PaginaMetas(contexto), new PaginaEmprestimos(contexto), new PaginaRelatoriosFinanceiros(contexto));
    }
}

/// <summary>Visão geral do mês: o saldo das contas de hoje ao fim do mês em degraus, o resultado do mês, o que vence em 15
/// dias, para onde foi o dinheiro e três atalhos (orçamento, fatura do cartão, metas). O patrimônio líquido mora no Patrimônio.</summary>
internal sealed class PaginaVisaoFinanceira : IPagina
{
    private const int DiasProximos = 15;
    private const int MaximoLinhas = 7;
    private const double LarguraDuasColunas = 932;

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irPara;
    private readonly TextBlock _nomeMes = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
    private readonly StackPanel _pagina = new();
    private readonly Border _saldo = Card(new Thickness(24, 20, 24, 20));
    private readonly Border _resultado = Card(new Thickness(24, 20, 24, 20));
    private readonly Border _aPagar = Card(new Thickness(0, 0, 0, 8));
    private readonly Border _categorias = Card(new Thickness(24, 18, 24, 20));
    private readonly Grid _linha1;
    private readonly Grid _linha2;
    private readonly Grid _atalhos = new();
    private DateOnly _mes = InicioMes(Hoje());
    private bool? _umaColuna;

    public string Titulo => "Visão geral";
    public UIElement Conteudo { get; }

    internal PaginaVisaoFinanceira(ContextoAplicacao contexto, PaginaLancamentos lancamentos, Action<string> irPara)
    {
        _contexto = contexto;
        _irPara = irPara;
        var mais = AcoesApoio.BotaoMais(
            ("Importar extrato do banco ou cartão (OFX, CSV)…", () => ImportacaoExtratoDialogo.Mostrar(_contexto), true),
            ("Categorias…", () => AbrirPaginaEmJanela(new PaginaCategorias(_contexto), _contexto), true));
        var novo = AcoesApoio.BotaoPrimarioCriacao("Novo lançamento", () => lancamentos.AbrirFormulario(null));
        var cabecalho = CabecalhoTela(Titulo, "Como está o dinheiro neste mês, somando contas, cartões e os gastos dos outros módulos.",
            UiApoio.Linha(8, SeletorMes(), mais, novo));
        cabecalho.Margin = new Thickness(0, 0, 0, 20);

        _linha1 = DuasColunas(_saldo, _resultado, 1.6);
        _linha2 = DuasColunas(_aPagar, _categorias, 1);
        for (var i = 0; i < 3; i++)
        {
            _atalhos.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        _pagina.Children.Add(_linha1);
        _pagina.Children.Add(_linha2);
        _pagina.Children.Add(_atalhos);
        var rolagem = new ScrollViewer { Content = _pagina, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        rolagem.SizeChanged += (_, e) => Distribuir(e.NewSize.Width < LarguraDuasColunas);

        // Lugar das abas logo abaixo do cabeçalho, como nas telas de tabela (ver ModuloComAbas).
        var abas = new ContentControl { Focusable = false };
        var raiz = new Grid { Margin = UiApoio.MargemPagina, Tag = abas };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(abas, 1);
        Grid.SetRow(rolagem, 2);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(abas);
        raiz.Children.Add(rolagem);
        Distribuir(false);
        Conteudo = raiz;
    }

    /// <summary>"‹ Dezembro de 2026 ›": o mês do resultado, das categorias e do orçamento (o saldo e o que vence partem de hoje).</summary>
    private Border SeletorMes()
    {
        Button Seta(string icone, int meses, string nome)
        {
            var botao = new Button { Style = (Style)Recursos["BotaoTextoStyle"], Padding = new Thickness(0), Height = 24, Content = Icone.Criar(icone, 15, Pincel("Text2")) };
            System.Windows.Automation.AutomationProperties.SetName(botao, nome);
            botao.Click += (_, _) =>
            {
                _mes = _mes.AddMonths(meses);
                Atualizar();
            };
            return botao;
        }

        return new Border
        {
            Height = 36,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = (CornerRadius)Recursos["RadiusControl"],
            BorderBrush = Pincel("LineStrong"),
            BorderThickness = new Thickness(1),
            Background = Pincel("Ink2"),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Seta("chevron-left", -1, "Mês anterior"), _nomeMes, Seta("chevron-right", 1, "Próximo mês") } }
        };
    }

    private static Grid DuasColunas(UIElement esquerda, UIElement direita, double proporcao)
    {
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(proporcao, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.Children.Add(esquerda);
        grade.Children.Add(direita);
        return grade;
    }

    /// <summary>Duas colunas com 20 px entre os blocos; na janela mínima, uma coluna (os atalhos também empilham).</summary>
    private void Distribuir(bool umaColuna)
    {
        if (_umaColuna == umaColuna)
        {
            return;
        }

        _umaColuna = umaColuna;
        foreach (var grade in new[] { _linha1, _linha2 })
        {
            grade.ColumnDefinitions[1].Width = umaColuna ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            var (esquerda, direita) = ((FrameworkElement)grade.Children[0], (FrameworkElement)grade.Children[1]);
            Grid.SetColumn(direita, umaColuna ? 0 : 1);
            Grid.SetRow(direita, umaColuna ? 1 : 0);
            esquerda.Margin = new Thickness(0, 0, umaColuna ? 0 : 20, 0);
            direita.Margin = new Thickness(0, umaColuna ? 20 : 0, 0, 0);
            grade.Margin = new Thickness(0, 0, 0, 20);
        }

        PosicionarAtalhos();
    }

    private void PosicionarAtalhos()
    {
        var umaColuna = _umaColuna == true;
        _atalhos.RowDefinitions.Clear();
        for (var i = 0; i < (umaColuna ? 3 : 1); i++)
        {
            _atalhos.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < _atalhos.ColumnDefinitions.Count; i++)
        {
            _atalhos.ColumnDefinitions[i].Width = umaColuna && i > 0 ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        }

        for (var i = 0; i < _atalhos.Children.Count; i++)
        {
            var atalho = (FrameworkElement)_atalhos.Children[i];
            Grid.SetColumn(atalho, umaColuna ? 0 : i);
            Grid.SetRow(atalho, umaColuna ? i : 0);
            atalho.Margin = new Thickness(0, umaColuna && i > 0 ? 12 : 0, !umaColuna && i < 2 ? 20 : 0, 0);
        }
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var moeda = ApoioFichas.MoedaPadrao;
        var nome = _mes.ToDateTime(TimeOnly.MinValue).ToString("MMMM 'de' yyyy", PtBr);
        _nomeMes.Text = char.ToUpper(nome[0], PtBr) + nome[1..];
        var livro = _contexto.LivroCaixa();
        var movimentos = livro.Movimentos();
        var saldos = livro.Saldos(hoje).Where(s => !s.Conta.Arquivada).ToList();

        _saldo.Child = BlocoSaldo(ProjecaoSaldo.Calcular(saldos, movimentos, hoje, moeda), saldos.Any(s => !s.Conta.EhCartao), hoje);
        _resultado.Child = BlocoResultado(ResultadoDoMes.Calcular(movimentos, _mes, moeda));
        _aPagar.Child = BlocoAPagar(movimentos.Where(m => m.PagoEm is null && m.Tipo != TipoLancamento.Receita && m.Moeda == moeda && m.Data <= hoje.AddDays(DiasProximos))
            .OrderBy(m => m.Data).ToList(), hoje);
        _categorias.Child = BlocoCategorias(MovimentosDoMes(movimentos, _mes).Where(m => m.Tipo == TipoLancamento.Despesa).ToList());

        _atalhos.Children.Clear();
        _atalhos.Children.Add(AtalhoOrcamento());
        _atalhos.Children.Add(AtalhoFatura(saldos, movimentos, hoje));
        _atalhos.Children.Add(AtalhoMetas(hoje));
        PosicionarAtalhos();
    }

    // ------------------------------------------------------------------ saldo

    /// <summary>Saldo de hoje e o previsto no fim do mês, com os degraus em 640×150 (escala para a largura do card).</summary>
    private static UIElement BlocoSaldo(IReadOnlyList<DegrauSaldo> degraus, bool temContas, DateOnly hoje)
    {
        var fimDoMes = FimMes(hoje);
        var topo = new DockPanel();
        var previsto = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { Direita(Texto($"Previsto em {fimDoMes:dd/MM}", 13, "Text2")), Direita(Texto(Inteiro(degraus[^1].Saldo), 22, "TextMid", FontWeights.SemiBold)) }
        };
        DockPanel.SetDock(previsto, Dock.Right);
        topo.Children.Add(previsto);
        topo.Children.Add(new StackPanel { Children = { Texto("Saldo nas contas hoje", 13, "Text2"), Encolher(Texto(Inteiro(degraus[0].Saldo), 32, degraus[0].Saldo < 0 ? "StatusVencido" : "Text1", FontWeights.SemiBold)) } });
        var bloco = new StackPanel { Children = { topo } };
        bloco.Children.Add(Margem(temContas ? Degraus(degraus, hoje, fimDoMes) : (FrameworkElement)Vazio("Cadastre uma conta em Contas e cartões para ver o saldo do mês."), new Thickness(0, 12, 0, 0)));
        return bloco;
    }

    private static FrameworkElement Degraus(IReadOnlyList<DegrauSaldo> degraus, DateOnly hoje, DateOnly fimDoMes)
    {
        // Como no protótipo: o ponto de hoje em 10, o primeiro degrau em 80 e o último em 600; a linha segue até 630.
        const double inicio = 10, primeiro = 80, ultimo = 600, fim = 630, alto = 20, baixo = 113, eixo = 130;
        var dias = Math.Max(1, degraus[^1].Data.DayNumber - hoje.DayNumber);
        double X(DateOnly data) => primeiro + (data.DayNumber - hoje.DayNumber) * (ultimo - primeiro) / dias;
        var maximo = degraus.Max(d => d.Saldo);
        var minimo = degraus.Min(d => d.Saldo);
        double Y(decimal saldo) => maximo == minimo ? (alto + baixo) / 2 : alto + (double)((maximo - saldo) / (maximo - minimo)) * (baixo - alto);

        var tela = new Canvas { Width = 640, Height = 150 };
        tela.Children.Add(new Line { X1 = 0, X2 = 640, Y1 = eixo, Y2 = eixo, Stroke = Pincel("Line"), StrokeThickness = 1 });
        var figura = new PathFigure { StartPoint = new Point(inicio, Y(degraus[0].Saldo)) };
        Colocar(tela, Texto("hoje", 11, "Text3"), 4, 146);
        for (var i = 1; i < degraus.Count; i++)
        {
            var x = X(degraus[i].Data);
            var y = Y(degraus[i].Saldo);
            figura.Segments.Add(new LineSegment(new Point(x, Y(degraus[i - 1].Saldo)), true));
            figura.Segments.Add(new LineSegment(new Point(x, y), true));
            if (degraus[i].Data != hoje)
            {
                Colocar(tela, Texto(degraus[i].Data.ToString("dd/MM", PtBr), 11, "Text3"), x - 14, 146);
            }

            // A nota vai até o próximo degrau; se não couber nem uma palavra, o degrau fica sem texto.
            var espaco = (i + 1 < degraus.Count ? X(degraus[i + 1].Data) : fim + 10) - x - 12;
            if (espaco < 60)
            {
                continue;
            }

            var movimentos = degraus[i].Movimentos;
            var efeito = degraus[i].Saldo - degraus[i - 1].Saldo;
            var nomes = movimentos.Select(m => Palavra(m.Descricao)).Distinct().ToList();
            var abaixo = y + 18 < eixo - 14;
            var notaY = abaixo ? y + 18 : y - (movimentos.Count > 1 ? 22 : 8);
            var valor = Math.Abs(efeito).ToString("N2", PtBr);
            Colocar(tela, Limitar(Texto(movimentos.Count == 1 ? $"{nomes[0]} {valor}" : Juntar(nomes), 11, "Text2"), espaco), x + 6, notaY);
            if (movimentos.Count > 1)
            {
                Colocar(tela, Texto("R$ " + valor, 11, "Text2"), x + 6, notaY + 14);
            }
        }

        figura.Segments.Add(new LineSegment(new Point(fim, Y(degraus[^1].Saldo)), true));
        tela.Children.Add(new Path { Data = new PathGeometry([figura]), Stroke = Pincel("Teal"), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round });
        var ponto = new Ellipse { Width = 9, Height = 9, Fill = Pincel("Teal") };
        Canvas.SetLeft(ponto, inicio - 4.5);
        Canvas.SetTop(ponto, Y(degraus[0].Saldo) - 4.5);
        tela.Children.Add(ponto);
        System.Windows.Automation.AutomationProperties.SetName(tela,
            $"Saldo de hoje até {fimDoMes:dd/MM}: de {Inteiro(degraus[0].Saldo)} para {Inteiro(degraus[^1].Saldo)}");
        return new Viewbox { Child = tela, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// <summary>A palavra que identifica o lançamento na nota do gráfico: "Escola das crianças" → "escola", "IPVA (2/3)" → "IPVA".</summary>
    internal static string Palavra(string descricao)
    {
        var palavra = new string(descricao.TrimStart().TakeWhile(char.IsLetterOrDigit).ToArray());
        return palavra.Length == 0 ? descricao.Trim() : palavra.All(c => !char.IsLetter(c) || char.IsUpper(c)) ? palavra : palavra.ToLower(PtBr);
    }

    /// <summary>"escola, condomínio e fatura" (até três; o resto vira "e mais N").</summary>
    private static string Juntar(IReadOnlyList<string> nomes) => nomes.Count switch
    {
        1 => nomes[0],
        <= 3 => $"{string.Join(", ", nomes.Take(nomes.Count - 1))} e {nomes[^1]}",
        _ => $"{string.Join(", ", nomes.Take(2))} e mais {nomes.Count - 2}"
    };

    private static TextBlock Limitar(TextBlock texto, double largura)
    {
        texto.MaxWidth = Math.Max(40, largura - 6);
        texto.TextTrimming = TextTrimming.CharacterEllipsis;
        return texto;
    }

    /// <summary>Texto no canvas com a linha de base em <paramref name="y"/>, como o &lt;text&gt; do SVG.</summary>
    private static void Colocar(Canvas tela, TextBlock texto, double x, double y)
    {
        texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(texto, x);
        Canvas.SetTop(texto, y - texto.DesiredSize.Height * 0.8);
        tela.Children.Add(texto);
    }

    // ------------------------------------------------------------------ resultado do mês

    private UIElement BlocoResultado(ResultadoDoMes mes)
    {
        var nomeMes = _mes.ToDateTime(TimeOnly.MinValue).ToString("MMMM", PtBr);
        var valor = Texto((mes.Resultado > 0 ? "+ " : string.Empty) + Centavos(mes.Resultado), 32,
            mes.Resultado < 0 ? "StatusVencido" : mes.Resultado > 0 ? "StatusEmDia" : "Text1", FontWeights.SemiBold);
        var maior = Math.Max(1m, Math.Max(mes.Entradas, mes.Saidas));
        var barras = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        barras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        barras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        foreach (var (rotulo, total, cor) in new[] { ("Entradas", mes.Entradas, "Teal"), ("Saídas", mes.Saidas, "SerieDespesa") })
        {
            var linha = barras.RowDefinitions.Count;
            barras.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var nome = Texto(rotulo, 13, "Text2");
            var barra = Barra(8, (double)(total / maior), Pincel(cor));
            barra.Margin = new Thickness(0, 0, 12, 0);
            var numero = Direita(Texto(Centavos(total), 13, "Text1", FontWeights.SemiBold));
            foreach (var (elemento, coluna) in new (FrameworkElement, int)[] { (nome, 0), (barra, 1), (numero, 2) })
            {
                elemento.VerticalAlignment = VerticalAlignment.Center;
                elemento.Margin = new Thickness(elemento.Margin.Left, linha == 0 ? 0 : 8, elemento.Margin.Right, 0);
                Grid.SetRow(elemento, linha);
                Grid.SetColumn(elemento, coluna);
                barras.Children.Add(elemento);
            }
        }

        var aPagar = Direita(Texto(Centavos(mes.SaidasAPagar), 13, "Text1", FontWeights.SemiBold));
        DockPanel.SetDock(aPagar, Dock.Right);
        var rodape = new Border
        {
            BorderBrush = Pincel("Line"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 12, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = new DockPanel { Children = { aPagar, Texto("Ainda a pagar no mês", 13, "Text2") } }
        };
        var grade = new Grid();
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 14 });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cima = new StackPanel { Children = { Texto($"Resultado de {nomeMes}", 13, "Text2"), Margem(Encolher(valor), new Thickness(0, 4, 0, 0)), barras } };
        Grid.SetRow(rodape, 2);
        grade.Children.Add(cima);
        grade.Children.Add(rodape);
        return grade;
    }

    // ------------------------------------------------------------------ a pagar e categorias

    private UIElement BlocoAPagar(IReadOnlyList<MovimentoFinanceiro> aPagar, DateOnly hoje)
    {
        var titulo = Texto("A pagar em 15 dias", 17, "Text1", FontWeights.SemiBold);
        var total = Texto(Centavos(aPagar.Sum(m => m.Valor)), 13, "Text2");
        total.Margin = new Thickness(10, 0, 0, 0);
        total.VerticalAlignment = VerticalAlignment.Bottom;
        total.Padding = new Thickness(0, 0, 0, 2);
        var link = Link("Ver lançamentos", () => _irPara("Lançamentos"));
        DockPanel.SetDock(link, Dock.Right);
        var lista = new StackPanel
        {
            Children = { new DockPanel { Margin = new Thickness(24, 18, 24, 10), Children = { link, new StackPanel { Orientation = Orientation.Horizontal, Children = { titulo, total } } } } }
        };
        if (aPagar.Count == 0)
        {
            lista.Children.Add(Margem(Vazio("Nada a pagar nos próximos 15 dias."), new Thickness(24, 0, 24, 12)));
            return lista;
        }

        foreach (var movimento in aPagar.Take(MaximoLinhas))
        {
            var vencido = movimento.Data < hoje;
            var data = Texto(movimento.Data == hoje ? "hoje" : movimento.Data.ToString("dd/MM", PtBr), 12,
                vencido ? "StatusVencidoText" : movimento.Data == hoje ? "StatusEmBreve" : "Text2");
            var descricao = Texto(movimento.Descricao, 14, "Text1");
            descricao.TextTrimming = TextTrimming.CharacterEllipsis;
            descricao.VerticalAlignment = VerticalAlignment.Center;
            var meio = new DockPanel { LastChildFill = true };
            if (vencido)
            {
                var selo = Selo("Vencido", "StatusVencidoBg", "StatusVencidoText");
                selo.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(selo, Dock.Right);
                meio.Children.Add(selo);
            }

            meio.Children.Add(descricao);
            meio.HorizontalAlignment = HorizontalAlignment.Left;
            var valor = Texto(Centavos(-movimento.Valor), 14, "Text1");
            var grade = new Grid();
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            data.VerticalAlignment = VerticalAlignment.Center;
            valor.VerticalAlignment = VerticalAlignment.Center;
            valor.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(meio, 1);
            Grid.SetColumn(valor, 2);
            grade.Children.Add(data);
            grade.Children.Add(meio);
            grade.Children.Add(valor);
            lista.Children.Add(new Border { BorderBrush = Pincel("LineSoft"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(24, 9, 24, 9), Child = grade });
        }

        if (aPagar.Count > MaximoLinhas)
        {
            lista.Children.Add(Margem(Texto($"e mais {aPagar.Count - MaximoLinhas} em Lançamentos", 12, "Text3"), new Thickness(24, 6, 24, 4)));
        }

        return lista;
    }

    /// <summary>Despesas do mês pela categoria principal, com as subcategorias embaixo do nome e a barra na cor da série
    /// (até seis; o resto vira "Outras").</summary>
    private UIElement BlocoCategorias(IReadOnlyList<MovimentoFinanceiro> despesas)
    {
        var titulo = Texto("Para onde foi o dinheiro", 17, "Text1", FontWeights.SemiBold);
        var link = Link("Relatório de categorias", () => _irPara("Relatórios"));
        DockPanel.SetDock(link, Dock.Right);
        var lista = new StackPanel { Children = { new DockPanel { Children = { link, titulo } } } };
        if (despesas.Count == 0)
        {
            lista.Children.Add(Margem(Vazio("Nenhuma despesa neste mês."), new Thickness(0, 14, 0, 0)));
            return lista;
        }

        var categorias = _contexto.RepositorioCategoria.Listar().ToDictionary(c => c.Id);
        Dominio.Financeiro.Categoria? Principal(Dominio.Financeiro.CategoriaId? id) =>
            id is { } valor && categorias.TryGetValue(valor, out var c) ? c.PaiId is { } pai && categorias.TryGetValue(pai, out var p) ? p : c : null;
        var grupos = despesas
            .GroupBy(m => Principal(m.Categoria)?.Nome ?? "Sem categoria")
            .Select(g => (Nome: g.Key, Total: g.Sum(m => m.Valor),
                Sub: string.Join(", ", g.Select(m => m.Categoria is { } id && categorias.TryGetValue(id, out var c) && c.PaiId is not null ? c.Nome.ToLower(PtBr) : null)
                    .Where(n => n is not null).Distinct().Take(3))))
            .OrderByDescending(g => g.Total)
            .ToList();
        if (grupos.Count > 6)
        {
            grupos = [.. grupos.Take(5), ("Outras", grupos.Skip(5).Sum(g => g.Total), string.Join(", ", grupos.Skip(5).Take(3).Select(g => g.Nome.ToLower(PtBr))))];
        }

        var total = grupos.Sum(g => g.Total);
        var maior = grupos.Max(g => g.Total);
        var cores = new[] { "Serie1", "Serie2", "Serie3", "Serie4", "Serie5", "SerieDespesa" };
        for (var i = 0; i < grupos.Count; i++)
        {
            var (nome, valor, sub) = grupos[i];
            var rotulo = Texto(nome, 14, "Text1");
            if (sub.Length > 0)
            {
                rotulo.Inlines.Add(new System.Windows.Documents.Run(" " + sub) { FontSize = 12, Foreground = Pincel("Text3") });
            }

            rotulo.TextTrimming = TextTrimming.CharacterEllipsis;
            var percentual = Direita(Texto((valor / total).ToString("P0", PtBr), 12, "Text2"));
            percentual.Width = 36;
            percentual.VerticalAlignment = VerticalAlignment.Center;
            var numero = Texto(Centavos(valor), 14, "Text1", FontWeights.SemiBold);
            numero.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(percentual, Dock.Right);
            DockPanel.SetDock(numero, Dock.Right);
            lista.Children.Add(new StackPanel
            {
                Margin = new Thickness(0, 14, 0, 0),
                Children = { new DockPanel { Children = { percentual, numero, rotulo } }, Margem(Barra(6, (double)(valor / maior), Pincel(cores[i])), new Thickness(0, 5, 0, 0)) }
            });
        }

        return lista;
    }

    // ------------------------------------------------------------------ atalhos

    private Border Atalho(string titulo, Border? selo, string texto, string destino)
    {
        var cabecalho = new DockPanel();
        if (selo is not null)
        {
            DockPanel.SetDock(selo, Dock.Right);
            cabecalho.Children.Add(selo);
        }

        cabecalho.Children.Add(Texto(titulo, 13, "Text2"));
        var linha = Texto(texto, 15, "Text1", FontWeights.Medium);
        linha.TextTrimming = TextTrimming.CharacterEllipsis;
        var card = Card(new Thickness(20, 16, 20, 16));
        card.Child = new StackPanel { Children = { cabecalho, Margem(linha, new Thickness(0, 6, 0, 0)) } };
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.MouseEnter += (_, _) => card.BorderBrush = Pincel("LineHover");
        card.MouseLeave += (_, _) => card.BorderBrush = Pincel("Line");
        card.MouseLeftButtonUp += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara(destino));
        System.Windows.Automation.AutomationProperties.SetName(card, $"{titulo}: {texto}");
        return card;
    }

    private Border AtalhoOrcamento()
    {
        var acompanhamento = _contexto.PlanejamentoFinanceiro().Acompanhar(_mes).Where(a => a.Orcamento.TitularId is null).ToList();
        var nomes = NomesCategorias(_contexto.RepositorioCategoria.Listar());
        var estourados = acompanhamento.Where(a => a.Situacao == SituacaoOrcamento.Estourado).OrderByDescending(a => a.Gasto - a.Orcamento.LimiteMensal).ToList();
        var destaque = estourados.FirstOrDefault() ?? acompanhamento.OrderByDescending(a => a.Orcamento.LimiteMensal == 0 ? 0 : a.Gasto / a.Orcamento.LimiteMensal).FirstOrDefault();
        var texto = destaque is null ? "Nenhum orçamento definido"
            : $"{nomes(destaque.Orcamento.CategoriaId)}: {Centavos(destaque.Gasto)} de {Centavos(destaque.Orcamento.LimiteMensal)}";
        return Atalho("Orçamento", estourados.Count == 0 ? null : Selo(Quantos(estourados.Count, "estourado", "estourados"), "StatusVencidoBg", "StatusVencidoText"), texto, "Orçamento");
    }

    private Border AtalhoFatura(IReadOnlyList<SaldoConta> saldos, IReadOnlyList<MovimentoFinanceiro> movimentos, DateOnly hoje)
    {
        var faturas = saldos.Where(s => s.Conta.EhCartao)
            .SelectMany(s => LivroCaixa.Faturas(s.Conta, movimentos, hoje).Where(f => f.Status is StatusFatura.Fechada or StatusFatura.Vencida or StatusFatura.Aberta && f.Restante > 0))
            .OrderBy(f => f.Vencimento)
            .ToList();
        var proxima = faturas.FirstOrDefault(f => f.Status == StatusFatura.Vencida) ?? faturas.FirstOrDefault();
        if (proxima is null)
        {
            return Atalho("Fatura do cartão", null, saldos.Any(s => s.Conta.EhCartao) ? "Nenhuma fatura a pagar" : "Nenhum cartão cadastrado", "Contas e cartões");
        }

        var dias = proxima.Vencimento.DayNumber - hoje.DayNumber;
        var selo = proxima.Status == StatusFatura.Vencida ? Selo("vencida", "StatusVencidoBg", "StatusVencidoText")
            : dias <= 7 ? Selo(dias == 0 ? "vence hoje" : $"vence em {Quantos(dias, "dia", "dias")}", "StatusEmBreveBg", "StatusEmBreve")
            : Selo($"vence em {proxima.Vencimento:dd/MM}", "StatusNeutroBg", "StatusNeutro");
        var situacao = proxima.Status switch { StatusFatura.Aberta => "aberta", StatusFatura.Vencida => "vencida", _ => "fechada" };
        return Atalho("Fatura do cartão", selo, $"{Centavos(proxima.Restante)} · {situacao}", "Contas e cartões");
    }

    private Border AtalhoMetas(DateOnly hoje)
    {
        var andamento = _contexto.PlanejamentoFinanceiro().Metas(hoje).Where(p => !p.Atingida).ToList();
        return Atalho("Metas", null, andamento.Count == 0 ? "Nenhuma meta em andamento"
            : $"{Inteiro(andamento.Sum(p => p.Atual))} guardados · {Quantos(andamento.Count, "em andamento", "em andamento")}", "Metas");
    }
}
