using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.CasoDeUso;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Painel patrimonial: quanto os bens em uso custaram, quanto valem hoje (estimativa por depreciação linear
/// conforme o tipo — ver <c>Depreciacao</c> no domínio), a distribuição por tipo e por responsável (modo
/// família), a evolução estimada ano a ano e os bens de maior valor. Valores em reais; bens em outra moeda
/// ficam fora dos totais e são informados no rodapé.
/// </summary>
internal sealed class ModuloPatrimonio : IModulo
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

    private readonly ContextoAplicacao _contexto;
    private readonly Grid _kpis = new();
    private readonly ContentControl _porTipo = new();
    private bool _semImoveis;
    private ResumoPatrimonio? _ultimoResumo;
    private readonly ContentControl _evolucao = new();
    private readonly ContentControl _porResponsavel = new();
    private readonly ContentControl _maiores = new();
    private string _comoCalcula = string.Empty;

    public string Titulo => "Patrimônio";
    public string Descricao => "Valor e depreciação";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloPatrimonio(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        var recursos = Application.Current.Resources;
        var cabecalho = CabecalhoTela("Patrimônio", "Quanto seus bens custaram, quanto valem hoje e quanto sobra descontando os financiamentos.",
            UiApoio.Linha(8,
                AcoesApoio.BotaoSecundario("Como é calculado", ExplicarCalculo),
                AcoesApoio.BotaoMais(
                    ("Atualizar o câmbio (Banco Central)…", () => ServicosOnlineApoio.ObterAgora(_contexto, Aplicacao.Servico.ServicoOnline.Cambio), true),
                    ("Relatório para o Imposto de Renda…", () => RelatorioIrpfApoio.Gerar(_contexto), true))));
        cabecalho.Margin = new Thickness(0, 0, 0, 14);

        for (var i = 0; i < 4; i++)
        {
            _kpis.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        _kpis.Margin = new Thickness(0, 0, 0, 14);

        var cardTipo = Card("Por tipo de bem", "valor estimado hoje · barra clara = valor de compra", _porTipo);
        var cardEvolucao = Card("Evolução estimada", "valor dos bens atuais no fim de cada ano", _evolucao);
        var cardResponsavel = Card("Por responsável", "modo família: bens atribuídos a cada pessoa", _porResponsavel);
        var cardMaiores = Card("Bens de maior valor", "estimativa hoje · % do valor de compra que resta", _maiores);

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Posicionar(grade, cardTipo, 0, 0, new Thickness(0, 0, 6, 12));
        Posicionar(grade, cardEvolucao, 0, 1, new Thickness(6, 0, 0, 12));
        Posicionar(grade, cardMaiores, 1, 0, new Thickness(0, 0, 6, 0));
        Posicionar(grade, cardResponsavel, 1, 1, new Thickness(6, 0, 0, 0));

        var pilha = new StackPanel();
        pilha.Children.Add(_kpis);
        pilha.Children.Add(grade);

        var raiz = new DockPanel { Margin = UiApoio.MargemPagina };
        DockPanel.SetDock(cabecalho, Dock.Top);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(new ScrollViewer { Content = pilha, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Conteudo = raiz;
    }

    private void ExplicarCalculo() =>
        FichaDialogo.Mostrar(new Ficha("Como os valores são calculados", null, null, null, "Estimativas a partir do que está cadastrado em Bens, Finanças e Investimentos.",
            [new SecaoFicha("Regras e avisos", [], _comoCalcula)]), new AcaoFicha("Fechar", () => { }), [], [], null);

    public void Atualizar()
    {
        var resumo = _contexto.CalcularPatrimonio().Executar(Hoje());
        _kpis.Children.Clear();
        var compra = ResumoOperacao("Valor de compra", Dinheiro(resumo.ValorCompra), $"{resumo.Itens.Count} bens em uso", "StatusInfo");
        var atual = ResumoOperacao("Valor estimado hoje", Dinheiro(resumo.ValorAtual), resumo.ValorCompra == 0 ? "—" : $"{(1 - resumo.PercentualDepreciado):P0} da compra", "StatusOk");
        var perda = ResumoOperacao("Depreciação acumulada", Dinheiro(resumo.Depreciacao), $"{resumo.PercentualDepreciado:P1} da compra", "StatusAviso");
        Posicionar(_kpis, compra, 0, 0, new Thickness(0, 0, 6, 0));
        Posicionar(_kpis, atual, 0, 1, new Thickness(6, 0, 6, 0));
        // Consolidado: bens + contas + investimentos − financiamentos, empréstimos e cartões (ver Finanças).
        var consolidado = _contexto.PatrimonioConsolidado(Hoje());
        var liquido = ResumoOperacao("Patrimônio líquido", Dinheiro(consolidado.Liquido),
            consolidado.TotalDividas == 0 ? "sem dívidas" : $"−{Formatador.Compacto(consolidado.TotalDividas)} em dívidas",
            consolidado.Liquido < 0 ? "StatusPerigo" : "StatusOk");
        Posicionar(_kpis, perda, 0, 2, new Thickness(6, 0, 6, 0));
        Posicionar(_kpis, liquido, 0, 3, new Thickness(6, 0, 0, 0));

        _ultimoResumo = resumo;
        DesenharPorTipo();
        _evolucao.Content = resumo.Evolucao.Count == 0 ? Vazio("Sem dados suficientes.") : Colunas(resumo.Evolucao);

        var comResponsavel = resumo.PorResponsavel.Where(g => g.Quantidade > 0).ToList();
        _porResponsavel.Content = comResponsavel.All(g => g.Rotulo == "Sem responsável")
            ? Vazio("Nenhum bem atribuído a uma pessoa. Cadastre pessoas (tipo \"Pessoa\") em Bens e escolha o responsável de cada bem.")
            : Barras(comResponsavel);

        _maiores.Content = resumo.Itens.Count == 0 ? Vazio("Nenhum bem com preço de compra.") : Maiores(resumo.Itens);

        var observacoes = new List<string>
        {
            "Estimativa por depreciação linear: eletrônicos 20% ao ano, veículos 12%, demais 10%, com um valor residual mínimo; imóveis mantêm o valor de compra. " +
            "Bens com valor atual informado (avaliação, tabela FIPE) ou taxa própria usam esses dados. Dívidas = parcelas de financiamento não pagas (Automóveis e Imóveis → Despesas)."
        };
        if (consolidado.Contas != 0 || consolidado.Investimentos != 0 || consolidado.Emprestimos != 0 || consolidado.Cartoes != 0)
        {
            observacoes.Add($"Patrimônio líquido = bens {Dinheiro(consolidado.Bens)} + contas {Dinheiro(consolidado.Contas)} + investimentos {Dinheiro(consolidado.Investimentos)}"
                + $" − financiamentos {Dinheiro(consolidado.FinanciamentosBens)} − empréstimos {Dinheiro(consolidado.Emprestimos)} − cartões {Dinheiro(consolidado.Cartoes)}.");
        }

        if (resumo.ParcelasEmAberto > 0)
        {
            observacoes.Add($"Dívidas: {Dinheiro(resumo.Dividas)} em {resumo.ParcelasEmAberto} parcela(s) de financiamento ainda não paga(s).");
        }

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
            observacoes.Add($"{resumo.EmOutraMoeda} bem(ns) com preço em outra moeda ficam fora dos totais em reais até você obter o câmbio (\"Atualizar câmbio\" ou automático em Configurações → Serviços online).");
        }

        _comoCalcula = string.Join(Environment.NewLine + Environment.NewLine, observacoes);
    }

    /// <summary>Os imóveis costumam valer muito mais que o resto e achatavam as outras barras em 1 px: com "Sem imóveis" a
    /// escala (e o percentual) passa a ser só dos demais tipos.</summary>
    private void DesenharPorTipo()
    {
        if (_ultimoResumo is not { } resumo || resumo.PorTipo.Count == 0)
        {
            _porTipo.Content = Vazio("Cadastre bens com preço de compra para ver a distribuição.");
            return;
        }

        var temImoveis = resumo.PorTipo.Any(p => p.Tipo == Dominio.Bem.TipoBem.Imovel) && resumo.PorTipo.Count > 1;
        var grupos = resumo.PorTipo
            .Where(p => !(_semImoveis && temImoveis && p.Tipo == Dominio.Bem.TipoBem.Imovel))
            .Select(p => p.Grupo with { Rotulo = Formatador.TextoEnum(p.Tipo) })
            .ToList();
        var barras = Barras(grupos);
        if (!temImoveis)
        {
            _porTipo.Content = barras;
            return;
        }

        var semImoveis = DialogoApoio.CaixaMarcacao("Sem imóveis (para comparar os demais tipos)", _semImoveis);
        semImoveis.Margin = new Thickness(0, 0, 0, 10);
        semImoveis.Click += (_, _) =>
        {
            _semImoveis = semImoveis.IsChecked == true;
            DesenharPorTipo();
        };
        _porTipo.Content = UiApoio.Coluna(0, semImoveis, barras);
    }

    private static string Dinheiro(decimal valor) => valor.ToString("C0", Cultura);

    private static void Posicionar(Grid grade, UIElement elemento, int linha, int coluna, Thickness margem)
    {
        if (elemento is FrameworkElement fe)
        {
            fe.Margin = margem;
        }

        Grid.SetRow(elemento, linha);
        Grid.SetColumn(elemento, coluna);
        grade.Children.Add(elemento);
    }

    private static Border Card(string titulo, string subtitulo, UIElement corpo)
    {
        var recursos = Application.Current.Resources;
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)recursos["PanelTituloStyle"] };
        var sub = UiApoio.Texto(subtitulo, 11, FontWeights.Normal, (Brush)recursos["TextMuted"]);
        var coluna = new StackPanel();
        coluna.Children.Add(tituloLabel);
        sub.Margin = new Thickness(0, 2, 0, 14);
        coluna.Children.Add(sub);
        coluna.Children.Add(corpo);
        return new Border { Style = (Style)recursos["CardPanelStyle"], Padding = new Thickness(18, 16, 18, 18), Child = coluna, MinHeight = 250 };
    }

    private static TextBlock Vazio(string texto) =>
        new() { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Brush)Application.Current.Resources["TextMuted"], Margin = new Thickness(0, 8, 0, 0) };

    /// <summary>Barras horizontais de série única: trilho claro = valor de compra, barra = valor hoje.</summary>
    private static UIElement Barras(IReadOnlyList<GrupoPatrimonio> grupos)
    {
        var recursos = Application.Current.Resources;
        var maximo = Math.Max(1m, grupos.Max(g => g.ValorCompra));
        var total = Math.Max(1m, grupos.Sum(g => g.ValorAtual));
        var destaque = (Brush)recursos["AccentPrimary"];
        var trilho = (Brush)recursos["AccentPrimaryHalo"];
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        var linha = 0;
        foreach (var grupo in grupos.OrderByDescending(g => g.ValorAtual))
        {
            grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            var rotulo = UiApoio.Texto($"{grupo.Rotulo}  ·  {grupo.Quantidade}", 12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
            rotulo.VerticalAlignment = VerticalAlignment.Center;
            rotulo.TextTrimming = TextTrimming.CharacterEllipsis;

            var area = new Grid { Height = 12, VerticalAlignment = VerticalAlignment.Center };
            // Mínimo de 1,5%: um tipo pequeno continua aparecendo como barra, não some.
            var fracao = Math.Max(0.015, (double)(grupo.ValorCompra / maximo));
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fracao, GridUnitType.Star) });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - fracao), GridUnitType.Star) });
            var trilhoBorda = new Border { Background = trilho, CornerRadius = new CornerRadius(0, 4, 4, 0) };
            var proporcao = grupo.ValorCompra == 0 ? 0 : (double)(grupo.ValorAtual / grupo.ValorCompra);
            var barraInterna = new Grid();
            barraInterna.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(proporcao, GridUnitType.Star) });
            barraInterna.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - proporcao, GridUnitType.Star) });
            barraInterna.Children.Add(new Border { Background = destaque, CornerRadius = new CornerRadius(0, 4, 4, 0) });
            trilhoBorda.Child = barraInterna;
            area.Children.Add(trilhoBorda);
            area.Background = Brushes.Transparent;
            area.ToolTip = $"{grupo.Rotulo}: {grupo.Quantidade} bem(ns)\nCompra: {Dinheiro(grupo.ValorCompra)}\nHoje: {Dinheiro(grupo.ValorAtual)} ({proporcao:P0})";

            var valor = UiApoio.Texto($"{Dinheiro(grupo.ValorAtual)}  ·  {(grupo.ValorAtual / total).ToString("P0", Cultura)}", 12, FontWeights.SemiBold, (Brush)recursos["TextTitle"]);
            valor.HorizontalAlignment = HorizontalAlignment.Right;
            valor.VerticalAlignment = VerticalAlignment.Center;

            Grid.SetRow(rotulo, linha);
            Grid.SetRow(area, linha);
            Grid.SetColumn(area, 1);
            Grid.SetRow(valor, linha);
            Grid.SetColumn(valor, 2);
            grade.Children.Add(rotulo);
            grade.Children.Add(area);
            grade.Children.Add(valor);
            linha++;
        }

        return grade;
    }

    /// <summary>Colunas de série única, uma por ano; rótulo de valor só na primeira e na última.</summary>
    private static UIElement Colunas(IReadOnlyList<PontoEvolucao> pontos)
    {
        var recursos = Application.Current.Resources;
        const double alturaArea = 150;
        var maximo = Math.Max(1m, pontos.Max(p => p.Valor));
        var grade = new Grid();
        grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(alturaArea) });
        grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
        var linhaBase = new Border { BorderBrush = (Brush)recursos["CardBorder"], BorderThickness = new Thickness(0, 0, 0, 1) };
        Grid.SetRow(linhaBase, 1);
        Grid.SetColumnSpan(linhaBase, Math.Max(1, pontos.Count));
        for (var i = 0; i < pontos.Count; i++)
        {
            var ponto = pontos[i];
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var altura = Math.Max(2, alturaArea * (double)(ponto.Valor / maximo));
            var coluna = new Border
            {
                Width = 26,
                Height = altura,
                VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(4, 4, 0, 0),
                Background = (Brush)recursos[ponto.Ano == Hoje().Year ? "AccentPrimary" : "AccentPrimaryHalo"],
                BorderBrush = (Brush)recursos["AccentPrimary"],
                BorderThickness = new Thickness(ponto.Ano == Hoje().Year ? 0 : 1, ponto.Ano == Hoje().Year ? 0 : 1, ponto.Ano == Hoje().Year ? 0 : 1, 0),
                ToolTip = ponto.Ano == Hoje().Year ? $"Hoje: {Dinheiro(ponto.Valor)}" : $"Fim de {ponto.Ano}: {Dinheiro(ponto.Valor)}"
            };
            Grid.SetRow(coluna, 1);
            Grid.SetColumn(coluna, i);
            grade.Children.Add(coluna);

            {
                var valor = UiApoio.Texto(Formatador.Compacto(ponto.Valor), 11, FontWeights.SemiBold, (Brush)recursos["TextSecondary"]);
                valor.HorizontalAlignment = HorizontalAlignment.Center;
                valor.VerticalAlignment = VerticalAlignment.Bottom;
                valor.Margin = new Thickness(0, 0, 0, altura + 4);
                Grid.SetRow(valor, 0);
                Grid.SetRowSpan(valor, 2);
                Grid.SetColumn(valor, i);
                grade.Children.Add(valor);
            }

            var ano = UiApoio.Texto(ponto.Ano.ToString(CultureInfo.InvariantCulture), 11, ponto.Ano == Hoje().Year ? FontWeights.SemiBold : FontWeights.Normal,
                (Brush)recursos[ponto.Ano == Hoje().Year ? "TextTitle" : "TextMuted"]);
            ano.HorizontalAlignment = HorizontalAlignment.Center;
            ano.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetRow(ano, 2);
            Grid.SetColumn(ano, i);
            grade.Children.Add(ano);
        }

        grade.Children.Insert(0, linhaBase);
        return grade;
    }

    private static UIElement Maiores(IReadOnlyList<ItemPatrimonio> itens)
    {
        var recursos = Application.Current.Resources;
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var linha = 0;
        foreach (var item in itens.OrderByDescending(i => i.ValorAtual).Take(7))
        {
            grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            var nome = UiApoio.Texto(item.Bem.Nome.Valor, 12.5, FontWeights.Normal, (Brush)recursos["TextBody"]);
            nome.TextTrimming = TextTrimming.CharacterEllipsis;
            nome.VerticalAlignment = VerticalAlignment.Center;
            nome.ToolTip = $"{item.Bem.Nome.Valor}\nCompra: {Dinheiro(item.ValorCompra)}\nHoje: {Dinheiro(item.ValorAtual)}";
            var valor = UiApoio.Texto(Dinheiro(item.ValorAtual), 12.5, FontWeights.SemiBold, (Brush)recursos["TextTitle"]);
            valor.HorizontalAlignment = HorizontalAlignment.Right;
            valor.VerticalAlignment = VerticalAlignment.Center;
            var percentual = UiApoio.Texto(item.PercentualAtual.ToString("P0", Cultura), 11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
            percentual.HorizontalAlignment = HorizontalAlignment.Right;
            percentual.VerticalAlignment = VerticalAlignment.Center;
            var separador = new Border { BorderBrush = (Brush)recursos["CardBorder"], BorderThickness = new Thickness(0, linha == 0 ? 0 : 1, 0, 0) };
            Grid.SetRow(separador, linha);
            Grid.SetColumnSpan(separador, 3);
            Grid.SetRow(nome, linha);
            Grid.SetRow(valor, linha);
            Grid.SetColumn(valor, 1);
            Grid.SetRow(percentual, linha);
            Grid.SetColumn(percentual, 2);
            grade.Children.Add(separador);
            grade.Children.Add(nome);
            grade.Children.Add(valor);
            grade.Children.Add(percentual);
            linha++;
        }

        return grade;
    }
}
