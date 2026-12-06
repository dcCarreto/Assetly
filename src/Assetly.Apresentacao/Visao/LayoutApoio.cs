using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Estrutura de tela compartilhada por todos os módulos: primeira linha (título + ação),
/// contêiner de tabela, cards de configuração/resumo. Extraído da antiga TelaPrincipal.Abas.cs /
/// TelaPrincipal.cs na modularização — inclui o construtor ResumoOperacao
/// também usados pela galeria do tema (GaleriaTema), por isso ficam aqui e não em um módulo.</summary>
internal static class LayoutApoio
{
    /// <summary>Primeira linha de toda tela: título + subtítulo à esquerda, conteúdo específico da tela
    /// (busca + criação, ou o resumo do Painel) à direita. Em janela estreita, as ações descem para uma
    /// segunda linha em vez de espremer o título (que chegava a quebrar letra por letra).</summary>
    internal static FrameworkElement CabecalhoTela(string titulo, string subtitulo, FrameworkElement? direita)
    {
        const double larguraMinimaTitulo = 280;
        var recursos = Application.Current.Resources;
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)recursos["TituloPaginaStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
        var subtituloLabel = new TextBlock
        {
            Text = subtitulo,
            FontSize = (double)recursos["FontSizeBody"],
            Foreground = (Brush)recursos["Text2"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var textos = UiApoio.Coluna(4, tituloLabel, subtituloLabel);
        textos.VerticalAlignment = VerticalAlignment.Center;
        textos.Margin = new Thickness(0, 0, 16, 0);

        var grade = new Grid { MinHeight = 52 };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(textos, 0);
        grade.Children.Add(textos);

        if (direita is not null)
        {
            direita.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(direita, 1);
            grade.Children.Add(direita);
            grade.SizeChanged += (_, e) =>
            {
                direita.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var empilhar = e.NewSize.Width - direita.DesiredSize.Width < larguraMinimaTitulo;
                Grid.SetRow(direita, empilhar ? 1 : 0);
                Grid.SetColumn(direita, empilhar ? 0 : 1);
                Grid.SetColumnSpan(direita, empilhar ? 2 : 1);
                direita.HorizontalAlignment = empilhar ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                direita.Margin = new Thickness(0, empilhar ? 14 : 0, 0, 0);
            };
        }

        return grade;
    }

    /// <summary>Estrutura comum das telas de tabela: título/ações no topo, barra de filtros, e o
    /// contêiner único da tabela (linhas, barra contextual de ações e resumo no rodapé). Com <paramref name="indicadores"/>,
    /// os números da área aparecem numa linha entre o cabeçalho e os filtros. Com <paramref name="mais"/> (telas com ficha em
    /// modal), as ações raras e o "Exportar CSV" vão para o menu "Mais" do cabeçalho, e barra contextual e resumo podem ser nulos.</summary>
    internal static UIElement TelaComTabela(
        string titulo, string descricao, FrameworkElement direitaCabecalho,
        FrameworkElement barraFiltro, DataGrid tabela, Border? barraContextual, Border? barraResumo, FaixaResumo? indicadores = null,
        (string Texto, Action? Acao, bool Habilitado)[]? mais = null, string? rodape = null, FrameworkElement? grafico = null)
    {
        System.Windows.Automation.AutomationProperties.SetName(tabela, titulo);
        void Exportar() => ExportacaoCsv.Salvar(tabela, titulo);
        var linhaFiltro = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        linhaFiltro.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linhaFiltro.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linhaFiltro.Children.Add(barraFiltro);
        if (mais is null)
        {
            var exportar = AcoesApoio.BotaoSecundario("Exportar CSV", Exportar);
            exportar.Height = 28;
            exportar.Margin = new Thickness(12, 0, 0, 0);
            exportar.ToolTip = "Salva as linhas visíveis (com o filtro e a busca atuais) numa planilha CSV";
            Grid.SetColumn(exportar, 1);
            linhaFiltro.Children.Add(exportar);
        }
        else
        {
            var itens = mais.Length == 0 ? [] : mais.Append(("", null, true));
            var botao = AcoesApoio.BotaoMais([.. itens, ("Exportar a lista (CSV)…", Exportar, true)]);
            InserirNoCabecalho(direitaCabecalho, ((Panel)direitaCabecalho).Children.Count - 1, botao);
        }

        var cabecalho = CabecalhoTela(titulo, descricao, direitaCabecalho);
        cabecalho.Margin = new Thickness(0, 0, 0, 18);

        var corpoGrade = new Grid();
        corpoGrade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        corpoGrade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        corpoGrade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var avisoVazio = TabelaApoio.CriarAvisoVazio(tabela, Criacoes.TryGetValue(direitaCabecalho, out var criacao) ? (criacao.Texto, criacao.Acao) : null);
        TabelaApoio.ColunasConfiguraveis(tabela, titulo);
        Grid.SetRow(tabela, 0);
        Grid.SetRow(avisoVazio, 0);
        corpoGrade.Children.Add(tabela);
        corpoGrade.Children.Add(avisoVazio);
        if (barraContextual is not null)
        {
            Grid.SetRow(barraContextual, 1);
            corpoGrade.Children.Add(barraContextual);
        }

        if (barraResumo is not null)
        {
            Grid.SetRow(barraResumo, 2);
            corpoGrade.Children.Add(barraResumo);
        }

        var moldura = new Border { Style = (Style)Application.Current.Resources["CardPanelStyle"], Child = UiApoio.RecortarCantos(corpoGrade, 11) };

        // Lugar das abas logo abaixo do cabeçalho (vazio fora dos módulos com abas — ver ModuloComAbas): assim o título
        // fica na mesma altura em todas as telas.
        var abas = new ContentControl { Focusable = false };
        var raiz = new Grid { Margin = UiApoio.MargemPagina, Tag = abas };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(cabecalho, 0);
        Grid.SetRow(abas, 1);
        Grid.SetRow(linhaFiltro, 3);
        Grid.SetRow(moldura, 4);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(abas);
        raiz.Children.Add(linhaFiltro);
        raiz.Children.Add(moldura);
        if (indicadores is not null || grafico is not null)
        {
            // Telas de leitura (Imposto de renda): o gráfico fica entre os totais e a tabela, como em Relatórios.
            var topo = new StackPanel();
            if (indicadores is not null)
            {
                topo.Children.Add(indicadores.Raiz);
            }

            if (grafico is not null)
            {
                grafico.Margin = new Thickness(0, indicadores is null ? 0 : 4, 0, 16);
                topo.Children.Add(grafico);
            }

            Grid.SetRow(topo, 2);
            raiz.Children.Add(topo);
        }

        if (rodape is not null)
        {
            // Nota curta embaixo da tabela (o que a lista não conta, atalhos).
            var nota = new TextBlock { Text = rodape, FontSize = 12, Foreground = (Brush)Application.Current.Resources["Text3"], Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(nota, 5);
            raiz.Children.Add(nota);
        }

        return raiz;
    }

    /// <summary>O título grande do cabeçalho de uma tela (o primeiro texto em TituloPaginaStyle), para o módulo com abas
    /// trocar pelo nome dele.</summary>
    internal static TextBlock? TituloDaTela(DependencyObject raiz)
    {
        var estilo = Application.Current.Resources["TituloPaginaStyle"];
        foreach (var filho in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
        {
            if (filho is TextBlock { } texto && ReferenceEquals(texto.Style, estilo))
            {
                return texto;
            }

            if (TituloDaTela(filho) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    /// <summary>O lugar das abas numa tela montada por <see cref="TelaComTabela"/> (nulo em outras telas).</summary>
    internal static ContentControl? LugarDasAbas(UIElement tela) => (tela as FrameworkElement)?.Tag as ContentControl;

    /// <summary>Busca (filtro em memória, <c>Ctrl+F</c> foca) e botão primário de criação, sempre à
    /// direita da primeira linha das telas de entidade.</summary>
    /// <summary>A caixa de busca tem largura fixa: dicas longas ("Buscar por nome, tipo, marca, nº de série...") eram
    /// cortadas no meio da palavra. Mantém o começo até a última palavra que cabe e termina com reticências.</summary>
    internal static string DicaCurta(string dica, int maximo = 40)
    {
        if (dica.Length <= maximo)
        {
            return dica;
        }

        var corte = dica.LastIndexOf(' ', maximo - 1);
        return (corte > 0 ? dica[..corte] : dica[..(maximo - 1)]).TrimEnd(' ', ',') + "…";
    }

    internal static (FrameworkElement Direita, TextBox Busca) CabecalhoBuscaCriacao(string placeholder, string textoNovo, Action acaoNovo, bool comSinalMais = true)
    {
        var busca = new TextBox
        {
            Style = (Style)Application.Current.Resources["CampoBuscaStyle"],
            Tag = DicaCurta(placeholder, 30)
        };
        System.Windows.Automation.AutomationProperties.SetName(busca, "Buscar");
        System.Windows.Automation.AutomationProperties.SetHelpText(busca, placeholder);
        var criar = AcoesApoio.BotaoPrimarioCriacao(textoNovo, acaoNovo, comSinalMais);
        var direita = UiApoio.Linha(8, busca, criar);
        Criacoes.AddOrUpdate(direita, new Criacao(textoNovo, acaoNovo));
        return (direita, busca);
    }

    private sealed record Criacao(string Texto, Action Acao);

    /// <summary>O "Novo…" de cada cabeçalho, para o convite em teal do estado vazio da tabela da mesma tela.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, Criacao> Criacoes = new();

    /// <summary>Acrescenta um controle às ações do cabeçalho (ao lado da busca) mantendo o mesmo espaço entre todos.</summary>
    internal static void InserirNoCabecalho(FrameworkElement direita, int indice, FrameworkElement elemento)
    {
        var painel = (Panel)direita;
        painel.Children.Insert(indice, elemento);
        for (var i = 0; i < painel.Children.Count; i++)
        {
            ((FrameworkElement)painel.Children[i]).Margin = new Thickness(i == 0 ? 0 : 10, 0, 0, 0);
        }
    }

    internal static Border BarraResumoTabela(TextBlock esquerda, TextBlock direita)
    {
        var recursos = Application.Current.Resources;
        esquerda.FontFamily = (FontFamily)recursos["FontUi"];
        esquerda.FontSize = 12;
        esquerda.Foreground = (Brush)recursos["TextSecondary"];
        esquerda.VerticalAlignment = VerticalAlignment.Center;
        direita.FontSize = 12;
        direita.Foreground = (Brush)recursos["TextSecondary"];
        direita.VerticalAlignment = VerticalAlignment.Center;

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(esquerda, 0);
        Grid.SetColumn(direita, 1);
        grade.Children.Add(esquerda);
        grade.Children.Add(direita);

        return new Border
        {
            Background = (Brush)recursos["TableFooterBg"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Height = 42,
            Padding = new Thickness(18, 0, 18, 0),
            Child = grade
        };
    }

    internal static DataGridLength Estrela(double fator) => new(fator, DataGridLengthUnitType.Star);

    /// <summary>Seção de Configurações ou Backup: na página fica só uma linha (título, o que tem dentro e "Abrir"); o conteúdo
    /// abre numa janela. Assim a página é um índice curto em vez de uma rolagem longa de opções.</summary>
    internal static Border CardConfiguracao(string titulo, string descricao, FrameworkElement conteudo) =>
        CardConfiguracao(titulo, descricao, () => AbrirSecao(titulo, conteudo));

    /// <summary>Linha de seção que abre outra coisa (ex.: uma tela inteira numa janela, ver <see cref="AbrirPaginaEmJanela"/>).</summary>
    internal static Border CardConfiguracao(string titulo, string descricao, Action abrirSecao)
    {
        var recursos = Application.Current.Resources;
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)recursos["PanelTituloStyle"] };
        var descricaoLabel = new TextBlock { Text = descricao, FontSize = 12.5, Foreground = (Brush)recursos["TextSecondary"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { tituloLabel, descricaoLabel } };
        var abrir = AcoesApoio.BotaoSecundario("Abrir", abrirSecao);
        System.Windows.Automation.AutomationProperties.SetName(abrir, "Abrir: " + titulo);
        abrir.VerticalAlignment = VerticalAlignment.Center;
        abrir.Margin = new Thickness(16, 0, 0, 0);
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(abrir, 1);
        grade.Children.Add(textos);
        grade.Children.Add(abrir);
        var linha = new Border { Style = (Style)recursos["CardPanelStyle"], Padding = new Thickness(20, 16, 20, 16), Child = grade, Cursor = System.Windows.Input.Cursors.Hand };
        linha.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origem && !EhDescendente(origem, abrir))
            {
                AcoesApoio.ExecutarComTratamento(abrirSecao);
            }
        };
        return linha;
    }

    private static bool EhDescendente(DependencyObject origem, DependencyObject ancestral)
    {
        for (var atual = origem; atual is not null; atual = VisualTreeHelper.GetParent(atual) ?? LogicalTreeHelper.GetParent(atual))
        {
            if (ReferenceEquals(atual, ancestral))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Uma tela inteira (tabela, filtros, ficha ao clicar) numa janela, para o que saiu das abas e mora em
    /// Configurações ou no "Mais" (Categorias, Pessoas da família, Faturas dos cartões). Recarrega quando os dados mudam.</summary>
    internal static void AbrirPaginaEmJanela(IPagina pagina, ContextoAplicacao contexto)
    {
        var conteudo = (FrameworkElement)pagina.Conteudo;
        Soltar(conteudo);
        pagina.Atualizar();
        var recursos = Application.Current.Resources;
        var janela = new Window
        {
            Title = pagina.Titulo,
            Width = 1040,
            Height = Math.Min(760, SystemParameters.WorkArea.Height - 60),
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        var fechar = new Button { Content = "Fechar", Style = (Style)recursos["BotaoSecundarioStyle"], IsCancel = true };
        fechar.Click += (_, _) => janela.Close();
        var rodape = new Border
        {
            Background = (Brush)recursos["FieldBg"],
            BorderBrush = (Brush)recursos["Line"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(20, 14, 20, 14),
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { fechar } }
        };
        DockPanel.SetDock(rodape, Dock.Bottom);
        var corpo = new Border { Child = conteudo };
        var raiz = new DockPanel { Children = { rodape, corpo } };
        void Recarregar() => pagina.Atualizar();
        contexto.DadosAlterados += Recarregar;
        janela.Closed += (_, _) =>
        {
            contexto.DadosAlterados -= Recarregar;
            corpo.Child = null;
        };
        JanelaEscura.PrepararDialogo(janela, pagina.Titulo, raiz);
        DialogoApoio.ExibirModal(janela);
    }

    private static void Soltar(FrameworkElement conteudo)
    {
        switch (conteudo.Parent)
        {
            case Decorator decorador:
                decorador.Child = null;
                break;
            case ContentControl controle:
                controle.Content = null;
                break;
            case Panel painel:
                painel.Children.Remove(conteudo);
                break;
        }
    }

    /// <summary>Mostra o conteúdo da seção numa janela. O mesmo elemento volta a ser usado na próxima abertura, por isso é
    /// solto do lugar anterior antes (uma janela fechada, ou o desenho em memória do autoteste).</summary>
    internal static void AbrirSecao(string titulo, FrameworkElement conteudo)
    {
        Soltar(conteudo);

        var recursos = Application.Current.Resources;
        var janela = new Window
        {
            Title = titulo,
            Width = 760,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        var fechar = new Button { Content = "Fechar", Style = (Style)recursos["BotaoPrimarioStyle"], MinWidth = 96, IsDefault = true, IsCancel = true };
        fechar.Click += (_, _) => janela.Close();
        var rodape = new Border
        {
            Background = (Brush)recursos["TableFooterBg"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(22, 14, 22, 14),
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { fechar } }
        };
        DockPanel.SetDock(rodape, Dock.Bottom);
        var corpo = new Border { Padding = new Thickness(24, 20, 24, 22), Child = conteudo };
        var rolagem = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 190),
            Content = corpo
        };
        var raiz = new DockPanel();
        raiz.Children.Add(rodape);
        raiz.Children.Add(rolagem);
        janela.Closed += (_, _) => corpo.Child = null;
        JanelaEscura.PrepararDialogo(janela, titulo, raiz);
        DialogoApoio.ExibirModal(janela);
    }

    /// <summary>Painel com cabeçalho (título + contador + elemento à direita) e corpo rolável — usado
    /// pelo Painel para "Alertas abertos" e "Prioridades".</summary>
    internal static Border PainelListaCard(string titulo, TextBlock contador, FrameworkElement direita, UIElement corpo)
    {
        var recursos = Application.Current.Resources;
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)recursos["PanelTituloStyle"] };
        contador.Style = (Style)recursos["PanelContadorTextoStyle"];
        var contadorBorda = new Border { Style = (Style)recursos["PanelContadorStyle"], Child = contador };
        var esquerda = UiApoio.Linha(8, tituloLabel, contadorBorda);

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(esquerda, 0);
        Grid.SetColumn(direita, 1);
        grade.Children.Add(esquerda);
        grade.Children.Add(direita);
        var cabecalho = new Border { Style = (Style)recursos["PanelHeaderStyle"], Child = grade };

        var corpoRolavel = new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 2, 0) };

        var raiz = new Grid();
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(cabecalho, 0);
        Grid.SetRow(corpoRolavel, 1);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(corpoRolavel);

        return new Border { Style = (Style)recursos["CardPanelStyle"], Child = raiz };
    }

    /// <summary>Card de indicador: rótulo com o ponto de status, valor em destaque e a leitura do número logo
    /// abaixo (na cor do status). A borda fica neutra — só o ponto e a leitura carregam a cor, para que a fileira
    /// não pareça três alertas diferentes. Também usado pela galeria do tema.</summary>
    internal static Border ResumoOperacao(string titulo, string valor, string detalhe, string prefixoStatus)
    {
        var recursos = Application.Current.Resources;
        var ponto = new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            Background = (Brush)recursos[prefixoStatus + "Border"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)recursos["RotuloKpiStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
        var valorLabel = new TextBlock { Text = valor, Style = (Style)recursos["ValorKpiStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
        var detalheLabel = new TextBlock
        {
            Text = detalhe,
            Style = (Style)recursos["DeltaKpiStyle"],
            Foreground = (Brush)recursos[prefixoStatus + "Text"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var conteudo = UiApoio.Coluna(0, UiApoio.Linha(8, ponto, tituloLabel), valorLabel, detalheLabel);
        return new Border { Style = (Style)recursos["CardKpiStyle"], MinHeight = 100, Child = conteudo };
    }
}
