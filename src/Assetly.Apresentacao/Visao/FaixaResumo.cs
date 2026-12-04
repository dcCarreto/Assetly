using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Um número da faixa: rótulo, valor e a leitura dele (na cor do status, quando há um).</summary>
internal sealed record Indicador(string Rotulo, string Valor, string? Leitura = null, string? Status = null, string? Dica = null);

/// <summary>Linha de indicadores no topo das telas de tabela: os números que importam na área, numa linha só e discreta
/// ("Bens em uso 10 · Valem hoje R$ 693 mil"). O clique num número abre a explicação dele em modal, em vez de espremer
/// leitura e dica embaixo de cada valor. Cada módulo preenche em <c>Atualizar</c> com <see cref="Mostrar"/>.</summary>
internal sealed class FaixaResumo
{
    private readonly WrapPanel _linha = new();

    internal FrameworkElement Raiz => _linha;

    internal FaixaResumo()
    {
        _linha.Margin = new Thickness(-10, -4, 0, 12);
    }

    internal void Mostrar(params Indicador[] itens)
    {
        var recursos = Application.Current.Resources;
        _linha.Children.Clear();
        foreach (var item in itens)
        {
            var conteudo = new StackPanel { Orientation = Orientation.Horizontal };
            if (item.Status is not null and not "StatusOk")
            {
                conteudo.Children.Add(new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = (Brush)recursos[item.Status + "Border"],
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 7, 0)
                });
            }

            conteudo.Children.Add(new TextBlock { Text = item.Rotulo, Foreground = (Brush)recursos["TextSecondary"], VerticalAlignment = VerticalAlignment.Center });
            conteudo.Children.Add(new TextBlock
            {
                Text = item.Valor,
                FontWeight = FontWeights.SemiBold,
                FontSize = 14,
                Foreground = (Brush)recursos[item.Status is null or "StatusOk" ? "TextTitle" : item.Status + "Text"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0)
            });
            var botao = new Button { Style = (Style)recursos["BotaoTextoStyle"], Content = conteudo, Margin = new Thickness(0, 0, 6, 0) };
            System.Windows.Automation.AutomationProperties.SetName(botao, $"{item.Rotulo}: {item.Valor}");
            botao.Click += (_, _) => Explicar(item);
            _linha.Children.Add(botao);
        }
    }

    private static void Explicar(Indicador item) =>
        FichaDialogo.Mostrar(new Ficha(item.Rotulo, null, null, item.Valor, item.Leitura, [new SecaoFicha("Como ler este número", [], item.Dica)]),
            new AcaoFicha("Fechar", () => { }), [], [], null);
}
