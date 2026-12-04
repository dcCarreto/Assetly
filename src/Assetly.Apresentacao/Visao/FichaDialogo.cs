using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Um dado da ficha: rótulo em cima, valor embaixo. Valor vazio ou "—" não aparece.</summary>
internal sealed record CampoFicha(string Rotulo, string? Valor);

/// <summary>Grupo de dados da ficha. <paramref name="Texto"/> ocupa a largura toda (ex.: observações).</summary>
internal sealed record SecaoFicha(string Titulo, IReadOnlyList<CampoFicha> Campos, string? Texto = null);

/// <summary>Ação da ficha. Sem <paramref name="Acao"/> vira separador no menu "Mais".</summary>
internal sealed record AcaoFicha(string Texto, Action? Acao, bool Habilitada = true);

/// <summary>Conteúdo da ficha de um registro: o cabeçalho (situação + valor em destaque) e os dados agrupados em seções.</summary>
internal sealed record Ficha(string Titulo, string? Situacao, string? ClasseSituacao, string? Destaque, string? Subtitulo, IReadOnlyList<SecaoFicha> Secoes);

/// <summary>Ficha de um registro em janela modal: a lista mostra o essencial e o clique numa linha abre tudo aqui,
/// organizado em seções, com as ações do registro no rodapé (principal à direita, raras no "Mais", excluir à esquerda).
/// Uma ação fecha a ficha antes de rodar, para que formulários e confirmações não abram por cima de dados desatualizados.</summary>
internal static class FichaDialogo
{
    private const int ColunasPorLinha = 3;

    internal static void Mostrar(Ficha ficha, AcaoFicha? principal, IReadOnlyList<AcaoFicha> secundarias, IReadOnlyList<AcaoFicha> mais, AcaoFicha? excluir)
    {
        var recursos = Application.Current.Resources;
        var janela = new Window
        {
            Title = ficha.Titulo,
            Width = 640,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        Action? escolhida = null;

        Button Botao(AcaoFicha acao, string estilo)
        {
            var botao = new Button { Content = acao.Texto, Style = (Style)recursos[estilo], IsEnabled = acao.Habilitada, MinWidth = 88 };
            botao.Click += (_, _) => { escolhida = acao.Acao; janela.Close(); };
            return botao;
        }

        var corpo = new StackPanel();
        corpo.Children.Add(Cabecalho(ficha));
        foreach (var secao in ficha.Secoes)
        {
            if (Secao(secao) is { } elemento)
            {
                corpo.Children.Add(elemento);
            }
        }

        var direita = new List<UIElement>();
        if (mais.Count > 0)
        {
            direita.Add(AcoesApoio.BotaoMais(mais.Select(a => (a.Texto, a.Acao is null ? null : (Action)(() => { escolhida = a.Acao; janela.Close(); }), a.Habilitada)).ToArray()));
        }

        direita.AddRange(secundarias.Select(a => (UIElement)Botao(a, "BotaoSecundarioStyle")));
        if (principal is not null)
        {
            var botao = Botao(principal, "BotaoPrimarioStyle");
            botao.IsDefault = true;
            direita.Add(botao);
        }

        var rodapeGrade = new Grid();
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (excluir is not null)
        {
            rodapeGrade.Children.Add(Botao(excluir, "BotaoPerigoStyle"));
        }

        var painelDireita = UiApoio.Linha(8, direita.ToArray());
        Grid.SetColumn(painelDireita, 2);
        rodapeGrade.Children.Add(painelDireita);
        var rodape = new Border
        {
            Background = (Brush)recursos["TableFooterBg"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(22, 14, 22, 14),
            Child = rodapeGrade
        };
        DockPanel.SetDock(rodape, Dock.Bottom);

        var rolagem = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 190),
            Content = new Border { Padding = new Thickness(24, 20, 24, 22), Child = corpo }
        };
        var raiz = new DockPanel();
        raiz.Children.Add(rodape);
        raiz.Children.Add(rolagem);

        JanelaEscura.PrepararDialogo(janela, ficha.Titulo, raiz);
        DialogoApoio.ExibirModal(janela);
        if (escolhida is not null)
        {
            AcoesApoio.ExecutarComTratamento(escolhida);
        }
    }

    /// <summary>Situação e valor principal lado a lado, com a leitura do valor embaixo.</summary>
    private static UIElement Cabecalho(Ficha ficha)
    {
        var recursos = Application.Current.Resources;
        var coluna = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        var linha = new StackPanel { Orientation = Orientation.Horizontal };
        if (!string.IsNullOrWhiteSpace(ficha.Destaque))
        {
            linha.Children.Add(new TextBlock
            {
                Text = ficha.Destaque,
                FontFamily = (FontFamily)recursos["FontDisplay"],
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)recursos["TextTitle"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            });
        }

        if (!string.IsNullOrWhiteSpace(ficha.Situacao))
        {
            var selo = EtiquetaApoio.CriarEtiqueta(ficha.Situacao, ficha.ClasseSituacao ?? string.Empty);
            selo.VerticalAlignment = VerticalAlignment.Center;
            linha.Children.Add(selo);
        }

        coluna.Children.Add(linha);
        if (!string.IsNullOrWhiteSpace(ficha.Subtitulo))
        {
            coluna.Children.Add(new TextBlock
            {
                Text = ficha.Subtitulo,
                FontSize = 12.5,
                Foreground = (Brush)recursos["TextSecondary"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        return coluna;
    }

    private static UIElement? Secao(SecaoFicha secao)
    {
        var campos = secao.Campos.Where(c => !string.IsNullOrWhiteSpace(c.Valor) && c.Valor != "—").ToList();
        if (campos.Count == 0 && string.IsNullOrWhiteSpace(secao.Texto))
        {
            return null;
        }

        var recursos = Application.Current.Resources;
        var titulo = new TextBlock { Text = secao.Titulo, Style = (Style)recursos["PanelTituloStyle"], FontSize = 13 };
        var separador = new Border
        {
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 8, 0, 12)
        };
        var painel = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Children = { titulo, separador } };

        if (campos.Count > 0)
        {
            var grade = new Grid();
            for (var c = 0; c < ColunasPorLinha; c++)
            {
                grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (var i = 0; i < campos.Count; i++)
            {
                if (i % ColunasPorLinha == 0)
                {
                    grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                }

                var rotulo = new TextBlock { Text = campos[i].Rotulo, FontSize = 11.5, Foreground = (Brush)recursos["TextLabel"] };
                var valor = new TextBlock
                {
                    Text = campos[i].Valor,
                    FontSize = 13.5,
                    Foreground = (Brush)recursos["TextTitle"],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                var celula = new StackPanel { Margin = new Thickness(0, 0, 16, 14), Children = { rotulo, valor } };
                Grid.SetRow(celula, i / ColunasPorLinha);
                Grid.SetColumn(celula, i % ColunasPorLinha);
                grade.Children.Add(celula);
            }

            painel.Children.Add(grade);
        }

        if (!string.IsNullOrWhiteSpace(secao.Texto))
        {
            painel.Children.Add(new TextBlock
            {
                Text = secao.Texto,
                FontSize = 13,
                Foreground = (Brush)recursos["TextBody"],
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }

        return painel;
    }
}
