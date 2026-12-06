using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Botões, tratamento de erro, barra contextual de ações e atalhos de teclado — compartilhados
/// por todos os módulos de tabela. Extraído da antiga TelaPrincipal.Acoes.cs na modularização.</summary>
internal static class AcoesApoio
{
    internal static void ExecutarComTratamento(Action acao)
    {
        try
        {
            acao();
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException and not StackOverflowException)
        {
            // Validação (dado inválido, regra de negócio, registro inexistente) é retorno normal ao
            // usuário; o resto é inesperado e vai também para o log de diagnóstico.
            if (excecao is not (ArgumentException or InvalidOperationException or Aplicacao.Excecao.RecursoNaoEncontradoExcecao))
            {
                RegistroErros.Registrar("Erro ao executar ação", excecao);
            }

            DialogoApoio.MostrarErro(excecao);
        }
    }

    internal static T Selecionado<T>(DataGrid tabela, string mensagem) where T : class
    {
        if (tabela.SelectedItem is T item)
        {
            return item;
        }

        throw new InvalidOperationException(mensagem);
    }

    /// <summary>Botão primário de criação — mesmo estilo do botão primário, com o ícone "+" à esquerda do rótulo.</summary>
    /// <param name="comSinalMais">Falso para ações que não criam um registro (exportar, gerar relatório).</param>
    internal static Button BotaoPrimarioCriacao(string texto, Action acao, bool comSinalMais = true)
    {
        var recursos = Application.Current.Resources;
        var rotulo = new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center };
        var icone = Icone.Criar("plus", 15);
        // Na cor do botão: o estilo implícito de TextBlock pintaria o rótulo com a cor do corpo, ilegível no teal; e desabilitado
        // o botão troca a cor do texto.
        CorDoBotao(rotulo, TextBlock.ForegroundProperty);
        CorDoBotao(icone, System.Windows.Shapes.Shape.StrokeProperty);
        UIElement conteudo = comSinalMais ? UiApoio.Linha(6, icone, rotulo) : rotulo;

        var botao = new Button { Content = conteudo, Style = (Style)recursos["BotaoPrimarioStyle"] };
        // Conteúdo composto (ícone + texto) não vira nome para o leitor de tela sozinho.
        System.Windows.Automation.AutomationProperties.SetName(botao, texto);
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    /// <summary>Cartão ou texto clicável: devolve um botão sem aparência própria em volta dele, que entra na ordem do Tab,
    /// mostra o anel de foco, abre com Enter ou espaço e aparece para o Narrador como botão com o nome do elemento.
    /// Ponha o botão devolvido no lugar do elemento (margem, alinhamento e posição na grade passam para ele).</summary>
    internal static Button Clicavel(FrameworkElement elemento, Action acao)
    {
        var botao = new Button
        {
            Style = (Style)Application.Current.Resources["BotaoCartaoStyle"],
            Margin = elemento.Margin,
            HorizontalAlignment = elemento.HorizontalAlignment,
            VerticalAlignment = elemento.VerticalAlignment
        };
        Grid.SetRow(botao, Grid.GetRow(elemento));
        Grid.SetColumn(botao, Grid.GetColumn(elemento));
        var nome = System.Windows.Automation.AutomationProperties.GetName(elemento);
        System.Windows.Automation.AutomationProperties.SetName(botao, string.IsNullOrEmpty(nome) ? (elemento as TextBlock)?.Text ?? string.Empty : nome);
        elemento.Margin = new Thickness(0);
        elemento.Cursor = null;
        botao.Content = elemento;
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    /// <summary>Estado "carregando" de um botão: troca o conteúdo pelo ícone girando + "Salvando" e desabilita; devolve
    /// o que desfaz isso. Use em ações demoradas que rodam fora da thread da tela.</summary>
    internal static Action MostrarCarregando(Button botao, string texto = "Salvando")
    {
        var antes = (botao.Content, botao.IsEnabled);
        var icone = Icone.Criar("loader-circle", 15);
        var rotulo = new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center };
        CorDoBotao(icone, System.Windows.Shapes.Shape.StrokeProperty);
        CorDoBotao(rotulo, TextBlock.ForegroundProperty);
        var giro = new RotateTransform();
        icone.RenderTransform = giro;
        icone.RenderTransformOrigin = new Point(0.5, 0.5);
        giro.BeginAnimation(RotateTransform.AngleProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        botao.Content = UiApoio.Linha(6, icone, rotulo);
        botao.IsEnabled = false;
        return () =>
        {
            botao.Content = antes.Content;
            botao.IsEnabled = antes.IsEnabled;
        };
    }

    private static void CorDoBotao(FrameworkElement elemento, DependencyProperty propriedade) =>
        elemento.SetBinding(propriedade, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });

