using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Financeiro;
using static Assetly.Apresentacao.Visao.ContextoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Patrimônio: a conta inteira numa linha (bens + investimentos + contas − dívidas = patrimônio líquido), o valor dos bens
/// ao fim de cada ano, quanto do valor pago ainda resta por tipo, os bens de maior valor e a divisão por responsável.
/// Estimativa por depreciação linear conforme o tipo (ver <c>Depreciacao</c> no domínio); valores em reais inteiros.
/// </summary>
internal sealed class ModuloPatrimonio : IModulo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private const double LarguraDuasColunas = 932;

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irPara;
    private readonly StackPanel _pagina = new();
    private readonly Border _equacao = Card(new Thickness(24, 22, 24, 22));
    private readonly Border _evolucao = Card(new Thickness(24, 20, 24, 20));
    private readonly Border _porTipo = Card(new Thickness(24, 20, 24, 20));
    private readonly Border _maiores = Card(new Thickness(0));
    private readonly Border _porResponsavel = Card(new Thickness(24, 20, 24, 20));
    private readonly Grid _linha1;
    private readonly Grid _linha2;
    private bool? _umaColuna;
    private string _comoCalcula = string.Empty;

    public string Titulo => "Patrimônio";
    public string Descricao => "Valor e depreciação";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloPatrimonio(ContextoAplicacao contexto, Action<string> irPara)
    {
        _contexto = contexto;
        _irPara = irPara;
        var cabecalho = LayoutApoio.CabecalhoTela("Patrimônio", "Quanto você tem, quanto vale hoje e quanto sobra depois das dívidas.",
            UiApoio.Linha(8,
                AcoesApoio.BotaoSecundario("Como é calculado", ExplicarCalculo),
                AcoesApoio.BotaoMais(
                    ("Atualizar o câmbio (Banco Central)…", () => ServicosOnlineApoio.ObterAgora(_contexto, Aplicacao.Servico.ServicoOnline.Cambio), true),
                    ("Relatório para o Imposto de Renda…", () => RelatorioIrpfApoio.Gerar(_contexto), true))));

        _linha1 = DuasColunas(_evolucao, _porTipo);
        _linha2 = DuasColunas(_maiores, _porResponsavel);
        foreach (var bloco in new UIElement[] { cabecalho, _equacao, _linha1, _linha2 })
        {
            _pagina.Children.Add(bloco);
        }

        var rolagem = new ScrollViewer { Content = _pagina, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        rolagem.SizeChanged += (_, e) => Distribuir(e.NewSize.Width < LarguraDuasColunas);
        Distribuir(false);
        Conteudo = rolagem;
    }

    private static Grid DuasColunas(UIElement esquerda, UIElement direita)
    {
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.Children.Add(esquerda);
        grade.Children.Add(direita);
        return grade;
    }

    /// <summary>Grade 1,25fr / 1fr com 20 px entre os blocos; na janela mínima, uma coluna e margens menores (como o Painel).</summary>
    private void Distribuir(bool umaColuna)
    {
        if (_umaColuna == umaColuna)
        {
            return;
        }

        _umaColuna = umaColuna;
        _pagina.Margin = umaColuna ? new Thickness(20, 20, 20, 24) : new Thickness(32, 28, 32, 32);
        foreach (var grade in new[] { _linha1, _linha2 })
        {
            grade.ColumnDefinitions[1].Width = umaColuna ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            var (esquerda, direita) = ((FrameworkElement)grade.Children[0], (FrameworkElement)grade.Children[1]);
            Grid.SetColumn(direita, umaColuna ? 0 : 1);
            Grid.SetRow(direita, umaColuna ? 1 : 0);
            esquerda.Margin = new Thickness(0, 0, umaColuna ? 0 : 20, 0);
            direita.Margin = new Thickness(0, umaColuna ? 20 : 0, 0, 0);
        }

        foreach (FrameworkElement filho in _pagina.Children)
        {
            filho.Margin = new Thickness(0, 0, 0, ReferenceEquals(filho, _linha2) ? 0 : 20);
        }
    }

    private void ExplicarCalculo() =>
        FichaDialogo.Mostrar(new Ficha("Como os valores são calculados", null, null, null, "Estimativas a partir do que está cadastrado em Bens, Finanças e Investimentos.",
            [new SecaoFicha("Regras e avisos", [], _comoCalcula)]), new AcaoFicha("Fechar", () => { }), [], [], null);

    public void Atualizar()
    {
        var resumo = _contexto.CalcularPatrimonio().Executar(Hoje());
        var consolidado = _contexto.PatrimonioConsolidado(Hoje());
        _equacao.Child = Equacao(consolidado, resumo);
        _evolucao.Child = Bloco("Valor dos bens ao fim de cada ano", "bens atuais, estimados com a depreciação de cada tipo",
            resumo.Evolucao.Count < 2 || resumo.Evolucao.All(p => p.Valor == 0) ? Vazio("Cadastre bens com data e preço de compra para ver a evolução.") : Evolucao(resumo));
        _porTipo.Child = Bloco("Por tipo de bem", "barra = quanto do valor pago ainda resta",
            resumo.PorTipo.Count == 0 ? Vazio("Cadastre bens com preço de compra para ver a distribuição.") : PorTipo(resumo));
        _maiores.Child = Maiores(resumo.Itens);
        _porResponsavel.Child = Bloco("Por responsável", "modo família · valor dos bens hoje",
            resumo.PorResponsavel.Count == 0 ? Vazio("Nenhum bem com valor ainda.") : PorResponsavel(resumo.PorResponsavel));

        var observacoes = new List<string>
        {
            "Estimativa por depreciação linear: eletrônicos 20% ao ano, veículos 12%, demais 10%, com um valor residual mínimo; imóveis mantêm o valor de compra. " +
            "Bens com valor atual informado (avaliação, tabela FIPE) ou taxa própria usam esses dados.",
            $"Patrimônio líquido = bens {Inteiro(consolidado.Bens)} + investimentos {Inteiro(consolidado.Investimentos)} + contas {Inteiro(consolidado.Contas)}"
                + $" − financiamentos {Inteiro(consolidado.FinanciamentosBens)} − empréstimos {Inteiro(consolidado.Emprestimos)} − cartões {Inteiro(consolidado.Cartoes)}."
        };
        if (resumo.SemPreco > 0)
        {
            observacoes.Add($"{resumo.SemPreco} bem(ns) sem preço de compra nem valor informado não entram nos totais.");
        }

        if (resumo.SemDataCompra > 0)
        {
            observacoes.Add($"{resumo.SemDataCompra} bem(ns) sem data de compra são contados pelo preço cheio.");
        }

        if (resumo.EmOutraMoeda > 0)
        {
            observacoes.Add($"{resumo.EmOutraMoeda} bem(ns) com preço em outra moeda ficam fora dos totais em reais até você obter o câmbio (Mais › Atualizar o câmbio, ou automático em Configurações › Serviços online).");
        }

        _comoCalcula = string.Join(Environment.NewLine + Environment.NewLine, observacoes);
    }

    // ------------------------------------------------------------------ a conta

    /// <summary>Bens hoje + Investimentos + Contas − Dívidas = caixa teal do patrimônio líquido; embaixo, o pago, a depreciação e onde moram as dívidas.</summary>
    private UIElement Equacao(PatrimonioConsolidado consolidado, ResumoPatrimonio resumo)
    {
        var grade = new Grid();
        var partes = new (string Nome, decimal Valor, Border Amostra, string Operador)[]
        {
            ("Bens hoje", consolidado.Bens, Amostra("Serie1"), "+"),
            ("Investimentos", consolidado.Investimentos, Amostra("Serie2"), "+"),
            ("Contas", consolidado.Contas, Amostra("Serie3"), "−"),
            ("Dívidas", consolidado.TotalDividas, new Border { Width = 8, Height = 2, Background = Pincel("StatusVencido") }, "=")
        };
        foreach (var (nome, valor, amostra, operador) in partes)
        {
            amostra.VerticalAlignment = VerticalAlignment.Center;
            amostra.Margin = new Thickness(0, 0, 6, 0);
            var item = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { amostra, Texto(nome, 12, "Text2") } },
                    Margem(Encolher(Texto(Inteiro(valor), 22, "Text1", FontWeights.SemiBold)), new Thickness(0, 4, 0, 0))
                }
            };
            var sinal = Texto(operador, 20, "Text3");
            sinal.HorizontalAlignment = HorizontalAlignment.Center;
            sinal.VerticalAlignment = VerticalAlignment.Bottom;
            sinal.Margin = new Thickness(0, 0, 0, 2);
            Adicionar(grade, item, new GridLength(1, GridUnitType.Star));
            Adicionar(grade, sinal, new GridLength(28));
        }

        var liquido = new Border
        {
            Background = Pincel("TealSoft"),
            BorderBrush = Pincel("TealEdge"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16, 12, 16, 12),
            Child = new StackPanel
            {
                Children =
                {
                    Texto("Patrimônio líquido", 12, "Teal"),
                    Margem(Encolher(Texto(Inteiro(consolidado.Liquido), 28, consolidado.Liquido < 0 ? "StatusVencido" : "Text1", FontWeights.SemiBold)), new Thickness(0, 4, 0, 0))
                }
            }
        };
        Adicionar(grade, liquido, new GridLength(1.3, GridUnitType.Star));

        var apoio = new WrapPanel();
        apoio.Children.Add(Leitura("Pago pelos bens ", Inteiro(resumo.ValorCompra), string.Empty));
        apoio.Children.Add(Leitura("Depreciação acumulada ", Inteiro(resumo.Depreciacao), $" ({resumo.PercentualDepreciado.ToString("P1", PtBr)})"));
        var dividas = new StackPanel { Orientation = Orientation.Horizontal, Children = { Texto("Dívidas: financiamento, empréstimo e cartão · ", 13, "Text2"), Link("ver em Finanças", "Finanças") } };
        apoio.Children.Add(dividas);
        return new StackPanel
        {
            Children =
            {
                grade,
                new Border
                {
                    BorderBrush = Pincel("Line"),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(0, 12, 0, 0),
                    Margin = new Thickness(0, 14, 0, 0),
                    Child = apoio
                }
            }
        };
    }

    private static void Adicionar(Grid grade, UIElement elemento, GridLength largura)
    {
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = largura });
        Grid.SetColumn(elemento, grade.Children.Count);
        grade.Children.Add(elemento);
    }

    private static TextBlock Leitura(string rotulo, string valor, string depois)
    {
        var texto = Texto(rotulo, 13, "Text2");
        texto.Inlines.Add(new System.Windows.Documents.Run(valor) { Foreground = Pincel("Text1"), FontWeight = FontWeights.SemiBold });
        texto.Inlines.Add(new System.Windows.Documents.Run(depois));
        texto.Margin = new Thickness(0, 0, 24, 0);
        return texto;
    }

    // ------------------------------------------------------------------ evolução

    /// <summary>Linha teal com área sobre três linhas de grade (eixo em "mil"), o valor de cada ano em milhares e, se houver,
    /// a compra que explica o maior salto. Desenhado em 560×220 e escalado para a largura do card.</summary>
    private static UIElement Evolucao(ResumoPatrimonio resumo)
    {
        var pontos = resumo.Evolucao;
        const double esquerda = 60, direita = 520, topo = 20, base_ = 190;
        var (minimo, maximo) = Eixo(pontos.Min(p => p.Valor), pontos.Max(p => p.Valor));
        double X(int i) => esquerda + i * (direita - esquerda) / (pontos.Count - 1);
        double Y(decimal valor) => base_ - (double)((valor - minimo) / (maximo - minimo)) * (base_ - topo);

        var tela = new Canvas { Width = 560, Height = 220 };
        var meio = (minimo + maximo) / 2;
        foreach (var (valor, y) in new[] { (maximo, topo), (meio, (topo + base_) / 2), (minimo, base_) })
        {
            tela.Children.Add(new Line { X1 = 40, X2 = 540, Y1 = y, Y2 = y, Stroke = Pincel("Line"), StrokeThickness = 1 });
            Colocar(tela, TextoEixo(EmMil(valor), "Text3", 11), 32, y + 4, ancora: 1);
        }

        var linha = new PathFigure { StartPoint = new Point(X(0), Y(pontos[0].Valor)) };
        var area = new PathFigure { StartPoint = new Point(X(0), base_), IsClosed = true };
        area.Segments.Add(new LineSegment(linha.StartPoint, false));
        for (var i = 1; i < pontos.Count; i++)
        {
            var ponto = new Point(X(i), Y(pontos[i].Valor));
            linha.Segments.Add(new LineSegment(ponto, true));
            area.Segments.Add(new LineSegment(ponto, false));
        }

        area.Segments.Add(new LineSegment(new Point(X(pontos.Count - 1), base_), false));
        tela.Children.Add(new Path { Data = new PathGeometry([area]), Fill = Pincel("TealSoft") });
        tela.Children.Add(new Path { Data = new PathGeometry([linha]), Stroke = Pincel("Teal"), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round });

        var anoAtual = pontos[^1].Ano;
        for (var i = 0; i < pontos.Count; i++)
        {
            var ultimo = i == pontos.Count - 1;
            var raio = ultimo ? 5 : 4;
            var circulo = new Ellipse
            {
                Width = raio * 2,
                Height = raio * 2,
                Fill = Pincel(ultimo ? "Teal" : "Ink2"),
                Stroke = ultimo ? null : Pincel("Teal"),
                StrokeThickness = 2
            };
            Canvas.SetLeft(circulo, X(i) - raio);
            Canvas.SetTop(circulo, Y(pontos[i].Valor) - raio);
            tela.Children.Add(circulo);
            var valor = TextoEixo((pontos[i].Valor / 1000).ToString("#,##0.0", PtBr), ultimo ? "Text1" : "TextMid", 12, ultimo);
            Colocar(tela, valor, X(i), Y(pontos[i].Valor) - 12, ancora: 0.5);
            Colocar(tela, TextoEixo(pontos[i].Ano.ToString(CultureInfo.InvariantCulture), pontos[i].Ano == anoAtual ? "Text1" : "Text3", 12), X(i), 210, ancora: 0.5);
        }

        if (resumo.MaiorCompra() is { } maior && pontos.ToList().FindIndex(p => p.Ano == maior.Ano) is var indice and >= 0)
        {
            var x = X(indice);
            var y = Y(pontos[indice].Valor);
            tela.Children.Add(new Line { X1 = x, X2 = x, Y1 = y + 12, Y2 = y + 72, Stroke = Pincel("LineHover"), StrokeDashArray = [3, 3] });
            var nota = TextoEixo($"compra de {maior.Item.Bem.Nome.Valor} ({Inteiro(maior.Item.ValorCompra)})", "Text2", 11);
            // Perto da borda direita o texto vai para a esquerda da linha.
            var paraEsquerda = x > 360;
            Colocar(tela, nota, paraEsquerda ? x - 8 : x + 8, y + 80, ancora: paraEsquerda ? 1 : 0);
        }

        System.Windows.Automation.AutomationProperties.SetName(tela,
            $"Valor dos bens de {pontos[0].Ano} a {pontos[^1].Ano}: de {Inteiro(pontos[0].Valor)} para {Inteiro(pontos[^1].Valor)}");
        // Só encolhe: numa coluna só (janela mínima) o gráfico fica no tamanho do desenho, sem letras gigantes.
        return new Viewbox { Child = tela, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// <summary>Limites redondos do eixo: passo "bonito" (1, 2, 2,5 ou 5 × 10ⁿ) com metade da faixa, começando num múltiplo de um quinto do passo.</summary>
    internal static (decimal Minimo, decimal Maximo) Eixo(decimal menor, decimal maior)
    {
        var faixa = Math.Max(maior - menor, Math.Max(Math.Abs(maior) * 0.05m, 1000m));
        var escala = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)(faixa / 2))));
        foreach (var multiplo in new[] { 1m, 2m, 2.5m, 5m, 10m, 20m })
        {
            var passo = multiplo * escala;
            var minimo = Math.Floor(menor / (passo / 5)) * (passo / 5);
            if (minimo + 2 * passo >= maior)
            {
                return (minimo, minimo + 2 * passo);
            }
        }

        return (menor, maior);
    }

    private static string EmMil(decimal valor) =>
        Math.Abs(valor) >= 1_000_000 ? $"{(valor / 1_000_000).ToString("#,##0.#", PtBr)} mi" : $"{(valor / 1000).ToString("#,##0", PtBr)} mil";

    private static TextBlock TextoEixo(string texto, string cor, double tamanho, bool forte = false) =>
        Texto(texto, tamanho, cor, forte ? FontWeights.SemiBold : FontWeights.Normal);

    /// <summary>Põe o texto no canvas com a linha de base em <paramref name="y"/> e âncora horizontal (0 início, 0,5 meio, 1 fim), como o text-anchor do SVG.</summary>
    private static void Colocar(Canvas tela, TextBlock texto, double x, double y, double ancora)
    {
        texto.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(texto, x - texto.DesiredSize.Width * ancora);
        Canvas.SetTop(texto, y - texto.DesiredSize.Height * 0.8);
        tela.Children.Add(texto);
    }

    // ------------------------------------------------------------------ por tipo, maiores, responsável

    private static UIElement PorTipo(ResumoPatrimonio resumo)
    {
        var total = Math.Max(1m, resumo.ValorAtual);
        var lista = new StackPanel();
        foreach (var (tipo, grupo) in resumo.PorTipo)
        {
            var grade = new Grid { Margin = new Thickness(0, lista.Children.Count == 0 ? 0 : 14, 0, 0) };
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            var resta = Math.Min(1m, grupo.PercentualQueResta);
            var nome = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Texto(Formatador.TextoEnum(tipo), 14, "Text1"), Texto(Quantos(grupo.Quantidade), 12, "Text3") } };
            var barra = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
                Children =
                {
                    Barra(8, (double)resta, "Teal"),
                    Margem(Texto($"{resta.ToString("P0", PtBr)} de {Inteiro(grupo.ValorCompra)}", 11, "Text2"), new Thickness(0, 4, 0, 0))
                }
            };
            var parte = grupo.ValorAtual / total;
            var valor = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Children =
                {
                    Direita(Texto(Inteiro(grupo.ValorAtual), 14, "Text1", FontWeights.SemiBold)),
                    Direita(Texto($"{parte.ToString(parte < 0.005m ? "P1" : "P0", PtBr)} do total", 12, "Text3"))
                }
            };
            Grid.SetColumn(barra, 1);
            Grid.SetColumn(valor, 2);
            grade.Children.Add(nome);
            grade.Children.Add(barra);
            grade.Children.Add(valor);
            lista.Children.Add(grade);
        }

        return lista;
    }

    /// <summary>Trilho Tinta 5 com o preenchimento na fração dada (raio = metade da altura).</summary>
    private static Grid Barra(double altura, double fracao, string cor)
    {
        var grade = new Grid { Height = altura };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, fracao), GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - fracao), GridUnitType.Star) });
        var trilho = new Border { Background = Pincel("Ink5"), CornerRadius = new CornerRadius(altura / 2) };
        Grid.SetColumnSpan(trilho, 2);
        grade.Children.Add(trilho);
        grade.Children.Add(new Border { Background = Pincel(cor), CornerRadius = new CornerRadius(altura / 2) });
        return grade;
    }

    private UIElement Maiores(IReadOnlyList<ItemPatrimonio> itens)
    {
        var titulo = Texto("Bens de maior valor", 17, "Text1", FontWeights.SemiBold);
        titulo.VerticalAlignment = VerticalAlignment.Center;
        var link = Link("Ver todos os bens", "Bens");
        DockPanel.SetDock(link, Dock.Right);
        var lista = new StackPanel { Children = { new DockPanel { Margin = new Thickness(24, 20, 24, 10), Children = { link, titulo } } } };
        if (itens.Count == 0)
        {
            lista.Children.Add(Margem(Vazio("Nenhum bem com preço de compra."), new Thickness(24, 0, 24, 20)));
            return lista;
        }

        foreach (var item in itens.Take(7))
        {
            var grade = new Grid();
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            var nome = Texto(item.Bem.Nome.Valor, 14, "Text1");
            nome.TextTrimming = TextTrimming.CharacterEllipsis;
            nome.VerticalAlignment = VerticalAlignment.Center;
            var resta = Math.Min(1m, item.PercentualAtual);
            var percentual = Direita(Texto(resta.ToString("P0", PtBr), 12, "Text2"));
            percentual.Width = 34;
            percentual.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(percentual, Dock.Right);
            var mini = Barra(4, (double)resta, "Text3");
            var meio = new DockPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { percentual, mini } };
            var valor = Direita(Texto(Inteiro(item.ValorAtual), 14, "Text1", FontWeights.Medium));
            valor.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(meio, 1);
            Grid.SetColumn(valor, 2);
            grade.Children.Add(nome);
            grade.Children.Add(meio);
            grade.Children.Add(valor);
            lista.Children.Add(new Border
            {
                BorderBrush = Pincel("LineSoft"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(24, 10, 24, 10),
                Child = grade
            });
        }

        return lista;
    }

    /// <summary>Barra empilhada de 12 px (2 px entre as partes) e a legenda: pessoas nas cores de série, os bens da casa em cinza.</summary>
    private static UIElement PorResponsavel(IReadOnlyList<GrupoPatrimonio> grupos)
    {
        var total = Math.Max(1m, grupos.Sum(g => g.ValorAtual));
        var cores = new Queue<string>(["Serie1", "Serie2", "Serie3", "Serie4", "Serie5"]);
        var partes = grupos.Select(g => (Grupo: g, Casa: g.Rotulo == "Sem responsável")).ToList();
        var barra = new Grid { Height = 12 };
        var legenda = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        foreach (var (grupo, casa) in partes)
        {
            Brush cor = casa ? new SolidColorBrush((Color)Recursos["HachuraColor"]) : Pincel(cores.Count > 1 ? cores.Dequeue() : cores.Peek());
            barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(grupo.ValorAtual / total), GridUnitType.Star) });
            var segmento = new Rectangle { Fill = cor, Margin = new Thickness(0, 0, barra.Children.Count < partes.Count - 1 ? 2 : 0, 0) };
            Grid.SetColumn(segmento, barra.Children.Count);
            barra.Children.Add(segmento);

            var amostra = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = cor, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var nome = Texto(casa ? "Bens da casa" : grupo.Rotulo, 14, "Text1");
            nome.Inlines.Add(new System.Windows.Documents.Run($" · {Quantos(grupo.Quantidade)}") { Foreground = Pincel("Text3") });
            nome.TextTrimming = TextTrimming.CharacterEllipsis;
            var percentual = Direita(Texto((grupo.ValorAtual / total).ToString("P0", PtBr), 14, "Text2"));
            percentual.Width = 46;
            var valor = Texto(Inteiro(grupo.ValorAtual), 14, "Text1", FontWeights.SemiBold);
            valor.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(amostra, Dock.Left);
            DockPanel.SetDock(percentual, Dock.Right);
            DockPanel.SetDock(valor, Dock.Right);
            legenda.Children.Add(new DockPanel { Margin = new Thickness(0, legenda.Children.Count == 0 ? 0 : 10, 0, 0), Children = { amostra, percentual, valor, nome } });
        }

        var conteudo = new StackPanel { Children = { UiApoio.RecortarCantos(barra, 6), legenda } };
        if (partes.All(p => p.Casa))
        {
            conteudo.Children.Add(Margem(Vazio("Escolha o responsável de cada bem (Pessoas da família em Configurações) para ver a divisão."), new Thickness(0, 12, 0, 0)));
        }

        return conteudo;
    }

    // ------------------------------------------------------------------ apoio

    private static ResourceDictionary Recursos => Application.Current.Resources;

    private static Brush Pincel(string chave) => (Brush)Recursos[chave];

    private static TextBlock Texto(string texto, double tamanho, string cor, FontWeight? peso = null) => new()
    {
        Text = texto,
        FontSize = tamanho,
        Foreground = Pincel(cor),
        FontWeight = peso ?? FontWeights.Normal
    };

    private static T Margem<T>(T elemento, Thickness margem) where T : FrameworkElement
    {
        elemento.Margin = margem;
        return elemento;
    }

    /// <summary>Valor grande que encolhe em vez de cortar quando a coluna fica estreita.</summary>
    private static Viewbox Encolher(TextBlock texto) =>
        new() { Child = texto, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };

    private static TextBlock Direita(TextBlock texto)
    {
        texto.HorizontalAlignment = HorizontalAlignment.Right;
        texto.TextAlignment = TextAlignment.Right;
        return texto;
    }

    private static Border Amostra(string cor) => new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = Pincel(cor) };

    private static string Inteiro(decimal valor) => valor < 0 ? "− " + Formatador.Reais(-valor) : Formatador.Reais(valor);

    private static string Quantos(int n) => n == 1 ? "1 bem" : $"{n} bens";

    private static TextBlock Vazio(string texto) => new() { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Pincel("Text2") };

    /// <summary>Card da tela: Tinta 2, borda Linha, raio 12.</summary>
    private static Border Card(Thickness espaco) => new()
    {
        Background = Pincel("Ink2"),
        BorderBrush = Pincel("Line"),
        BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Recursos["RadiusCard"],
        Padding = espaco
    };

    /// <summary>Título 17/600 e a legenda 13 em Texto 2 em cima do conteúdo.</summary>
    private static StackPanel Bloco(string titulo, string legenda, UIElement corpo) => new()
    {
        Children =
        {
            Texto(titulo, 17, "Text1", FontWeights.SemiBold),
            Margem(Texto(legenda, 13, "Text2"), new Thickness(0, 4, 0, 14)),
            corpo
        }
    };

    /// <summary>Link teal que leva à tela dona do número.</summary>
    private Button Link(string texto, string destino)
    {
        var botao = new Button
        {
            Style = (Style)Recursos["BotaoTextoStyle"],
            Padding = new Thickness(0),
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Content = Texto(texto, 13, "Teal", FontWeights.Medium)
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, texto);
        botao.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara(destino));
        return botao;
    }
}
