using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Um número da faixa: rótulo, valor e a leitura dele (na cor do status, quando há um).</summary>
internal sealed record Indicador(string Rotulo, string Valor, string? Leitura = null, string? Status = null, string? Dica = null);

/// <summary>Linha de indicadores no topo das telas de tabela: os números que importam na área, lado a lado, cada um com o
/// rótulo (12, Texto 2) em cima do valor (16/600) e uma divisória entre eles. O clique num número abre a explicação dele em
/// modal; um (i) ao lado do rótulo avisa que há explicação. Cada módulo preenche em <c>Atualizar</c> com <see cref="Mostrar"/>.</summary>
internal sealed class FaixaResumo
{
    private readonly WrapPanel _linha = new();

    internal FrameworkElement Raiz => _linha;

    internal FaixaResumo()
    {
        // O botão tem 12 de respiro dos lados: a margem negativa alinha o primeiro rótulo com o título da página.
        _linha.Margin = new Thickness(-12, 0, 0, 12);
    }

    internal void Mostrar(params Indicador[] itens)
    {
        var recursos = Application.Current.Resources;
        _linha.Children.Clear();
        foreach (var item in itens)
        {
            if (_linha.Children.Count > 0)
            {
                _linha.Children.Add(new Border { Width = 1, Background = (Brush)recursos["Line"], Margin = new Thickness(0, 6, 0, 6) });
            }

            var rotulo = new StackPanel { Orientation = Orientation.Horizontal };
            rotulo.Children.Add(new TextBlock { Text = item.Rotulo, FontSize = (double)recursos["FontSizeCaption"], Foreground = (Brush)recursos["Text2"] });
            if (item.Dica is not null)
            {
                var info = Icone.Criar("info", 12, (Brush)recursos["Text3"]);
                info.Margin = new Thickness(4, 0, 0, 0);
                rotulo.Children.Add(info);
            }

            var conteudo = new StackPanel();
            conteudo.Children.Add(rotulo);
            conteudo.Children.Add(new TextBlock
            {
                Text = item.Valor,
                FontWeight = FontWeights.SemiBold,
                FontSize = 16,
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = (Brush)recursos[item.Status is null or "StatusOk" ? "Text1" : item.Status == "StatusEmDia" ? "StatusEmDia" : item.Status + "Text"]
            });
            var botao = new Button
            {
                Style = (Style)recursos["BotaoTextoStyle"],
                Content = conteudo,
                Height = double.NaN,
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 12, 0),
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            if (_linha.Children.Count > 0)
            {
                botao.Margin = new Thickness(12, 0, 12, 0);
            }

            System.Windows.Automation.AutomationProperties.SetName(botao, $"{item.Rotulo}: {item.Valor}");
            botao.Click += (_, _) => Explicar(item);
            _linha.Children.Add(botao);
        }
    }

    private static void Explicar(Indicador item) =>
        FichaDialogo.Mostrar(new Ficha(item.Rotulo, null, null, item.Valor, item.Leitura, [new SecaoFicha("Como ler este número", [], item.Dica)]),
            new AcaoFicha("Fechar", () => { }), [], [], null);
}
