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

    /// <summary>Botão primário de criação — mesmo estilo do botão primário, com um glifo "+" desenhado à esquerda do rótulo.</summary>
    /// <param name="comSinalMais">Falso para ações que não criam um registro (exportar, gerar relatório).</param>
    internal static Button BotaoPrimarioCriacao(string texto, Action acao, bool comSinalMais = true)
    {
        var recursos = Application.Current.Resources;
        System.Windows.Shapes.Rectangle Traco(double largura, double altura) => new()
        {
            Width = largura,
            Height = altura,
            Fill = (Brush)recursos["ButtonPrimaryText"],
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var glifo = new Grid { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
        glifo.Children.Add(Traco(10, 1.5));
        glifo.Children.Add(Traco(1.5, 10));

        // Cor explícita: o estilo implícito de TextBlock pintaria o rótulo com a cor de texto do corpo, ilegível no teal.
        var rotulo = new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)recursos["ButtonPrimaryText"] };
        UIElement conteudo = comSinalMais ? UiApoio.Linha(7, glifo, rotulo) : rotulo;

        var botao = new Button { Content = conteudo, Style = (Style)recursos["BotaoPrimarioStyle"] };
        // Conteúdo composto (glifo + texto) não vira nome para o leitor de tela sozinho.
        System.Windows.Automation.AutomationProperties.SetName(botao, texto);
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    internal static Button BotaoSecundario(string texto, Action acao)
    {
        var botao = new Button { Content = texto, Style = (Style)Application.Current.Resources["BotaoSecundarioStyle"] };
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    internal static Button BotaoPerigo(string texto, Action acao)
    {
        var botao = new Button { Content = texto, Style = (Style)Application.Current.Resources["BotaoPerigoStyle"] };
        botao.Click += (_, _) => ExecutarComTratamento(acao);
        return botao;
    }

    /// <summary>Botão "Mais ▾": guarda as ações pouco usadas num menu em vez de enfileirar botões. Item sem ação = separador.</summary>
    internal static Button BotaoMais(params (string Texto, Action? Acao, bool Habilitado)[] itens)
    {
        var botao = new Button { Content = "Mais  ▾", Style = (Style)Application.Current.Resources["BotaoSecundarioStyle"] };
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

                var item = new MenuItem { Header = texto, IsEnabled = habilitado };
                item.Click += (_, _) => ExecutarComTratamento(acao);
                menu.Items.Add(item);
            }

            menu.IsOpen = true;
        };
        return botao;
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
