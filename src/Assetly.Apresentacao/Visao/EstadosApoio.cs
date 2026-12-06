using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Assetly.Apresentacao.Visao;

/// <summary>Os estados do Design System: vazio (borda tracejada, ícone, frase e ação em teal), carregando (skeleton),
/// erro (bloco vermelho suave) e o toast com Desfazer.</summary>
internal static class EstadosApoio
{
    private static ResourceDictionary Recursos => Application.Current.Resources;

    /// <summary>Estado vazio: ícone em Texto 3, a frase e, com <paramref name="acao"/>, o convite em teal ("Nova garantia").</summary>
    internal static FrameworkElement EstadoVazio(string icone, string frase, out TextBlock texto, string? textoAcao = null, Action? acao = null)
    {
        texto = new TextBlock
        {
            Text = frase,
            FontSize = (double)Recursos["FontSizeLabel"],
            Foreground = (Brush)Recursos["Text1"],
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var conteudo = new StackPanel { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center };
        var simbolo = Icone.Criar(icone, 22, (Brush)Recursos["Text3"]);
        simbolo.HorizontalAlignment = HorizontalAlignment.Center;
        simbolo.Margin = new Thickness(0, 0, 0, 8);
        conteudo.Children.Add(simbolo);
        conteudo.Children.Add(texto);
        if (textoAcao is not null && acao is not null)
        {
            var link = new TextBlock { Text = textoAcao, Style = (Style)Recursos["PanelLinkStyle"], FontSize = (double)Recursos["FontSizeCaption"], HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            AcoesApoio.Clicavel(link, acao);
            System.Windows.Automation.AutomationProperties.SetName(link, textoAcao);
            conteudo.Children.Add(link);
        }

        // Border do WPF não tem traço tracejado: o retângulo atrás faz a moldura.
        var moldura = new Rectangle
        {
            Stroke = (Brush)Recursos["LineStrong"],
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            RadiusX = 10,
            RadiusY = 10,
            SnapsToDevicePixels = true
        };
        return new Grid { Children = { moldura, conteudo } };
    }

    /// <summary>Carregando: barras de 12 px em Tinta 5 (60%, 85% e 40% da largura), no lugar do conteúdo que ainda não chegou.</summary>
    internal static FrameworkElement Esqueleto(params double[] larguras)
    {
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition());
        var painel = new StackPanel();
        foreach (var fracao in larguras.Length == 0 ? [0.6, 0.85, 0.4] : larguras)
        {
            var barra = new Border
            {
                Height = 12,
                CornerRadius = (CornerRadius)Recursos["RadiusBadge"],
                Background = (Brush)Recursos["Ink5"],
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, painel.Children.Count == 0 ? 0 : 8, 0, 0)
            };
            painel.SizeChanged += (_, e) => barra.Width = e.NewSize.Width * fracao;
            painel.Children.Add(barra);
        }

        System.Windows.Automation.AutomationProperties.SetName(painel, "Carregando");
        grade.Children.Add(painel);
        return grade;
    }

    /// <summary>Bloco de erro: o que deu errado e, embaixo em Texto 2, o motivo e o que fazer (com a ação em teal).</summary>
    internal static Border BlocoErro(string titulo, string detalhe, string? textoAcao = null, Action? acao = null)
    {
        var detalheTexto = new TextBlock { Text = detalhe, Foreground = (Brush)Recursos["Text2"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        if (textoAcao is not null && acao is not null)
        {
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(textoAcao)) { Foreground = (Brush)Recursos["Teal"], TextDecorations = null };
            link.Click += (_, _) => AcoesApoio.ExecutarComTratamento(acao);
            detalheTexto.Inlines.Add(" ");
            detalheTexto.Inlines.Add(link);
        }

        var textos = new StackPanel
        {
            Children = { new TextBlock { Text = titulo, Foreground = (Brush)Recursos["Text1"], TextWrapping = TextWrapping.Wrap }, detalheTexto }
        };
        var icone = Icone.Criar("circle-alert", 16, (Brush)Recursos["StatusVencido"]);
        icone.VerticalAlignment = VerticalAlignment.Top;
        icone.Margin = new Thickness(0, 1, 10, 0);
        var linha = new DockPanel { Children = { icone, textos } };
        DockPanel.SetDock(icone, Dock.Left);
        var bloco = new Border
        {
            Background = (Brush)Recursos["StatusVencidoFaixa"],
            BorderBrush = (Brush)Recursos["StatusVencidoLinha"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = linha
        };
        System.Windows.Documents.TextElement.SetFontSize(bloco, (double)Recursos["FontSizeLabel"]);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(bloco, System.Windows.Automation.AutomationLiveSetting.Assertive);
        return bloco;
    }

    /// <summary>Toast com Desfazer: ✓ verde, a mensagem, "Desfazer" em teal e o atalho "Ctrl Z" em mono.</summary>
    internal static Border Toast(TextBlock mensagem, Action desfazer)
    {
        mensagem.FontSize = (double)Recursos["FontSizeLabel"];
        mensagem.Foreground = (Brush)Recursos["Text1"];
        mensagem.VerticalAlignment = VerticalAlignment.Center;
        mensagem.TextTrimming = TextTrimming.CharacterEllipsis;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(mensagem, System.Windows.Automation.AutomationLiveSetting.Polite);

        var botao = new Button
        {
            Style = (Style)Recursos["BotaoTextoStyle"],
            Content = new TextBlock { Text = "Desfazer", Foreground = (Brush)Recursos["Teal"], FontWeight = FontWeights.SemiBold },
            Height = 28,
            Padding = new Thickness(8, 0, 8, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, "Desfazer (Ctrl+Z)");
        botao.Click += (_, _) => AcoesApoio.ExecutarComTratamento(desfazer);
        var atalho = new TextBlock
        {
            Text = "Ctrl Z",
            FontFamily = (FontFamily)Recursos["FontMono"],
            FontSize = 11,
            Foreground = (Brush)Recursos["Text2"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var icone = Icone.Criar("circle-check", 16, (Brush)Recursos["StatusEmDia"]);

        var grade = new Grid();
        foreach (var largura in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
        {
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = largura });
        }

        icone.Margin = new Thickness(0, 0, 12, 0);
        botao.Margin = new Thickness(4, 0, 4, 0);
        Grid.SetColumn(mensagem, 1);
        Grid.SetColumn(botao, 2);
        Grid.SetColumn(atalho, 3);
        grade.Children.Add(icone);
        grade.Children.Add(mensagem);
        grade.Children.Add(botao);
        grade.Children.Add(atalho);
        return new Border
        {
            Background = (Brush)Recursos["Ink4"],
            BorderBrush = (Brush)Recursos["LineStrong"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 6, 12, 6),
            Effect = (System.Windows.Media.Effects.Effect)Recursos["ElevacaoMenu"],
            Child = grade
        };
    }
}
