using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Dominio.Bem;

namespace Assetly.Apresentacao.Visao;

/// <summary>Diálogos (formulário, alerta, confirmação) e construtores de campo compartilhados por
/// todos os módulos com criação/edição. Extraído da antiga TelaPrincipal.Dialogos.cs na modularização.</summary>
internal static class DialogoApoio
{
    /// <summary>Ponto de interceptação para testes de interface: quando definido, recebe a janela do
    /// diálogo em vez de exibi-la (permite renderizar formulários fora da tela). Nulo no uso normal.</summary>
    internal static Action<Window>? InterceptarDialogo { get; set; }

    /// <summary>Janela principal já visível, ou nulo (ex.: autoteste sem janela) — nunca o próprio diálogo, que o WPF
    /// registraria como janela principal se ela ainda não existisse.</summary>
    /// <summary>Centralizado na janela principal; sem ela visível (PIN ao abrir, programa na bandeja), no meio da tela.</summary>
    internal static WindowStartupLocation Posicao() => DonoDialogo() is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;

    internal static Window? DonoDialogo() => Application.Current.MainWindow is { IsVisible: true } principal ? principal : null;

    internal static void ExibirModal(Window janela)
    {
        if (InterceptarDialogo is not null)
        {
            InterceptarDialogo(janela);
            return;
        }

        janela.ShowDialog();
    }

    internal static bool MostrarFormulario(string titulo, FrameworkElement conteudo, Action executarComando, double largura = 600, string textoSalvar = "Salvar")
    {
        var salvou = false;
        var janela = new Window
        {
            Title = titulo,
            Width = largura,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = Posicao(),
            Owner = DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };

        // IsDefault: Enter salva o formulário (exceto dentro de áreas de texto multilinha, que aceitam Enter).
        var salvar = new Button { Content = textoSalvar, Style = (Style)Application.Current.Resources["BotaoPrimarioStyle"], Padding = new Thickness(16, 0, 16, 0), IsDefault = true };
        var cancelar = new Button { Content = "Cancelar", Style = (Style)Application.Current.Resources["BotaoSecundarioStyle"], Padding = new Thickness(14, 0, 14, 0) };
        var raizRodape = RodapeFormulario(out var aviso, cancelar, salvar);
        // "1 campo para corrigir" no rodapé, recontado sempre que um campo perde o foco (é quando ele confere o valor).
        conteudo.AddHandler(UIElement.LostFocusEvent, new RoutedEventHandler((_, _) =>
        {
            var errados = Descendentes(conteudo).Count(EntradaCampo.GetComErro);
            aviso.Text = errados switch { 0 => string.Empty, 1 => "1 campo para corrigir", _ => $"{errados} campos para corrigir" };
        }));
        DockPanel.SetDock(raizRodape, Dock.Bottom);

        // Formulários longos (fichas de veículo e imóvel) rolam em vez de passar da altura da tela.
        var corpo = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(320, SystemParameters.WorkArea.Height - 190),
            Content = new Border { Padding = new Thickness(28, 20, 28, 24), Child = conteudo }
        };

        var raizConteudo = new DockPanel();
        raizConteudo.Children.Add(raizRodape);
        raizConteudo.Children.Add(corpo);