    internal static Button BotaoSecundario(string texto, Action acao)
    {
        var botao = new Button { Content = texto, Style = (Style)Application.Current.Resources["BotaoSecundarioStyle"] };
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    /// <summary>Botão destrutivo: texto vermelho sem fundo; "Excluir…" leva o ícone da lixeira.</summary>
    internal static Button BotaoPerigo(string texto, Action acao)
    {
        var botao = new Button { Content = texto, Style = (Style)Application.Current.Resources["BotaoPerigoStyle"] };
        if (texto.StartsWith("Excluir", StringComparison.Ordinal))
        {
            var icone = Icone.Criar("trash-2", 15, (Brush)Application.Current.Resources["StatusVencidoText"]);
            botao.Content = UiApoio.Linha(6, icone, new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center, Foreground = icone.Stroke });
            System.Windows.Automation.AutomationProperties.SetName(botao, texto);
        }

        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    /// <summary>Botão "Mais ▾": guarda as ações pouco usadas num menu em vez de enfileirar botões. Item sem ação = separador.</summary>
    internal static Button BotaoMais(params (string Texto, Action? Acao, bool Habilitado)[] itens)
    {
        var recursos = Application.Current.Resources;
        var botao = new Button
        {
            Content = UiApoio.Linha(6, new TextBlock { Text = "Mais", VerticalAlignment = VerticalAlignment.Center },
                Icone.Criar("chevron-down", 14, (Brush)recursos["Text2"])),
            Style = (Style)recursos["BotaoSecundarioStyle"],
            Padding = new Thickness(12, 0, 12, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, "Mais ações");
        botao.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = botao, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var (texto, acao, habilitado) in itens)
            {
                if (acao is null)
                {
                    menu.Items.Add(new Separator());
                    continue;
                }

                var item = new MenuItem { Header = texto, IsEnabled = habilitado, Icon = IconeDoMenu(texto) };
                item.Click += (_, _) => ExecutarComTratamento(acao);
                menu.Items.Add(item);
            }

            menu.IsOpen = true;
        };
        return botao;
    }

    /// <summary>Ícone dos itens comuns do menu "Mais" (o mesmo verbo sempre com o mesmo ícone); os demais ficam sem.</summary>
    internal static UIElement? IconeDoMenu(string texto)
    {
        var nome = texto switch
        {
            _ when texto.StartsWith("Importar", StringComparison.Ordinal) => "upload",
            _ when texto.StartsWith("Imprimir", StringComparison.Ordinal) => "printer",
            _ when texto.StartsWith("Exportar", StringComparison.Ordinal) => "download",
            _ when texto.StartsWith("Lixeira", StringComparison.Ordinal) => "trash-2",
            _ when texto.StartsWith("Restaurar", StringComparison.Ordinal) => "rotate-ccw",
            _ => null
        };
        return nome is null ? null : Icone.Criar(nome, 15);
    }

    /// <summary>Atalhos de teclado comuns às telas de tabela: Ctrl+N cria, Ctrl+F foca a busca,
    /// F2 edita a seleção, Delete exclui a seleção (sempre com confirmação), Esc limpa a
    /// seleção. Com o foco na caixa de busca, Delete/F2/Esc continuam sendo do campo de texto.</summary>
    internal static void ConfigurarAtalhosTabela(UIElement raiz, DataGrid tabela, TextBox busca, Action criar, Action? editar, Action? destrutivaPrincipal)
    {
        raiz.Focusable = true;
        if (raiz is FrameworkElement elemento)
        {
            elemento.FocusVisualStyle = null;
        }

        raiz.PreviewKeyDown += (_, e) =>
        {
            // Digitando na busca: Delete/F2/Esc pertencem ao campo de texto, não à tabela.
            var digitando = Keyboard.FocusedElement is TextBox;
            if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
            {
                ExecutarComTratamento(criar);
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                busca.Focus();
                busca.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.F2 && !digitando && editar is not null && tabela.SelectedItem is not null)
            {
                ExecutarComTratamento(editar);
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && !digitando && destrutivaPrincipal is not null && tabela.SelectedItem is not null)
            {
                ExecutarComTratamento(destrutivaPrincipal);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !digitando && tabela.SelectedItem is not null)
            {
                tabela.SelectedItem = null;
                e.Handled = true;
            }
        };
    }
}
