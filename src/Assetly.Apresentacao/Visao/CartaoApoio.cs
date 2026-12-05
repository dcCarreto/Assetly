using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Peças das telas desenhadas em cards (Painel, Patrimônio, Finanças): cores pelos tokens, textos, cards, valores
/// em reais (inteiros nos destaques, com centavos nas listas, "−" nos negativos) e barras de trilho.</summary>
internal static class CartaoApoio
{
    internal static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    internal static ResourceDictionary Recursos => Application.Current.Resources;

    internal static Brush Pincel(string chave) => (Brush)Recursos[chave];

    internal static TextBlock Texto(string texto, double tamanho, string cor, FontWeight? peso = null) => new()
    {
        Text = texto,
        FontSize = tamanho,
        Foreground = Pincel(cor),
        FontWeight = peso ?? FontWeights.Normal
    };

    internal static string Inteiro(decimal valor) => valor < 0 ? "− " + Formatador.Reais(-valor) : Formatador.Reais(valor);

    internal static string Centavos(decimal valor) => valor < 0 ? "− " + (-valor).ToString("C2", PtBr) : valor.ToString("C2", PtBr);

    internal static string Quantos(int n, string singular, string plural) => $"{n} {(n == 1 ? singular : plural)}";

    internal static T Margem<T>(T elemento, Thickness margem) where T : FrameworkElement
    {
        elemento.Margin = margem;
        return elemento;
    }

    internal static TextBlock Direita(TextBlock texto)
    {
        texto.HorizontalAlignment = HorizontalAlignment.Right;
        texto.TextAlignment = TextAlignment.Right;
        return texto;
    }

    /// <summary>Valor grande que encolhe em vez de cortar quando a coluna fica estreita.</summary>
    internal static Viewbox Encolher(TextBlock texto) =>
        new() { Child = texto, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };

    internal static TextBlock Vazio(string texto) => new() { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Pincel("Text2") };

    /// <summary>Card: Tinta 2, borda Linha, raio 12.</summary>
    internal static Border Card(Thickness espaco) => new()
    {
        Background = Pincel("Ink2"),
        BorderBrush = Pincel("Line"),
        BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Recursos["RadiusCard"],
        Padding = espaco
    };

    /// <summary>Trilho Tinta 5 com o preenchimento na fração dada (raio = metade da altura).</summary>
    internal static Grid Barra(double altura, double fracao, Brush cor)
    {
        var grade = new Grid { Height = altura };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(fracao, 0, 1), GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - Math.Clamp(fracao, 0, 1), GridUnitType.Star) });
        var trilho = new Border { Background = Pincel("Ink5"), CornerRadius = new CornerRadius(altura / 2) };
        Grid.SetColumnSpan(trilho, 2);
        grade.Children.Add(trilho);
        grade.Children.Add(new Border { Background = cor, CornerRadius = new CornerRadius(altura / 2) });
        return grade;
    }

    /// <summary>Link teal (13/500) que leva à tela dona do número.</summary>
    internal static Button Link(string texto, Action abrir)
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
        botao.Click += (_, _) => AcoesApoio.ExecutarComTratamento(abrir);
        return botao;
    }

    /// <summary>Selo retangular de 20 px (fundo suave + texto colorido 11/500), como "Vencido" e "1 estourado".</summary>
    internal static Border Selo(string texto, string fundo, string cor) => new()
    {
        Background = Pincel(fundo),
        CornerRadius = new CornerRadius(4),
        Height = 20,
        Padding = new Thickness(6, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = texto, FontSize = 11, FontWeight = FontWeights.Medium, Foreground = Pincel(cor), VerticalAlignment = VerticalAlignment.Center }
    };
}
