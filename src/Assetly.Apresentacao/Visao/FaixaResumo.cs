using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Um número da faixa: rótulo, valor e a leitura dele (na cor do status, quando há um).</summary>
internal sealed record Indicador(string Rotulo, string Valor, string? Leitura = null, string? Status = null, string? Dica = null);

/// <summary>Faixa de indicadores no topo das telas de tabela: os números que importam na área, lidos antes da lista.
/// Cada módulo preenche em <c>Atualizar</c> com <see cref="Mostrar"/>.</summary>
internal sealed class FaixaResumo
{
    private readonly Grid _grade = new();

    internal Border Raiz { get; }

    internal FaixaResumo()
    {
        Raiz = new Border
        {
            Style = (Style)Application.Current.Resources["CardPanelStyle"],
            Padding = new Thickness(0, 14, 0, 14),
            Margin = new Thickness(0, 0, 0, 14),
            Child = _grade
        };
    }

    internal void Mostrar(params Indicador[] itens)
    {
        var recursos = Application.Current.Resources;
        _grade.Children.Clear();
        _grade.ColumnDefinitions.Clear();
        for (var i = 0; i < itens.Length; i++)
        {
            var item = itens[i];
            _grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var rotulo = new TextBlock { Text = item.Rotulo, Style = (Style)recursos["RotuloKpiStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
            var valor = new TextBlock
            {
                Text = item.Valor,
                FontFamily = (FontFamily)recursos["FontDisplay"],
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)recursos["TextTitle"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 1)
            };
            var coluna = new StackPanel { Children = { rotulo, valor } };
            if (item.Leitura is not null)
            {
                coluna.Children.Add(new TextBlock
                {
                    Text = item.Leitura,
                    FontSize = 11.5,
                    Foreground = (Brush)recursos[item.Status is null or "StatusOk" ? "TextMuted" : item.Status + "Text"],
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            var celula = new Border
            {
                BorderBrush = (Brush)recursos["CardBorder"],
                BorderThickness = new Thickness(i == 0 ? 0 : 1, 0, 0, 0),
                Padding = new Thickness(20, 0, 16, 0),
                Child = coluna,
                // Texto completo na dica: em janela estreita valor e leitura são cortados com reticências.
                ToolTip = string.Join(Environment.NewLine, new[] { $"{item.Rotulo}: {item.Valor}", item.Leitura, item.Dica }.Where(t => !string.IsNullOrEmpty(t))),
                Background = Brushes.Transparent
            };
            Grid.SetColumn(celula, i);
            _grade.Children.Add(celula);
        }
    }
}
