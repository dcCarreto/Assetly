using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Repositorio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Lista o que foi excluído — bens (com tudo o que era ligado a eles) e os demais registros (lançamentos, garantias,
/// documentos...) — e permite restaurar ou apagar de vez.</summary>
internal static class LixeiraDialogo
{
    private sealed record Item(DateTimeOffset Em, string Texto, string Descricao, Func<string> Restaurar, Action ApagarDeVez);

    internal static void Mostrar(ContextoAplicacao contexto)
    {
        var recursos = Application.Current.Resources;
        var explicacao = UiApoio.Texto($"O que você exclui fica aqui por {LixeiraBens.DiasRetencao} dias: bens (com garantias, manutenções, documentos e os " +
            "arquivos, fichas e despesas), lançamentos, contas, investimentos, empréstimos, garantias, documentos, convênios... \"Restaurar\" devolve tudo " +
            "como estava.", 12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
        explicacao.TextWrapping = TextWrapping.Wrap;
        explicacao.Margin = new Thickness(0, 0, 0, 12);
        var lista = new ListBox { Style = (Style)recursos["ListaArquivosStyle"], Height = 260 };
        System.Windows.Automation.AutomationProperties.SetName(lista, "Itens da lixeira");

        void Recarregar()
        {
            var bens = contexto.LixeiraBens().Listar().Select(item => new Item(item.ExcluidoEm,
                $"Bem: {item.Descricao}   ·   excluído em {Formatador.DataHora(item.ExcluidoEm.LocalDateTime)}   ·   apagado de vez em {Formatador.Data(LixeiraBens.ExpiraEm(item))}",
                $"\"{item.Descricao}\" e tudo o que era ligado a ele (inclusive os arquivos dos documentos)",
                () =>
                {
                    var resultado = contexto.LixeiraBens().Restaurar(item.Id);
                    return $"\"{item.Descricao}\" voltou com {resultado.Registros} registro(s) ligado(s)." + (resultado.Ignorados > 0
                        ? $"\n{resultado.Ignorados} registro(s) ligados a outro bem que não existe mais ficaram de fora." : string.Empty);
                },
                () => contexto.LixeiraBens().ExcluirDefinitivamente(item.Id)));
            var outros = contexto.ExclusoesRecentes().Listar().Select(item => new Item(item.Em,
                $"{item.Descricao}   ·   excluído em {Formatador.DataHora(item.Em.LocalDateTime)}   ·   apagado de vez em {Formatador.Data(DateOnly.FromDateTime(item.Em.AddDays(ExclusoesRecentes.DiasRetencao).LocalDateTime))}",
                $"\"{item.Descricao}\"",
                () =>
                {
                    contexto.ExclusoesRecentes().Desfazer(item.Lote);
                    return $"\"{item.Descricao}\" voltou como estava.";
                },
                () => contexto.ExclusoesRecentes().ExcluirDefinitivamente(item.Lote)));
            var itens = bens.Concat(outros).OrderByDescending(i => i.Em).Select(i => new ItemValor<Item>(i, i.Texto)).ToList();
            lista.ItemsSource = itens.Count == 0 ? [new ItemValor<Item>(null!, "A lixeira está vazia.")] : itens;
            // Desabilitada, a lista ganhava o fundo branco do sistema (e o aviso cinza sumia nele): só deixa de responder ao mouse.
            lista.IsHitTestVisible = itens.Count > 0;
            if (itens.Count > 0)
            {
                lista.SelectedIndex = 0;
            }
        }

        Item Selecionado() =>
            (lista.SelectedItem as ItemValor<Item>)?.Valor ?? throw new InvalidOperationException("selecione um item da lixeira.");

        var janela = new Window
        {
            Title = "Lixeira",
            Width = 640,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };

        var restaurar = new Button { Content = "Restaurar", Style = (Style)recursos["BotaoPrimarioStyle"], MinWidth = 96 };
        restaurar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() =>
        {
            var mensagem = Selecionado().Restaurar();
            contexto.NotificarAlteracao();
            Recarregar();
            DialogoApoio.MostrarInformacao("Restaurado", mensagem);
        });
        var excluir = AcoesApoio.BotaoPerigo("Excluir de vez", () =>
        {
            var item = Selecionado();
            if (DialogoApoio.MostrarConfirmacao("Excluir de vez", $"{item.Descricao} será apagado para sempre. Deseja continuar?", "Excluir de vez"))
            {
                item.ApagarDeVez();
                Recarregar();
            }
        });
        var fechar = AcoesApoio.BotaoSecundario("Fechar", janela.Close);
        Recarregar();

        var botoes = UiApoio.Linha(8, excluir, fechar, restaurar);
        botoes.HorizontalAlignment = HorizontalAlignment.Right;
        var rodape = new Border
        {
            Background = (Brush)recursos["TableFooterBg"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 12, 16, 12),
            Child = botoes
        };
        DockPanel.SetDock(rodape, Dock.Bottom);
        var raiz = new DockPanel();
        raiz.Children.Add(rodape);
        raiz.Children.Add(new Border { Padding = new Thickness(18, 16, 18, 16), Child = UiApoio.Coluna(0, explicacao, lista) });
        JanelaEscura.PrepararDialogo(janela, "Lixeira", raiz);
        DialogoApoio.ExibirModal(janela);
    }
}
