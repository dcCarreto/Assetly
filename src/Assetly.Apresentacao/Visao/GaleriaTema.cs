using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Folha de componentes do Design System, com os estados que dá para mostrar parados (normal, desabilitado, carregando,
/// erro, ativo). O autoteste a salva em componentes.png (--telas); em Debug, "dotnet run -- --tema" a abre numa janela.
/// Usa os mesmos construtores das telas (AcoesApoio, EtiquetaApoio, FaixaResumo, EstadosApoio...), para que a folha
/// mostre o componente real, não uma cópia.
/// </summary>
internal static class GaleriaTema
{
    private static ResourceDictionary Recursos => Application.Current.Resources;

    internal static FrameworkElement Conteudo()
    {
        var raiz = new StackPanel { Margin = new Thickness(32, 28, 32, 32) };
        raiz.Children.Add(LayoutApoio.CabecalhoTela("Componentes", "Os estados de cada componente, como no Design System.", null));
        raiz.Children.Add(Secao("Botões", Botoes()));
        raiz.Children.Add(Secao("Campos", Campos()));
        raiz.Children.Add(Secao("Status", Selos()));
        raiz.Children.Add(Secao("Chips de filtro, abas e interruptor", ChipsAbasInterruptor()));
        raiz.Children.Add(Secao("Linha de indicadores", Indicadores()));
        raiz.Children.Add(Secao("Lista (linha de 56, arquivado a 62%)", Tabela()));
        raiz.Children.Add(Secao("Menu \"Mais\" e toast com Desfazer", MenuEToast()));
        raiz.Children.Add(Secao("Carregando, erro e vazio", Estados()));
        return raiz;
    }

#if DEBUG
    internal static void Mostrar()
    {
        var janela = new Window { Title = "Componentes — Assetly", Width = 1200, Height = 900, MinWidth = 700, MinHeight = 500 };
        JanelaEscura.Decorar(janela, "Componentes — Assetly", new ScrollViewer { Content = Conteudo(), Background = (Brush)Recursos["Ink1"] });
        Application.Current.MainWindow = janela;
        janela.Show();
    }
#endif

    private static FrameworkElement Secao(string titulo, FrameworkElement conteudo)
    {
        var tituloLabel = new TextBlock { Text = titulo, Style = (Style)Recursos["PanelTituloStyle"], Margin = new Thickness(0, 0, 0, 12) };
        return new StackPanel { Margin = new Thickness(0, 12, 0, 16), Children = { tituloLabel, conteudo } };
    }

    private static Border Cartao(UIElement conteudo) =>
        new() { Style = (Style)Recursos["CardStyle"], Child = conteudo, Margin = new Thickness(0, 0, 0, 0) };

    private static FrameworkElement Botoes()
    {
        var desabilitado = AcoesApoio.BotaoPrimarioCriacao("Novo bem", () => { });
        desabilitado.IsEnabled = false;
        var carregando = new Button { Content = "Salvar bem", Style = (Style)Recursos["BotaoPrimarioStyle"], Padding = new Thickness(16, 0, 16, 0) };
        AcoesApoio.MostrarCarregando(carregando);
        var secundarioDesabilitado = AcoesApoio.BotaoSecundario("Marcar em manutenção", () => { });
        secundarioDesabilitado.IsEnabled = false;
        return Cartao(UiApoio.Linha(8,
            AcoesApoio.BotaoPrimarioCriacao("Novo bem", () => { }),
            desabilitado,
            carregando,
            AcoesApoio.BotaoSecundario("Cancelar", () => { }),
            secundarioDesabilitado,
            AcoesApoio.BotaoMais(("Importar…", () => { }, true)),
            AcoesApoio.BotaoPerigo("Excluir…", () => { })));
    }

    private static FrameworkElement Campos()
    {
        var grade = DialogoApoio.GradeFormulario();
        DialogoApoio.AdicionarSecao(grade, 0, "Identificação");
        DialogoApoio.AdicionarCampo(grade, 1, 0, "Nome *", DialogoApoio.CampoTexto("Nome", "Câmera mirrorless"));
        var tipo = DialogoApoio.ComboValores([Dominio.Bem.TipoBem.Eletronico, Dominio.Bem.TipoBem.Movel], Dominio.Bem.TipoBem.Eletronico);
        DialogoApoio.AdicionarCampo(grade, 1, 1, "Tipo *", tipo);
        var preco = DialogoApoio.CampoTexto("Preço (ex.: 1.234,56)", "-350,00", Entrada.Dinheiro);
        DialogoApoio.AdicionarCampo(grade, 2, 0, "Preço pago", preco);
        DialogoApoio.AdicionarCampo(grade, 2, 1, "Data de compra", DialogoApoio.DataPicker(new DateOnly(2023, 12, 5)));
        var desabilitado = DialogoApoio.CampoTexto("Loja onde foi comprado", null);
        desabilitado.IsEnabled = false;
        DialogoApoio.AdicionarCampo(grade, 3, 0, "Loja (desabilitado)", desabilitado);
        DialogoApoio.AdicionarCampo(grade, 3, 1, "Garantia", DialogoApoio.CaixaMarcacao("Registrar a garantia legal de 90 dias", true));
        // Valor negativo num campo sem sinal não confere: perder o foco mostra a borda vermelha e a mensagem embaixo.
        preco.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, preco));
        grade.MaxWidth = 720;
        grade.HorizontalAlignment = HorizontalAlignment.Left;
        return Cartao(grade);
    }

    private static FrameworkElement Selos() => Cartao(UiApoio.Linha(10,
        EtiquetaApoio.CriarEtiqueta("Vencido", "etiqueta-vencida"),
        EtiquetaApoio.CriarEtiqueta("Em 5 dias", "etiqueta-perto-do-vencimento"),
        EtiquetaApoio.CriarEtiqueta("Ativo", "etiqueta-ativo"),
        EtiquetaApoio.CriarEtiqueta("Agendado", "etiqueta-agendada"),
        EtiquetaApoio.CriarEtiqueta("Arquivado", "etiqueta-arquivado")));

    private sealed record LinhaGaleria(string Nome, string Status, string StatusClasse, string Valor, string LinhaClasse);

    private static FrameworkElement ChipsAbasInterruptor()
    {
        var tabela = new DataGrid();
        var filtro = new FiltroTabela<LinhaGaleria>(tabela, l => l.Nome, l => l.Nome,
        [
            new("Todos", _ => true),
            new("Ativos", l => l.StatusClasse == "etiqueta-ativo"),
            new("Vencidos", l => l.StatusClasse == "etiqueta-vencida", Alerta: true)
        ]);
        filtro.AtualizarDados(LinhasDemo());

        var abas = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (titulo, vencidos) in new[] { ("Bens", 0), ("Garantias", 1), ("Documentos", 0) })
        {
            var rotulo = UiApoio.Linha(6, new TextBlock { Text = titulo, VerticalAlignment = VerticalAlignment.Center });
            if (vencidos > 0)
            {
                rotulo.Children.Add(new Border
                {
                    Background = (Brush)Recursos["StatusVencidoTab"],
                    CornerRadius = (CornerRadius)Recursos["RadiusBadge"],
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = vencidos.ToString(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)Recursos["StatusVencidoText"], Padding = new Thickness(5, 1, 5, 1) }
                });
            }

            abas.Children.Add(new ToggleButton { Style = (Style)Recursos["AbaStyle"], Content = rotulo, IsChecked = titulo == "Bens" });
        }

        var faixaAbas = new Border { BorderBrush = (Brush)Recursos["Line"], BorderThickness = new Thickness(0, 0, 0, 1), Child = abas, Margin = new Thickness(0, 20, 0, 20) };
        var interruptores = UiApoio.Linha(16,
            new ToggleButton { Style = (Style)Recursos["InterruptorStyle"], IsChecked = true },
            new ToggleButton { Style = (Style)Recursos["InterruptorStyle"], IsChecked = false });
        return Cartao(new StackPanel { Children = { filtro.Barra, faixaAbas, interruptores } });
    }

    private static FrameworkElement Indicadores()
    {
        var faixa = new FaixaResumo();
        faixa.Mostrar(
            new Indicador("Em uso", "10"),
            new Indicador("Pagos", "R$ 725.740,00"),
            new Indicador("Valem hoje", "R$ 693.236,00", Dica: "Estimativa pela depreciação de cada tipo de bem."),
            new Indicador("Sem nota fiscal", "3", Status: "StatusAviso"));
        faixa.Raiz.Margin = new Thickness(-12, 0, 0, 0);
        return faixa.Raiz;
    }

    private static List<LinhaGaleria> LinhasDemo() =>
    [
        new("Notebook de trabalho", "Ativo", "etiqueta-ativo", "R$ 5.200,00", "linha-ok"),
        new("Geladeira cozinha", "Em manutenção", "etiqueta-em-manutencao", "R$ 3.600,00", "linha-informativa"),
        new("Seguro residencial", "Vencido", "etiqueta-vencida", "R$ 1.180,00", "linha-perigo"),
        new("Impressora multifuncional", "Descartado", "etiqueta-descartado", "R$ 980,00", "linha-arquivada"),
        new("Furadeira de impacto", "Arquivado", "etiqueta-arquivado", "R$ 420,00", "linha-arquivada")
    ];

    private static FrameworkElement Tabela()
    {
        var tabela = new DataGrid();
        TabelaApoio.AplicarEstiloBase(tabela);
        tabela.Columns.Add(TabelaApoio.ColunaTexto("Bem", nameof(LinhaGaleria.Nome), new DataGridLength(1, DataGridLengthUnitType.Star)));
        tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(LinhaGaleria.Status), nameof(LinhaGaleria.StatusClasse), new DataGridLength(170)));
        tabela.Columns.Add(TabelaApoio.ColunaNumero("Vale hoje", nameof(LinhaGaleria.Valor), new DataGridLength(160)));
        TabelaApoio.ConfigurarLinhas<LinhaGaleria>(tabela, l => l.LinhaClasse);
        tabela.ItemsSource = LinhasDemo();
        return new Border { Style = (Style)Recursos["CardPanelStyle"], Child = UiApoio.RecortarCantos(tabela, 11) };
    }

    private static FrameworkElement MenuEToast()
    {
        // O menu de verdade abre num popup, que não aparece numa captura: aqui os mesmos itens num quadro com o visual do menu.
        var itens = new StackPanel();
        foreach (var texto in new[] { "Importar…", "Imprimir inventário", "Exportar CSV", "", "Lixeira…" })
        {
            itens.Children.Add(texto.Length == 0
                ? new Separator()
                : new MenuItem { Header = texto, Icon = AcoesApoio.IconeDoMenu(texto) });
        }

        var menu = new Border
        {
            Width = 220,
            Background = (Brush)Recursos["Ink4"],
            BorderBrush = (Brush)Recursos["LineStrong"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(4),
            Effect = (System.Windows.Media.Effects.Effect)Recursos["ElevacaoMenu"],
            VerticalAlignment = VerticalAlignment.Top,
            Child = itens
        };
        var toast = EstadosApoio.Toast(new TextBlock { Text = "Bem movido para a lixeira" }, () => { });
        toast.Width = 420;
        toast.VerticalAlignment = VerticalAlignment.Top;
        toast.Margin = new Thickness(32, 0, 0, 0);
        return UiApoio.Linha(0, menu, toast);
    }

    private static FrameworkElement Estados()
    {
        var grade = new UniformGrid { Columns = 3 };
        var erro = EstadosApoio.BlocoErro("Não foi possível ler a nota fiscal.", "A foto está sem foco.", "Tentar outra", () => { });
        var vazio = EstadosApoio.EstadoVazio("shield-check", "Nenhuma garantia ainda", out _, "Nova garantia", () => { });
        foreach (var (elemento, margem) in new (FrameworkElement, Thickness)[]
                 {
                     (EstadosApoio.Esqueleto(), new Thickness(0, 0, 10, 0)),
                     (erro, new Thickness(10, 0, 10, 0)),
                     (vazio, new Thickness(10, 0, 0, 0))
                 })
        {
            elemento.VerticalAlignment = VerticalAlignment.Top;
            grade.Children.Add(new Border { Margin = margem, Child = Cartao(elemento) });
        }

        return grade;
    }
}