        salvar.Click += (_, _) =>
        {
            try
            {
                executarComando();
                salvou = true;
                janela.Close();
            }
            catch (OperationCanceledException)
            {
                // O usuário desistiu numa confirmação do próprio salvar: o formulário continua aberto para corrigir.
            }
            catch (Exception excecao) when (excecao is not OutOfMemoryException and not StackOverflowException)
            {
                MostrarErro(excecao);
            }
        };
        cancelar.Click += (_, _) => janela.Close();
        // Esc, Cancelar e o X perguntam antes de jogar fora o que foi digitado (só depois que o formulário apareceu: o
        // preenchimento inicial não conta).
        var alterado = false;
        janela.ContentRendered += (_, _) =>
        {
            void Marcar(object? _, RoutedEventArgs __) => alterado = true;
            conteudo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Marcar));
            conteudo.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler(Marcar));
            conteudo.AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(Marcar));
            conteudo.AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, new RoutedEventHandler(Marcar));
        };
        janela.Closing += (_, e) => e.Cancel = !salvou && alterado
            && !MostrarConfirmacao("Descartar alterações?", "O que você digitou neste formulário ainda não foi salvo e será perdido.", "Descartar");
        janela.Loaded += (_, _) => FocarPrimeiroCampo(conteudo);

        JanelaEscura.PrepararDialogo(janela, titulo, raizConteudo);
        ExibirModal(janela);
        return salvou;
    }

    /// <summary>Coloca o cursor no primeiro campo editável do formulário, para que o usuário já possa digitar.</summary>
    private static void FocarPrimeiroCampo(DependencyObject raiz)
    {
        var campo = PrimeiroCampoEditavel(raiz);
        if (campo is null)
        {
            return;
        }

        campo.Focus();
        if (campo is TextBox texto)
        {
            texto.SelectAll();
        }
    }

    private static Control? PrimeiroCampoEditavel(DependencyObject origem)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(origem); i++)
        {
            var filho = VisualTreeHelper.GetChild(origem, i);
            if (filho is TextBox { IsReadOnly: false, IsEnabled: true } or PasswordBox { IsEnabled: true } or ComboBox { IsEnabled: true } or DatePicker { IsEnabled: true })
            {
                return (Control)filho;
            }

            if (filho is not DatePicker && PrimeiroCampoEditavel(filho) is { } encontrado)
            {
                return encontrado;
            }
        }

        return null;
    }

    /// <summary>Rodapé padrão de diálogo de formulário: à esquerda, o aviso de campos para corrigir (vazio quando está tudo certo);
    /// ações à direita (Salvar sempre a mais à direita).</summary>
    internal static Border RodapeFormulario(out TextBlock aviso, params Button[] botoesNaOrdem)
    {
        var nota = UiApoio.Texto(string.Empty, 12, FontWeights.Normal, (Brush)Application.Current.Resources["StatusVencidoText"]);
        nota.VerticalAlignment = VerticalAlignment.Center;
        aviso = nota;

        var botoes = UiApoio.Linha(8, botoesNaOrdem.Cast<UIElement>().ToArray());

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(nota, 0);
        Grid.SetColumn(botoes, 1);
        grade.Children.Add(nota);
        grade.Children.Add(botoes);

        return new Border
        {
            Background = (Brush)Application.Current.Resources["FieldBg"],
            BorderBrush = (Brush)Application.Current.Resources["Line"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(20, 14, 20, 14),
            Child = grade
        };
    }

    /// <summary>Faixa tracejada no topo do formulário com o atalho de importação ("Tem a nota fiscal? Comece por ela.",
    /// boleto, extrato, planilha da B3): ícone teal, título, explicação e o botão à direita.</summary>
    internal static FrameworkElement FaixaImportacao(string icone, string titulo, FrameworkElement explicacao, Button acao)
    {
        var recursos = Application.Current.Resources;
        var simbolo = Icone.Criar(icone, 22, (Brush)recursos["Teal"]);
        simbolo.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(simbolo, Dock.Left);
        acao.Margin = new Thickness(14, 0, 0, 0);
        acao.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(acao, Dock.Right);
        var conteudo = new DockPanel { Margin = new Thickness(16, 14, 16, 14), LastChildFill = true };
        conteudo.Children.Add(simbolo);
        conteudo.Children.Add(acao);
        conteudo.Children.Add(UiApoio.Coluna(2, UiApoio.Texto(titulo, 14, FontWeights.Medium, (Brush)recursos["Text1"]), explicacao));
        // Border do WPF não tem traço tracejado: o retângulo atrás faz a moldura (como no estado vazio).
        var moldura = new System.Windows.Shapes.Rectangle
        {
            Fill = (Brush)recursos["FieldBg"],
            Stroke = (Brush)recursos["LineHover"],
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            RadiusX = 10,
            RadiusY = 10,
            SnapsToDevicePixels = true
        };
        return new Grid { Children = { moldura, conteudo } };
    }

    /// <summary>Formulário que começa pelo atalho de importação: a faixa em cima, os campos embaixo.</summary>
    internal static FrameworkElement ComFaixaImportacao(FrameworkElement faixa, FrameworkElement campos)
    {
        faixa.Margin = new Thickness(0, 0, 0, 24);
        return new StackPanel { Children = { faixa, campos } };
    }

    /// <summary>Explicação da faixa de importação: 12 px, Text2, quebrando linha.</summary>
    internal static TextBlock ExplicacaoImportacao(string texto)
    {
        var bloco = UiApoio.Texto(texto, 12, FontWeights.Normal, (Brush)Application.Current.Resources["Text2"]);
        bloco.TextWrapping = TextWrapping.Wrap;
        return bloco;
    }

    private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        foreach (var filho in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
        {
            yield return filho;
            foreach (var neto in Descendentes(filho))
            {
                yield return neto;
            }
        }
    }

    /// <summary>Lista de bens para vincular um registro. Num cadastro novo, bens descartados ou
    /// arquivados ficam de fora (não faz sentido registrar garantia nova para um item que não existe
    /// mais); na edição, o bem já vinculado sempre aparece.</summary>
    internal static ComboBox ComboBens(ContextoAplicacao contexto, Bem? selecionado)
    {
        var itens = contexto.ListarBens().Executar()
            .Where(b => (selecionado is not null && b.Id.Equals(selecionado.Id)) || b.Status is StatusBem.Ativo or StatusBem.EmManutencao)
            .Select(b => new ItemBem(b))
            .ToList();
        if (itens.Count == 0)
        {
            throw new InvalidOperationException("nenhum bem ativo cadastrado. Cadastre primeiro um bem no módulo Bens (para convênios e gastos de saúde, use o tipo \"Pessoa (titular)\").");
        }

        var combo = new ComboBox { Style = (Style)Application.Current.Resources["ComboDialogoStyle"], ItemsSource = itens, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (selecionado is not null)
        {
            combo.SelectedItem = itens.FirstOrDefault(i => i.Bem.Id.Equals(selecionado.Id)) ?? itens.FirstOrDefault();
        }
        else if (itens.Count == 1)
        {
            combo.SelectedItem = itens[0];
        }

        return combo;
    }

    internal static Bem ExigirBemSelecionado(ComboBox combo) =>
        combo.SelectedItem is ItemBem item ? item.Bem : throw new ArgumentException("selecione um bem");

    internal static ComboBox Combo<TEnum>(TEnum selecionado) where TEnum : struct, Enum
    {
        var itens = Enum.GetValues<TEnum>().Select(v => new ItemEnum<TEnum>(v, Formatador.TextoEnum(v))).ToList();
        return new ComboBox
        {
            Style = (Style)Application.Current.Resources["ComboDialogoStyle"],
            ItemsSource = itens,
            SelectedItem = itens.First(i => EqualityComparer<TEnum>.Default.Equals(i.Valor, selecionado)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    /// <summary>Combo só com alguns valores do enum (ex.: tipos de despesa de veículo).</summary>
    internal static ComboBox ComboValores<TEnum>(IEnumerable<TEnum> valores, TEnum selecionado) where TEnum : struct, Enum
    {
        var itens = valores.Select(v => new ItemEnum<TEnum>(v, Formatador.TextoEnum(v))).ToList();
        return new ComboBox
        {
            Style = (Style)Application.Current.Resources["ComboDialogoStyle"],
            ItemsSource = itens,
            SelectedItem = itens.FirstOrDefault(i => EqualityComparer<TEnum>.Default.Equals(i.Valor, selecionado)) ?? itens.First(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private static readonly (string Codigo, string Nome)[] Moedas =
    [
        ("BRL", "real"), ("USD", "dólar americano"), ("EUR", "euro"), ("GBP", "libra esterlina"), ("ARS", "peso argentino"),
        ("CLP", "peso chileno"), ("UYU", "peso uruguaio"), ("PYG", "guarani"), ("CAD", "dólar canadense"), ("JPY", "iene"), ("CHF", "franco suíço")
    ];

    /// <summary>Moeda escolhida numa lista (antes era texto livre, e nada impedia "reais" ou "R$"). Um código já salvo que
    /// não está na lista continua aparecendo.</summary>
    internal static ComboBox ComboMoeda(string? atual)
    {
        var itens = Moedas.Select(m => new ItemValor<string>(m.Codigo, $"{m.Codigo} — {m.Nome}")).ToList();
        if (!string.IsNullOrWhiteSpace(atual) && itens.All(i => i.Valor != atual))
        {
            itens.Add(new ItemValor<string>(atual, atual));
        }

        return ApoioFichas.ComboItens(itens, codigo => codigo == (string.IsNullOrWhiteSpace(atual) ? "BRL" : atual));
    }

    internal static string MoedaEscolhida(ComboBox combo) => ApoioFichas.ValorItem<string>(combo, "escolha a moeda");

    internal static void EscolherMoeda(ComboBox combo, string codigo) =>
        combo.SelectedItem = combo.Items.OfType<ItemValor<string>>().FirstOrDefault(i => i.Valor == codigo) ?? combo.SelectedItem;

    internal static CheckBox CaixaMarcacao(string texto, bool marcada) => new()
    {
        Style = (Style)Application.Current.Resources["CheckBoxStyle"],
        Content = texto,
        IsChecked = marcada,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 8, 0, 0)
    };

    /// <summary>Título de seção dentro de um formulário em grade (ocupa a linha inteira); <paramref name="detalhe"/> vai ao lado,
    /// em texto apagado ("opcional · …"). <paramref name="primeira"/> tira a linha de cima quando há algo antes que não é seção.</summary>
    internal static void AdicionarSecao(Grid grade, int linha, string titulo, string? detalhe = null, bool primeira = false)
    {
        while (grade.RowDefinitions.Count <= linha)
        {
            grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        // Seção do modal: título 13/600 em texto intermediário; da segunda em diante, uma linha em cima separa da anterior.
        var texto = new TextBlock { Text = titulo, Style = (Style)Application.Current.Resources["SecaoModalTituloStyle"] };
        if (detalhe is not null)
        {
            texto.Inlines.Add(new System.Windows.Documents.Run("  " + detalhe)
            {
                FontWeight = FontWeights.Normal,
                FontSize = (double)Application.Current.Resources["FontSizeCaption"],
                Foreground = (Brush)Application.Current.Resources["Text3"]
            });
        }

        var separa = linha != 0 && !primeira;
        var separador = new Border
        {
            BorderBrush = (Brush)Application.Current.Resources["Line"],
            BorderThickness = new Thickness(0, separa ? 1 : 0, 0, 0),
            Padding = new Thickness(0, separa ? 20 : 0, 0, 0),
            Margin = new Thickness(0, separa ? 24 : 0, 0, 0),
            Child = texto
        };
        Grid.SetRow(separador, linha);
        Grid.SetColumnSpan(separador, 2);
        grade.Children.Add(separador);
    }

    internal static int? InteiroOpcional(string? texto, string campo)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var digitos = texto.Trim().Replace(".", string.Empty).Replace(" ", string.Empty).Replace("km", string.Empty, StringComparison.OrdinalIgnoreCase);
        return int.TryParse(digitos, NumberStyles.Integer, CultureInfo.InvariantCulture, out var valor)
            ? valor
            : throw new ArgumentException($"{campo}: informe um número inteiro (ex.: 52.300).");
    }

    internal static string TextoInteiro(int? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    internal static TEnum ValorEnum<TEnum>(ComboBox combo) where TEnum : struct, Enum =>
        ((ItemEnum<TEnum>)combo.SelectedItem!).Valor;

    /// <summary>Campo de texto com a dica escrita dentro enquanto está vazio (dica longa vai para a linha embaixo, ver
    /// AdicionarCampo) e, conforme <paramref name="entrada"/>, só aceitando os caracteres daquele formato.</summary>
    internal static TextBox CampoTexto(string prompt, string? valor, Entrada entrada = Entrada.Texto)
    {
        var campo = new TextBox
        {
            Text = valor ?? string.Empty,
            Style = (Style)Application.Current.Resources["CampoTextoDialogoStyle"],
            Tag = prompt,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        EntradaCampo.Aplicar(campo, entrada);
        return campo;
    }

    internal static TextBox AreaTexto(string? valor) => new()
    {
        Text = valor ?? string.Empty,
        Style = (Style)Application.Current.Resources["AreaTextoStyle"],
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    internal static DatePicker DataPicker(DateOnly? valor)
    {
        var seletor = new DatePicker
        {
            Style = (Style)Application.Current.Resources["DatePickerDialogoStyle"],
            SelectedDate = valor?.ToDateTime(TimeOnly.MinValue),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        EntradaCampo.AplicarData(seletor);
        return seletor;
    }

    internal static DateOnly? ValorData(DatePicker campo)
    {
        if (EntradaCampo.DataInvalida(campo) is { } texto)
        {
            throw new ArgumentException($"a data \"{texto}\" não existe — confira o dia, o mês e o ano.");
        }

        // "01/12/202" vira o ano 202: nada no Assetly é de antes de 1900 nem passa de 2100.
        return campo.SelectedDate is not { } data ? null
            : data.Year is < 1900 or > 2100 ? throw new ArgumentException($"confira o ano da data {data:dd/MM/yyyy} (de 1900 a 2100).")
            : DateOnly.FromDateTime(data);
    }

    internal static DateOnly DataObrigatoria(DatePicker campo, string nome) =>
        ValorData(campo) ?? throw new ArgumentException($"data de {nome} é obrigatória");

    /// <summary>Grade de 2 colunas iguais para os campos do formulário — campos longos (Nome, Observações,
    /// Descrição, Mensagem) ocupam as 2 colunas.</summary>
    internal static Grid GradeFormulario()
    {
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        return grade;
    }

    internal static void AdicionarCampo(Grid grade, int linha, int coluna, string rotulo, FrameworkElement campo, bool ocupaLinhaToda = false)
    {
        while (grade.RowDefinitions.Count <= linha)
        {
            grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        // Nome acessível = rótulo visível (sem o "*"), para leitores de tela e automação de interface.
        var nomeAcessivel = rotulo.TrimEnd('*', ' ');
        var rotuloLabel = new TextBlock
        {
            Text = nomeAcessivel,
            Style = (Style)Application.Current.Resources["RotuloFormularioStyle"],
            Margin = new Thickness(0, 0, 0, 6)
        };
        if (rotulo.EndsWith('*'))
        {
            // "Nome obrigatório", com "obrigatório" em Texto 3, no lugar do asterisco.
            rotuloLabel.Inlines.Add(new System.Windows.Documents.Run(" obrigatório") { Foreground = (Brush)Application.Current.Resources["Text3"] });
        }

        campo.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (campo is Control)
        {
            System.Windows.Automation.AutomationProperties.SetName(campo, nomeAcessivel);
        }
        else if (campo is Panel painel)
        {
            foreach (var controle in painel.Children.OfType<TextBox>())
            {
                System.Windows.Automation.AutomationProperties.SetName(controle, nomeAcessivel);
            }
        }

        var bloco = UiApoio.Coluna(0, rotuloLabel, campo);
        var ajuda = LinhaAjuda(campo, nomeAcessivel);
        bloco.Children.Add(ajuda);
        if ((campo as TextBox ?? (campo as Panel)?.Children.OfType<TextBox>().FirstOrDefault()) is { } caixa)
        {
            EntradaCampo.RegistrarAjuda(caixa, ajuda);
        }

        var topo = linha == 0 ? 0 : 14;
        bloco.Margin = new Thickness(coluna == 1 && !ocupaLinhaToda ? 16 : 0, topo, 0, 0);

        Grid.SetRow(bloco, linha);
        if (ocupaLinhaToda)
        {
            Grid.SetColumn(bloco, 0);
            Grid.SetColumnSpan(bloco, 2);
        }
        else
        {
            Grid.SetColumn(bloco, coluna);
        }

        grade.Children.Add(bloco);
    }

    /// <summary>Dica que mora no campo maior que cabe dentro dele (ou explicação que antes ficava num ToolTip): vai para uma
    /// linha discreta embaixo, sempre visível. A mesma linha mostra o aviso quando o valor digitado não confere.</summary>
    private const int DicaMaximaDentroDoCampo = 34;

    private static TextBlock LinhaAjuda(FrameworkElement campo, string rotulo)
    {
        var textos = new List<string>();
        if (campo is TextBox { Tag: string dica } caixa)
        {
            // "Placa (ABC-1234 ou ABC1D23)" embaixo do rótulo "Placa": fica só o que está entre parênteses.
            if (dica.StartsWith(rotulo + " (", StringComparison.OrdinalIgnoreCase) && dica.EndsWith(')'))
            {
                var resto = dica[(rotulo.Length + 2)..^1];
                dica = char.ToUpper(resto[0], CultureInfo.CurrentCulture) + resto[1..];
                caixa.Tag = dica;
            }

            if (string.Equals(dica.Trim(), rotulo, StringComparison.OrdinalIgnoreCase))
            {
                caixa.Tag = null; // repetir o rótulo dentro do campo só polui
            }
            else if (dica.Length > DicaMaximaDentroDoCampo)
            {
                caixa.Tag = null;
                textos.Add(dica);
            }
        }

        // ToolTip de campo some: a explicação fica escrita embaixo.
        IEnumerable<FrameworkElement> elementos = campo is Panel painel ? painel.Children.OfType<CheckBox>().Prepend(campo) : [campo];
        foreach (var elemento in elementos)
        {
            if (elemento.ToolTip is string explicacao)
            {
                textos.Add(explicacao);
                elemento.ToolTip = null;
            }
        }

        var texto = string.Join(" ", textos);
        return new TextBlock
        {
            Text = texto,
            FontSize = (double)Application.Current.Resources["FontSizeCaption"],
            Foreground = (Brush)Application.Current.Resources["Text2"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = texto.Length == 0 ? Visibility.Collapsed : Visibility.Visible
        };
    }

    internal static string DiretorioInicial(string? caminhoAtual)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(caminhoAtual))
            {
                var caminho = Path.GetFullPath(caminhoAtual.Trim());
                if (Directory.Exists(caminho))
                {
                    return caminho;
                }

                var pai = Path.GetDirectoryName(caminho);
                if (!string.IsNullOrEmpty(pai) && Directory.Exists(pai))
                {
                    return pai;
                }
            }
        }
        catch (Exception excecao) when (excecao is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Texto digitado que não é um caminho válido: cai na pasta padrão abaixo.
        }

        var documentos = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Directory.Exists(documentos) ? documentos : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    internal static void MostrarErro(Exception excecao)
    {
        MostrarAlerta("Erro", $"Não foi possível concluir a ação.\n\n{MensagemErro(excecao)}");
    }

    internal static string MensagemErro(Exception excecao)
    {
        var mensagem = !string.IsNullOrWhiteSpace(excecao.Message) ? excecao.Message
            : excecao.InnerException is { Message.Length: > 0 } causa ? causa.Message
            : "Ocorreu um erro inesperado. Verifique os dados informados e tente novamente.";
        // As regras do domínio escrevem em minúscula (para compor frases) e o .NET acrescenta " (Parameter 'x')".
        if (excecao is ArgumentException { ParamName: { } parametro })
        {
            mensagem = mensagem.Replace($" (Parameter '{parametro}')", string.Empty, StringComparison.Ordinal);
        }

        return mensagem.Length > 0 ? char.ToUpper(mensagem[0], System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + mensagem[1..] : mensagem;
    }

    internal static void MostrarInformacao(string titulo, string mensagem) => MostrarAlerta(titulo, mensagem);

    internal static void MostrarAlerta(string titulo, string mensagem)
    {
        var texto = new TextBlock
        {
            Text = mensagem,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextBody"],
            Margin = new Thickness(16)
        };

        // Enter fecha o aviso, como Esc.
        var fechar = new Button { Content = "Fechar", Style = (Style)Application.Current.Resources["BotaoPrimarioStyle"], MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16), IsDefault = true };

        var janela = new Window
        {
            Title = titulo,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = Posicao(),
            Owner = DonoDialogo(),
            ResizeMode = ResizeMode.NoResize,
            MinWidth = 380,
            MaxWidth = 520
        };
        fechar.Click += (_, _) => janela.Close();

        DockPanel.SetDock(fechar, Dock.Bottom);
        var raizConteudo = new DockPanel();
        raizConteudo.Children.Add(fechar);
        raizConteudo.Children.Add(texto);

        JanelaEscura.PrepararDialogo(janela, titulo, raizConteudo);
        ExibirModal(janela);
    }

    /// <summary>Diálogo de confirmação Sim/Não usado antes de ações destrutivas (descartar, arquivar, cancelar).</summary>
    /// <param name="destrutiva">Falso para confirmar algo que não apaga nem substitui nada (botão na cor principal, não em vermelho).</param>
    internal static bool MostrarConfirmacao(string titulo, string mensagem, string textoConfirmar, bool destrutiva = true)
    {
        var confirmou = false;
        var texto = new TextBlock
        {
            Text = mensagem,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextBody"],
            Margin = new Thickness(16)
        };

        var janela = new Window
        {
            Title = titulo,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = Posicao(),
            Owner = DonoDialogo(),
            ResizeMode = ResizeMode.NoResize,
            MinWidth = 380,
            MaxWidth = 480
        };

        var confirmar = new Button
        {
            Content = textoConfirmar,
            Style = (Style)Application.Current.Resources[destrutiva ? "BotaoPerigoStyle" : "BotaoPrimarioStyle"],
            MinWidth = 96,
            Margin = new Thickness(8, 0, 0, 0),
            // Enter confirma só o que não apaga nada; no destrutivo, só o clique ou o Tab até o botão.
            IsDefault = !destrutiva
        };
        var cancelar = new Button { Content = "Cancelar", Style = (Style)Application.Current.Resources["BotaoSecundarioStyle"], MinWidth = 96 };
        confirmar.Click += (_, _) => { confirmou = true; janela.Close(); };
        cancelar.Click += (_, _) => janela.Close();

        var botoes = UiApoio.Linha(8, cancelar, confirmar);
        botoes.HorizontalAlignment = HorizontalAlignment.Right;
        var barraBotoes = new Border
        {
            Background = (Brush)Application.Current.Resources["TableFooterBg"],
            BorderBrush = (Brush)Application.Current.Resources["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 12, 16, 12),
            Child = botoes
        };
        DockPanel.SetDock(barraBotoes, Dock.Bottom);

        var raizConteudo = new DockPanel();
        raizConteudo.Children.Add(barraBotoes);
        raizConteudo.Children.Add(texto);

        JanelaEscura.PrepararDialogo(janela, titulo, raizConteudo);
        ExibirModal(janela);
        return confirmou;
    }

    /// <summary>Diálogo com várias opções (ex.: conflito de sincronização). Devolve o índice escolhido, ou -1 se fechado.
    /// A primeira opção é a recomendada (botão primário, mais à direita).</summary>
    internal static int MostrarEscolha(string titulo, string mensagem, params string[] opcoes)
    {
        var escolhida = -1;
        var texto = new TextBlock { Text = mensagem, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["TextBody"], Margin = new Thickness(16) };
        var janela = new Window
        {
            Title = titulo,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = Posicao(),
            Owner = DonoDialogo(),
            ResizeMode = ResizeMode.NoResize,
            MinWidth = 420,
            MaxWidth = 560
        };

        var botoes = new List<UIElement>();
        for (var i = opcoes.Length - 1; i >= 0; i--)
        {
            var indice = i;
            var botao = new Button
            {
                Content = opcoes[i],
                Style = (Style)Application.Current.Resources[i == 0 ? "BotaoPrimarioStyle" : "BotaoSecundarioStyle"],
                MinWidth = 96,
                Padding = new Thickness(12, 0, 12, 0)
            };
            botao.Click += (_, _) => { escolhida = indice; janela.Close(); };
            botoes.Add(botao);
        }

        var linha = UiApoio.Linha(8, botoes.ToArray());
        linha.HorizontalAlignment = HorizontalAlignment.Right;
        var barraBotoes = new Border
        {
            Background = (Brush)Application.Current.Resources["TableFooterBg"],
            BorderBrush = (Brush)Application.Current.Resources["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 12, 16, 12),
            Child = linha
        };
        DockPanel.SetDock(barraBotoes, Dock.Bottom);
        var raiz = new DockPanel();
        raiz.Children.Add(barraBotoes);
        raiz.Children.Add(texto);
        JanelaEscura.PrepararDialogo(janela, titulo, raiz);
        ExibirModal(janela);
        return escolhida;
    }

    internal static PasswordBox CampoSenha() => new() { Style = (Style)Application.Current.Resources["CampoSenhaStyle"] };

    /// <summary>Pede uma senha (ex.: abrir um backup protegido). Devolve nulo se o usuário cancelar.</summary>
    internal static string? PedirSenha(string titulo, string explicacao)
    {
        var senha = CampoSenha();
        var texto = UiApoio.Texto(explicacao, 12, FontWeights.Normal, (Brush)Application.Current.Resources["TextSecondary"]);
        texto.TextWrapping = TextWrapping.Wrap;
        var grade = GradeFormulario();
        Grid.SetColumnSpan(texto, 2);
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.Children.Add(texto);
        AdicionarCampo(grade, 1, 0, "Senha", senha, ocupaLinhaToda: true);
        string? resultado = null;
        var ok = MostrarFormulario(titulo, grade, () =>
        {
            if (senha.Password.Length == 0)
            {
                throw new ArgumentException("digite a senha.");
            }

            resultado = senha.Password;
        }, largura: 480);
        return ok ? resultado : null;
    }

    /// <summary>Seletor de arquivo de backup do Assetly (.assetly).</summary>
    internal static string? SelecionarArquivoBackup(string? pastaInicial)
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Selecione o arquivo de backup do Assetly",
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = DiretorioInicial(pastaInicial),
            Filter = "Backup do Assetly (*.assetly)|*.assetly|Todos os arquivos|*.*"
        };
        return dialogo.ShowDialog(Application.Current.MainWindow) == true ? dialogo.FileName : null;
    }

    internal static decimal? DecimalOpcional(string? valor) => Aplicacao.Dados.ValorMonetario.InterpretarOpcional(valor);

    /// <summary>Valor monetário para exibir num campo de edição, no formato brasileiro ("1234,56").</summary>
    internal static string TextoValor(decimal? valor) =>
        valor?.ToString("#,##0.00", CultureInfo.GetCultureInfo("pt-BR")) ?? string.Empty;

    /// <summary>Seletor de arquivo nativo do Windows — navegação por unidades, rede, busca e acesso rápido.</summary>
    internal static string? SelecionarArquivo(string titulo, string? caminhoAtual)
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = titulo,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = DiretorioInicial(caminhoAtual),
            Filter = "Documentos e imagens|*.pdf;*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.webp;*.heic;*.svg;*.txt;*.csv;*.doc;*.docx;*.xls;*.xlsx;*.odt;*.ods;*.xml;*.zip|Todos os arquivos|*.*"
        };
        return dialogo.ShowDialog(Application.Current.MainWindow) == true ? dialogo.FileName : null;
    }

    /// <summary>Seletor de foto/imagem escaneada (para ler nota fiscal por QR Code e OCR).</summary>
    internal static string? SelecionarImagem()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Foto ou imagem escaneada da nota fiscal",
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Filter = "Imagens|" + string.Join(';', Leitura.LeitorNotaImagem.Extensoes.Select(e => "*" + e)) + "|Todos os arquivos|*.*"
        };
        return dialogo.ShowDialog(Application.Current.MainWindow) == true ? dialogo.FileName : null;
    }

    /// <summary>Seletor de pasta nativo do Windows.</summary>
    internal static string? SelecionarPasta(string titulo, string? caminhoAtual)
    {
        var dialogo = new Microsoft.Win32.OpenFolderDialog
        {
            Title = titulo,
            Multiselect = false,
            InitialDirectory = DiretorioInicial(caminhoAtual)
        };
        return dialogo.ShowDialog(Application.Current.MainWindow) == true ? dialogo.FolderName : null;
    }

    internal static string? TextoOpcional(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    internal sealed record ItemBem(Bem Bem)
    {
        public override string ToString() => Bem.Nome.Valor;
    }

    internal sealed record ItemEnum<TEnum>(TEnum Valor, string Texto) where TEnum : struct, Enum
    {
        public override string ToString() => Texto;
    }
}
