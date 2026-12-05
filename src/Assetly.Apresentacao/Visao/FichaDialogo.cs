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

/// <summary>Atalho da ficha para o que está ligado ao registro ("Despesas e contas · 6 · R$ 1.275,77 em aberto").
/// Alerta: em vermelho (há algo vencido ali).</summary>
internal sealed record LigacaoFicha(string Rotulo, string Valor, Action Abrir, bool Alerta = false);

/// <summary>Conteúdo da ficha de um registro: o cabeçalho (situação + valor em destaque) e os dados agrupados em seções.
/// Opcionais: <see cref="Icone"/> (Lucide, no quadro de 48 px), <see cref="LegendaDestaque"/> embaixo do valor,
/// <see cref="Contexto"/> no topo da janela ("Bens · Ficha do bem") e <see cref="Ligacoes"/> (até 3 por linha).</summary>
internal sealed record Ficha(string Titulo, string? Situacao, string? ClasseSituacao, string? Destaque, string? Subtitulo, IReadOnlyList<SecaoFicha> Secoes)
{
    internal string? Icone { get; init; }

    internal string? LegendaDestaque { get; init; }

    internal string? Contexto { get; init; }

    internal IReadOnlyList<LigacaoFicha> Ligacoes { get; init; } = [];
}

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
            Width = 660,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        Action? escolhida = null;
        void Escolher(Action? acao)
        {
            escolhida = acao;
            janela.Close();
        }

        Button Botao(AcaoFicha acao, string estilo)
        {
            var botao = new Button { Content = acao.Texto, Style = (Style)recursos[estilo], IsEnabled = acao.Habilitada };
            botao.Click += (_, _) => Escolher(acao.Acao);
            return botao;
        }

        var corpo = new StackPanel();
        corpo.Children.Add(Cabecalho(ficha));
        if (ficha.Ligacoes.Count > 0)
        {
            corpo.Children.Add(Ligacoes(ficha.Ligacoes, Escolher));
        }

        foreach (var secao in ficha.Secoes)
        {
            if (Secao(secao, primeira: corpo.Children.Count == 1 + (ficha.Ligacoes.Count > 0 ? 1 : 0)) is { } elemento)
            {
                corpo.Children.Add(elemento);
            }
        }

        var direita = new List<UIElement>();
        if (mais.Count > 0)
        {
            direita.Add(AcoesApoio.BotaoMais(mais.Select(a => (a.Texto, a.Acao is null ? null : (Action)(() => Escolher(a.Acao)), a.Habilitada)).ToArray()));
        }

        direita.AddRange(secundarias.Select(a => (UIElement)Botao(a, "BotaoSecundarioStyle")));
        if (principal is not null)
        {
            var botao = Botao(principal, "BotaoPrimarioStyle");
            botao.Padding = new Thickness(16, 0, 16, 0);
            botao.IsDefault = true;
            direita.Add(botao);
        }

        var rodapeGrade = new Grid();
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rodapeGrade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (excluir is not null)
        {
            var botao = AcoesApoio.BotaoPerigo(excluir.Texto, () => { });
            botao.IsEnabled = excluir.Habilitada;
            botao.Click += (_, _) => Escolher(excluir.Acao);
            rodapeGrade.Children.Add(botao);
        }

        var painelDireita = UiApoio.Linha(8, direita.ToArray());
        Grid.SetColumn(painelDireita, 2);
        rodapeGrade.Children.Add(painelDireita);
        var rodape = new Border
        {
            Background = (Brush)recursos["FieldBg"],
            BorderBrush = (Brush)recursos["Line"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(20, 16, 20, 16),
            Margin = new Thickness(0, 16, 0, 0),
            Child = rodapeGrade
        };
        DockPanel.SetDock(rodape, Dock.Bottom);

        var rolagem = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 190),
            Content = new Border { Padding = new Thickness(28, 24, 28, 8), Child = corpo }
        };
        var raiz = new DockPanel();
        raiz.Children.Add(rodape);
        raiz.Children.Add(rolagem);

        JanelaEscura.PrepararDialogo(janela, ficha.Contexto ?? "Ficha", raiz, tituloDiscreto: true);
        DialogoApoio.ExibirModal(janela);
        if (escolhida is not null)
        {
            AcoesApoio.ExecutarComTratamento(escolhida);
        }
    }

    /// <summary>Quadro com o ícone, nome 20/600 com o selo da situação e o subtítulo; à direita, o valor em destaque.</summary>
    private static UIElement Cabecalho(Ficha ficha)
    {
        var recursos = Application.Current.Resources;
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (ficha.Icone is not null)
        {
            grade.Children.Add(new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = (CornerRadius)recursos["RadiusCard"],
                Background = (Brush)recursos["Ink5"],
                Margin = new Thickness(0, 0, 16, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = Icone.Criar(ficha.Icone, 22, (Brush)recursos["Teal"])
            });
        }

        var nome = new StackPanel { Orientation = Orientation.Horizontal };
        nome.Children.Add(new TextBlock
        {
            Text = ficha.Titulo,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)recursos["Text1"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!string.IsNullOrWhiteSpace(ficha.Situacao))
        {
            var selo = EtiquetaApoio.CriarEtiqueta(ficha.Situacao, ficha.ClasseSituacao ?? string.Empty);
            selo.VerticalAlignment = VerticalAlignment.Center;
            selo.Margin = new Thickness(10, 0, 0, 0);
            nome.Children.Add(selo);
        }

        var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { nome } };
        if (!string.IsNullOrWhiteSpace(ficha.Subtitulo))
        {
            textos.Children.Add(new TextBlock
            {
                Text = ficha.Subtitulo,
                FontSize = (double)recursos["FontSizeLabel"],
                Foreground = (Brush)recursos["Text2"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        Grid.SetColumn(textos, 1);
        grade.Children.Add(textos);

        if (!string.IsNullOrWhiteSpace(ficha.Destaque))
        {
            var valor = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 0, 0) };
            valor.Children.Add(new TextBlock
            {
                Text = ficha.Destaque,
                FontSize = 24,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)recursos["Text1"],
                HorizontalAlignment = HorizontalAlignment.Right
            });
            if (!string.IsNullOrWhiteSpace(ficha.LegendaDestaque))
            {
                valor.Children.Add(new TextBlock
                {
                    Text = ficha.LegendaDestaque,
                    FontSize = (double)recursos["FontSizeCaption"],
                    Foreground = (Brush)recursos["Text2"],
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            Grid.SetColumn(valor, 2);
            grade.Children.Add(valor);
        }

        return grade;
    }

    /// <summary>Atalhos para o que está ligado ao registro, três por linha; o clique fecha a ficha e abre o destino.</summary>
    private static UIElement Ligacoes(IReadOnlyList<LigacaoFicha> ligacoes, Action<Action?> escolher)
    {
        var recursos = Application.Current.Resources;
        var grade = new Grid { Margin = new Thickness(-5, 20, -5, 0) };
        for (var c = 0; c < ColunasPorLinha; c++)
        {
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (var i = 0; i < ligacoes.Count; i++)
        {
            if (i % ColunasPorLinha == 0)
            {
                grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var ligacao = ligacoes[i];
            var corRotulo = (Brush)recursos[ligacao.Alerta ? "StatusVencidoText" : "Text2"];
            var rotulo = new DockPanel();
            var seta = Icone.Criar("arrow-up-right", 13, (Brush)recursos[ligacao.Alerta ? "StatusVencidoText" : "Teal"]);
            DockPanel.SetDock(seta, Dock.Right);
            rotulo.Children.Add(seta);
            rotulo.Children.Add(new TextBlock { Text = ligacao.Rotulo, FontSize = (double)recursos["FontSizeCaption"], Foreground = corRotulo });

            var linhaPadrao = (Brush)recursos[ligacao.Alerta ? "StatusVencidoCardLine" : "LinkCardLine"];
            var cartao = new Border
            {
                Background = (Brush)recursos[ligacao.Alerta ? "StatusVencidoCard" : "Ink4"],
                BorderBrush = linhaPadrao,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(5, 0, 5, 10),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = new StackPanel
                {
                    Children =
                    {
                        rotulo,
                        new TextBlock
                        {
                            Text = ligacao.Valor,
                            FontSize = 15,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = (Brush)recursos["Text1"],
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            Margin = new Thickness(0, 4, 0, 0)
                        }
                    }
                }
            };
            cartao.MouseEnter += (_, _) => cartao.BorderBrush = (Brush)recursos[ligacao.Alerta ? "StatusVencido" : "Teal"];
            cartao.MouseLeave += (_, _) => cartao.BorderBrush = linhaPadrao;
            cartao.MouseLeftButtonUp += (_, _) => escolher(ligacao.Abrir);
            System.Windows.Automation.AutomationProperties.SetName(cartao, $"{ligacao.Rotulo}: {ligacao.Valor}");
            Grid.SetRow(cartao, i / ColunasPorLinha);
            Grid.SetColumn(cartao, i % ColunasPorLinha);
            grade.Children.Add(cartao);
        }

        return grade;
    }

    /// <summary>Título 13/600 em texto intermediário e os dados em três colunas (rótulo 12 Texto 3, valor 14). Da segunda
    /// seção em diante, uma linha separa do que vem antes.</summary>
    private static UIElement? Secao(SecaoFicha secao, bool primeira)
    {
        var campos = secao.Campos.Where(c => !string.IsNullOrWhiteSpace(c.Valor) && c.Valor != "—").ToList();
        if (campos.Count == 0 && string.IsNullOrWhiteSpace(secao.Texto))
        {
            return null;
        }

        var recursos = Application.Current.Resources;
        var painel = new StackPanel();
        painel.Children.Add(new TextBlock { Text = secao.Titulo, Style = (Style)recursos["SecaoModalTituloStyle"], Margin = new Thickness(0, 0, 0, 12) });

        if (campos.Count > 0)
        {
            var grade = new Grid { Margin = new Thickness(0, 0, -20, 0) };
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

                var rotulo = new TextBlock { Text = campos[i].Rotulo, FontSize = (double)recursos["FontSizeCaption"], Foreground = (Brush)recursos["Text3"] };
                var valor = new TextBlock
                {
                    Text = campos[i].Valor,
                    FontSize = (double)recursos["FontSizeBody"],
                    Foreground = (Brush)recursos["Text1"],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                var celula = new StackPanel { Margin = new Thickness(0, 0, 20, 14), Children = { rotulo, valor } };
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
                FontSize = (double)recursos["FontSizeBody"],
                Foreground = (Brush)recursos["TextMid"],
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21,
                Margin = new Thickness(0, 0, 0, 6)
            });
        }

        return new Border
        {
            BorderBrush = (Brush)recursos["Line"],
            BorderThickness = new Thickness(0, primeira ? 0 : 1, 0, 0),
            Padding = new Thickness(0, primeira ? 0 : 16, 0, 0),
            Margin = new Thickness(0, 20, 0, 0),
            Child = painel
        };
    }
}
