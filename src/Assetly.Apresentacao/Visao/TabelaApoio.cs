using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

internal static class TabelaApoio
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGrid, TextBlock> AvisosVazio = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, object> OcultasPeloUsuario = new();

    /// <summary>Botão direito no cabeçalho: mostrar ou esconder colunas; arrastar a borda do cabeçalho muda a largura. As duas
    /// escolhas ficam guardadas neste computador (<see cref="PreferenciasTabelas"/>) e "Restaurar colunas" volta ao padrão.</summary>
    internal static void ColunasConfiguraveis(DataGrid tabela, string chave)
    {
        var colunas = tabela.Columns.Where(c => c.Header is string).ToList();
        var larguraPadrao = colunas.ToDictionary(c => c, c => c.Width);

        foreach (var coluna in colunas.Skip(1))
        {
            if (PreferenciasTabelas.Obter(chave, (string)coluna.Header) is { } salva)
            {
                if (!salva.Visivel)
                {
                    coluna.Visibility = Visibility.Collapsed;
                    OcultasPeloUsuario.AddOrUpdate(coluna, true);
                }

                if (salva.Largura is { } largura)
                {
                    coluna.Width = new DataGridLength(largura);
                }
            }
        }

        if (colunas.FirstOrDefault() is { } primeira && PreferenciasTabelas.Obter(chave, (string)primeira.Header)?.Largura is { } larguraPrimeira)
        {
            primeira.Width = new DataGridLength(larguraPrimeira);
        }

        var menu = new ContextMenu();
        void Montar()
        {
            menu.Items.Clear();
            menu.Items.Add(new MenuItem { Header = "Colunas visíveis", IsEnabled = false });
            foreach (var coluna in colunas.Skip(1))
            {
                var item = new MenuItem
                {
                    Header = ((string)coluna.Header).Length > 0 ? coluna.Header : "(sem título)",
                    IsCheckable = true,
                    StaysOpenOnClick = true,
                    IsChecked = !OcultasPeloUsuario.TryGetValue(coluna, out _)
                };
                item.Click += (_, _) =>
                {
                    var visivel = item.IsChecked;
                    coluna.Visibility = visivel ? Visibility.Visible : Visibility.Collapsed;
                    if (visivel)
                    {
                        OcultasPeloUsuario.Remove(coluna);
                    }
                    else
                    {
                        OcultasPeloUsuario.AddOrUpdate(coluna, true);
                    }

                    PreferenciasTabelas.Definir(chave, (string)coluna.Header, salva => salva with { Visivel = visivel });
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new Separator());
            var restaurar = new MenuItem { Header = "Restaurar colunas e larguras" };
            restaurar.Click += (_, _) =>
            {
                PreferenciasTabelas.Limpar(chave);
                foreach (var coluna in colunas)
                {
                    OcultasPeloUsuario.Remove(coluna);
                    coluna.Visibility = Visibility.Visible;
                    coluna.Width = larguraPadrao[coluna];
                }
            };
            menu.Items.Add(restaurar);
        }

        var estilo = new Style(typeof(DataGridColumnHeader), tabela.ColumnHeaderStyle);
        estilo.Setters.Add(new EventSetter(UIElement.PreviewMouseRightButtonUpEvent, new System.Windows.Input.MouseButtonEventHandler((remetente, evento) =>
        {
            Montar();
            menu.PlacementTarget = (UIElement)remetente;
            menu.IsOpen = true;
            evento.Handled = true;
        })));
        estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, "Botão direito: escolher colunas · arraste a borda para mudar a largura"));
        tabela.ColumnHeaderStyle = estilo;

        // Largura ajustada pelo usuário: a pegadeira esquerda de um cabeçalho redimensiona a coluna anterior.
        tabela.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, evento) =>
        {
            if (evento.OriginalSource is not Thumb { TemplatedParent: DataGridColumnHeader { Column: { } coluna } } pegadeira)
            {
                return;
            }

            if (pegadeira.Name == "PART_LeftHeaderGripper")
            {
                coluna = tabela.Columns.Where(c => c.Visibility == Visibility.Visible && c.DisplayIndex < coluna.DisplayIndex)
                    .OrderByDescending(c => c.DisplayIndex).FirstOrDefault() ?? coluna;
            }

            if (coluna.Header is string titulo)
            {
                PreferenciasTabelas.Definir(chave, titulo, salva => salva with { Largura = Math.Round(coluna.ActualWidth) });
            }
        }), handledEventsToo: true);
    }

    /// <summary>Texto por cima da tabela vazia, dizendo o que vai ali e como começar (ver FiltroTabela.TextoSemRegistros).</summary>
    /// <summary>Estado vazio da tabela (borda tracejada, ícone e a frase de <see cref="MostrarAvisoVazio"/>), por cima da área das linhas.</summary>
    /// <param name="convite">O "Novo…" da tela: vira o convite em teal, mostrado só quando ainda não há nenhum registro.</param>
    internal static FrameworkElement CriarAvisoVazio(DataGrid tabela, (string Texto, Action Acao)? convite = null)
    {
        var aviso = EstadosApoio.EstadoVazio("list", string.Empty, out var texto, convite?.Texto, convite?.Acao);
        aviso.HorizontalAlignment = HorizontalAlignment.Center;
        aviso.VerticalAlignment = VerticalAlignment.Top;
        aviso.MaxWidth = 460;
        aviso.Margin = new Thickness(24, 72, 24, 24);
        aviso.IsHitTestVisible = convite is not null;
        aviso.Visibility = Visibility.Collapsed;
        AvisosVazio.AddOrUpdate(tabela, texto);
        return aviso;
    }

    /// <param name="comConvite">Falso quando a tabela está vazia só pelo filtro ou pela busca: aí o convite some.</param>
    internal static void MostrarAvisoVazio(DataGrid tabela, string? texto, bool comConvite = true)
    {
        if (AvisosVazio.TryGetValue(tabela, out var aviso))
        {
            aviso.Text = texto ?? string.Empty;
            foreach (var irmao in ((Panel)aviso.Parent).Children.OfType<TextBlock>().Where(t => !ReferenceEquals(t, aviso)))
            {
                irmao.Visibility = comConvite ? Visibility.Visible : Visibility.Collapsed;
            }

            // O texto mora dentro do estado vazio (moldura > painel > texto): quem aparece e some é a moldura.
            ((FrameworkElement)((FrameworkElement)aviso.Parent).Parent).Visibility = texto is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    internal static void AplicarEstiloBase(DataGrid grade)
    {
        grade.Style = (Style)Application.Current.Resources["TabelaStyle"];
        grade.ColumnHeaderStyle = (Style)Application.Current.Resources["CabecalhoColunaStyle"];
        grade.CellStyle = (Style)Application.Current.Resources["CelulaTabelaStyle"];
        grade.RowStyle = (Style)Application.Current.Resources["LinhaTabelaStyle"];
    }

    /// <summary>
    /// Troca as linhas da tabela preservando o que o usuário fez nela: seleção, ordenação por coluna e
    /// posição de rolagem. Como a tela recarrega a cada ciclo de atualização, sem isso a ordenação se
    /// perdia e a lista voltava ao topo a cada poucos segundos. Quando nada mudou, não toca na tabela.
    /// </summary>
    internal static void RecarregarTabela<T>(DataGrid grade, IReadOnlyList<T> itens, Func<T, object> chave) where T : class
    {
        if (grade.ItemsSource is IReadOnlyList<T> atuais && MesmoConteudo(atuais, itens))
        {
            return;
        }

        var selecionado = grade.SelectedItem as T;
        var chaveSelecionada = selecionado is null ? null : chave(selecionado);
        var ordenacoes = grade.Items.SortDescriptions.ToList();
        var direcoes = grade.Columns.Select(coluna => coluna.SortDirection).ToList();
        var rolagem = EncontrarDescendente<ScrollViewer>(grade);
        var deslocamento = rolagem?.VerticalOffset ?? 0;

        grade.ItemsSource = itens;

        foreach (var ordenacao in ordenacoes)
        {
            grade.Items.SortDescriptions.Add(ordenacao);
        }

        for (var i = 0; i < direcoes.Count && i < grade.Columns.Count; i++)
        {
            grade.Columns[i].SortDirection = direcoes[i];
        }

        if (chaveSelecionada is not null)
        {
            var encontrado = itens.FirstOrDefault(item => Equals(chave(item), chaveSelecionada));
            if (encontrado is not null)
            {
                grade.SelectedItem = encontrado;
            }
        }

        if (rolagem is not null && deslocamento > 0)
        {
            grade.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => rolagem.ScrollToVerticalOffset(deslocamento));
        }
    }

    /// <summary>As linhas são records posicionais: o <c>ToString()</c> gerado lista todos os valores
    /// exibidos (a entidade de origem aparece só pelo nome do tipo), então serve de assinatura barata
    /// do conteúdo para detectar "nada mudou".</summary>
    private static bool MesmoConteudo<T>(IReadOnlyList<T> atuais, IReadOnlyList<T> novos) where T : class
    {
        if (atuais.Count != novos.Count)
        {
            return false;
        }

        for (var i = 0; i < atuais.Count; i++)
        {
            if (!string.Equals(atuais[i].ToString(), novos[i].ToString(), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static TDescendente? EncontrarDescendente<TDescendente>(DependencyObject origem) where TDescendente : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(origem); i++)
        {
            var filho = VisualTreeHelper.GetChild(origem, i);
            if (filho is TDescendente encontrado)
            {
                return encontrado;
            }

            if (EncontrarDescendente<TDescendente>(filho) is { } profundo)
            {
                return profundo;
            }
        }

        return null;
    }

    /// <summary>Numa tabela estreita (janela pequena), esconde as colunas opcionais — a menos importante primeiro — até as
    /// restantes caberem na largura mínima delas; ao alargar, elas voltam. Sem isso a tabela espremia todas as colunas até
    /// nenhuma ser legível (a rolagem horizontal fica desligada no tema).</summary>
    internal static void ColunasOpcionais(DataGrid grade, params DataGridColumn[] menosImportantesPrimeiro)
    {
        static double Minima(DataGridColumn coluna) => coluna.Width.IsAbsolute ? coluna.Width.Value : coluna.MinWidth;

        void Ajustar()
        {
            var disponivel = grade.ActualWidth - 12;
            // Colunas que o usuário escondeu continuam escondidas (ver ColunasConfiguraveis).
            var opcionais = menosImportantesPrimeiro.Where(c => !OcultasPeloUsuario.TryGetValue(c, out _)).ToList();
            foreach (var coluna in opcionais)
            {
                coluna.Visibility = Visibility.Visible;
            }

            foreach (var coluna in opcionais)
            {
                if (grade.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(Minima) <= disponivel)
                {
                    break;
                }

                coluna.Visibility = Visibility.Collapsed;
            }
        }

        grade.SizeChanged += (_, evento) =>
        {
            if (evento.WidthChanged)
            {
                Ajustar();
            }
        };
    }

    /// <summary>Coluna de texto — recorte com reticências e ToolTip com o valor completo em qualquer largura.</summary>
    internal static DataGridTextColumn ColunaTexto(string titulo, string caminho, DataGridLength largura, double larguraMinima = 0, string? estiloBase = null)
    {
        var estilo = new Style(typeof(TextBlock));
        if (estiloBase is not null)
        {
            estilo.BasedOn = (Style)Application.Current.Resources[estiloBase];
        }

        estilo.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(caminho)));

        return new DataGridTextColumn
        {
            Header = titulo,
            Binding = new Binding(caminho),
            Width = largura,
            // A coluna que identifica o registro (nome, bem) não pode sumir em janela estreita: as colunas de largura fixa
            // tomavam todo o espaço e ela ficava com zero pixels.
            MinWidth = larguraMinima == 0 && estiloBase == "CelulaDestaqueStyle" && largura.IsStar ? 130 : larguraMinima,
            ElementStyle = estilo
        };
    }

    /// <summary>Coluna principal de lista (Bem, Veículo…): tile de 32 px com o ícone do tipo (ou a foto, quando há), o nome em 14/500
    /// e embaixo o detalhe em Texto 2 com o que falta em âmbar. A linha precisa de Icone (geometria de 16 px, ver
    /// <see cref="IconeDeLista"/>), Foto, Nome, Detalhe e Falta; sem ícone, só o nome e o detalhe, que podem vir de outras propriedades.</summary>
    internal static DataGridTemplateColumn ColunaRegistro(string titulo, DataGridLength largura, bool comIcone = true, string nome = "Nome", string detalhe = "Detalhe")
    {
        var xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                <Grid Width="32" Height="32" Margin="0,0,12,0">
                  <Border CornerRadius="8" Background="{DynamicResource Ink5}"/>
                  <Path Data="{Binding Icone}" Width="16" Height="16" Stroke="{DynamicResource Text2}" StrokeThickness="1.5"
                        StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
                  <Image Source="{Binding Foto}" Stretch="UniformToFill">
                    <Image.Clip><RectangleGeometry Rect="0,0,32,32" RadiusX="8" RadiusY="8"/></Image.Clip>
                  </Image>
                </Grid>
                <StackPanel VerticalAlignment="Center">
                  <TextBlock Text="{Binding Nome}" FontSize="14" FontWeight="Medium" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
                  <TextBlock FontSize="12" Foreground="{DynamicResource Text2}" TextTrimming="CharacterEllipsis" Margin="0,1,0,0">
                    <Run Text="{Binding Detalhe, Mode=OneWay}"/><Run Text="{Binding Falta, Mode=OneWay}" Foreground="{DynamicResource StatusEmBreve}"/>
                  </TextBlock>
                </StackPanel>
              </StackPanel>
            </DataTemplate>
            """;
        if (!comIcone)
        {
            // Sem o quadro do ícone (lançamentos): só as duas linhas de texto.
            var inicio = xaml.IndexOf("<Grid Width=\"32\"", StringComparison.Ordinal);
            xaml = xaml.Remove(inicio, xaml.IndexOf("</Grid>", inicio, StringComparison.Ordinal) + "</Grid>".Length - inicio)
                .Replace("{Binding Nome}", $"{{Binding {nome}}}", StringComparison.Ordinal)
                .Replace("{Binding Detalhe, Mode=OneWay}", $"{{Binding {detalhe}, Mode=OneWay}}", StringComparison.Ordinal)
                .Replace("<Run Text=\"{Binding Falta, Mode=OneWay}\" Foreground=\"{DynamicResource StatusEmBreve}\"/>", string.Empty, StringComparison.Ordinal);
        }

        return new DataGridTemplateColumn
        {
            Header = titulo,
            CellTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml),
            ClipboardContentBinding = new Binding(nome),
            SortMemberPath = nome,
            Width = largura,
            MinWidth = 220
        };
    }

    /// <summary>Barra de progresso na linha (Orçamento, Metas): o valor em cima com o percentual à direita e a barra de 4 px na cor
    /// que a linha dá. A linha precisa de ProgressoValor, Percentual, ProgressoCheio, ProgressoResto e ProgressoCor.</summary>
    internal static DataGridTemplateColumn ColunaProgresso(string titulo, string ordenarPor, DataGridLength largura) => ColunaModelo(titulo, ordenarPor, largura, """
        <StackPanel VerticalAlignment="Center">
          <DockPanel>
            <TextBlock DockPanel.Dock="Right" Text="{Binding Percentual}" FontSize="12" Foreground="{DynamicResource Text2}" Margin="8,0,0,0"/>
            <TextBlock Text="{Binding ProgressoValor}" FontSize="13" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
          </DockPanel>
          <Grid Height="4" Margin="0,6,0,0">
            <Grid.ColumnDefinitions><ColumnDefinition Width="{Binding ProgressoCheio}"/><ColumnDefinition Width="{Binding ProgressoResto}"/></Grid.ColumnDefinitions>
            <Border Grid.ColumnSpan="2" CornerRadius="2" Background="{DynamicResource Ink5}"/>
            <Border CornerRadius="2" Background="{Binding ProgressoCor}"/>
          </Grid>
        </StackPanel>
        """, 180);

    /// <summary>Coluna desenhada por um trecho de XAML (o corpo do DataTemplate, ligado às propriedades da linha).</summary>
    internal static DataGridTemplateColumn ColunaModelo(string titulo, string ordenarPor, DataGridLength largura, string corpo, double minima) => new()
    {
        Header = titulo,
        CellTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(
            $"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">{corpo}</DataTemplate>"),
        SortMemberPath = ordenarPor,
        ClipboardContentBinding = new Binding(ordenarPor),
        Width = largura,
        MinWidth = minima
    };

    /// <summary>Geometria do ícone Lucide escalada para 16 px, para a coluna <see cref="ColunaRegistro"/>.</summary>
    internal static System.Windows.Media.Geometry IconeDeLista(string nome) => Icone.Criar(nome, 16).Data;

    /// <summary>Coluna com uma imagem pequena (foto do bem), sem ordenação.</summary>
    internal static DataGridTemplateColumn ColunaImagem(string titulo, string caminho, double largura)
    {
        var fabrica = new FrameworkElementFactory(typeof(System.Windows.Controls.Image));
        fabrica.SetBinding(System.Windows.Controls.Image.SourceProperty, new Binding(caminho));
        fabrica.SetValue(FrameworkElement.WidthProperty, largura - 14);
        fabrica.SetValue(FrameworkElement.HeightProperty, largura - 14);
        fabrica.SetValue(System.Windows.Controls.Image.StretchProperty, System.Windows.Media.Stretch.UniformToFill);
        fabrica.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        return new DataGridTemplateColumn
        {
            Header = titulo,
            CellTemplate = new DataTemplate { VisualTree = fabrica },
            Width = new DataGridLength(largura),
            CanUserSort = false
        };
    }

    /// <summary>Colunas numéricas: o cabeçalho delas alinha à direita, junto dos números (ver AlinhamentoCabecalhoConverter).</summary>
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, object> ColunasNumericas = new();

    /// <summary>Coluna de número alinhado à direita (algarismos tabulares) — datas, valores monetários, quantidades.</summary>
    internal static DataGridTemplateColumn ColunaNumero(string titulo, string caminho, DataGridLength largura, string? ordenarPor = null, string? caminhoCor = null)
    {
        var coluna = ColunaNumeroSemRegistro(titulo, caminho, largura, ordenarPor, caminhoCor);
        ColunasNumericas.AddOrUpdate(coluna, coluna);
        return coluna;
    }

    private static DataGridTemplateColumn ColunaNumeroSemRegistro(string titulo, string caminho, DataGridLength largura, string? ordenarPor, string? caminhoCor = null)
    {
        var fabricaTexto = new FrameworkElementFactory(typeof(TextBlock));
        fabricaTexto.SetValue(FrameworkElement.StyleProperty, (Style)Application.Current.Resources["CelulaNumeroStyle"]);
        fabricaTexto.SetBinding(TextBlock.TextProperty, new Binding(caminho));
        fabricaTexto.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
        fabricaTexto.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        fabricaTexto.SetBinding(FrameworkElement.ToolTipProperty, new Binding(caminho));
        if (caminhoCor is not null)
        {
            // Pincel por linha (ex.: receita em verde).
            fabricaTexto.SetBinding(TextBlock.ForegroundProperty, new Binding(caminhoCor));
        }

        return new DataGridTemplateColumn
        {
            Header = titulo,
            CellTemplate = new DataTemplate { VisualTree = fabricaTexto },
            ClipboardContentBinding = new Binding(caminho),
            SortMemberPath = ordenarPor ?? caminho,
            Width = largura
        };
    }

    internal static DataGridTemplateColumn ColunaEtiqueta(string titulo, string caminhoTexto, string caminhoClasse, DataGridLength largura, string? ordenarPor = null,
        string? dica = null)
    {
        var fabricaBorda = new FrameworkElementFactory(typeof(Border));
        fabricaBorda.SetValue(FrameworkElement.StyleProperty, (Style)Application.Current.Resources["BadgeStyle"]);
        fabricaBorda.SetBinding(Border.BackgroundProperty, new Binding(caminhoClasse) { Converter = new ConversorStatusPincel() });
        fabricaBorda.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);

        var fabricaConteudo = new FrameworkElementFactory(typeof(StackPanel));
        fabricaConteudo.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var fabricaPonto = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));
        fabricaPonto.SetValue(FrameworkElement.WidthProperty, 6.0);
        fabricaPonto.SetValue(FrameworkElement.HeightProperty, 6.0);
        fabricaPonto.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
        fabricaPonto.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        fabricaPonto.SetBinding(System.Windows.Shapes.Shape.FillProperty, new Binding(caminhoClasse) { Converter = new ConversorStatusPincel(), ConverterParameter = "Texto" });
        fabricaConteudo.AppendChild(fabricaPonto);

        var fabricaTexto = new FrameworkElementFactory(typeof(TextBlock));
        fabricaTexto.SetValue(FrameworkElement.StyleProperty, (Style)Application.Current.Resources["BadgeTextoStyle"]);
        fabricaTexto.SetBinding(TextBlock.TextProperty, new Binding(caminhoTexto));
        fabricaTexto.SetBinding(TextBlock.ForegroundProperty, new Binding(caminhoClasse) { Converter = new ConversorStatusPincel(), ConverterParameter = "Texto" });
        fabricaConteudo.AppendChild(fabricaTexto);
        fabricaBorda.AppendChild(fabricaConteudo);
        if (dica is not null)
        {
            fabricaBorda.SetBinding(FrameworkElement.ToolTipProperty, new Binding(dica));
        }

        // Texto vazio = sem selo (ex.: documento disponível — só as exceções ganham selo).
        fabricaBorda.SetBinding(UIElement.VisibilityProperty, new Binding(caminhoTexto) { Converter = new VisivelSeTemTextoConverter() });

        return new DataGridTemplateColumn
        {
            Header = titulo,
            CellTemplate = new DataTemplate { VisualTree = fabricaBorda },
            ClipboardContentBinding = new Binding(caminhoTexto),
            SortMemberPath = ordenarPor ?? caminhoTexto,
            Width = largura
        };
    }

    /// <summary>Agrupa as linhas por <paramref name="caminho"/> (ex.: o dia), com a faixa do grupo: o nome em Texto intermediário
    /// 12/600 à esquerda e, à direita, o que <paramref name="total"/> diz das linhas do grupo.</summary>
    internal static void Agrupar(DataGrid tabela, string caminho, Func<IEnumerable<object>, string> total)
    {
        var faixa = new FrameworkElementFactory(typeof(Border));
        faixa.SetResourceReference(Border.BackgroundProperty, "LinhaDia");
        faixa.SetResourceReference(Border.BorderBrushProperty, "LineSoft");
        faixa.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 1));
        faixa.SetValue(Border.PaddingProperty, new Thickness(20, 12, 20, 6));
        var linha = new FrameworkElementFactory(typeof(DockPanel));
        var soma = new FrameworkElementFactory(typeof(TextBlock));
        soma.SetValue(DockPanel.DockProperty, Dock.Right);
        soma.SetValue(TextBlock.FontSizeProperty, 12.0);
        soma.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
        soma.SetBinding(TextBlock.TextProperty, new Binding("Items") { Converter = new ConversorTotalGrupo(total) });
        var nome = new FrameworkElementFactory(typeof(TextBlock));
        nome.SetValue(TextBlock.FontSizeProperty, 12.0);
        nome.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        nome.SetResourceReference(TextBlock.ForegroundProperty, "TextMid");
        nome.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        linha.AppendChild(soma);
        linha.AppendChild(nome);
        faixa.AppendChild(linha);
        tabela.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = faixa } });
        tabela.Items.GroupDescriptions.Add(new PropertyGroupDescription(caminho));
        // shortcut: sem virtualizar com grupos (virtualizando, o DataGrid só mostrava a primeira coluna); com milhares de linhas, rever.
    }

    private sealed class ConversorTotalGrupo(Func<IEnumerable<object>, string> total) : IValueConverter
    {
        public object Convert(object valor, Type tipo, object parametro, System.Globalization.CultureInfo cultura) =>
            valor is System.Collections.IEnumerable itens ? total(itens.Cast<object>()) : string.Empty;

        public object ConvertBack(object valor, Type tipo, object parametro, System.Globalization.CultureInfo cultura) => throw new NotSupportedException();
    }

    /// <summary>Coluna de arquivo — mostra só o nome (ver NomeArquivoConverter); o caminho completo vai para o ToolTip.</summary>
    internal static DataGridTemplateColumn ColunaArquivo(string titulo, string caminho, DataGridLength largura, Action<object> aoAbrir)
    {
        var fabricaTexto = new FrameworkElementFactory(typeof(TextBlock));
        fabricaTexto.SetValue(FrameworkElement.StyleProperty, (Style)Application.Current.Resources["CelulaDestaqueStyle"]);
        fabricaTexto.SetValue(TextBlock.FontWeightProperty, FontWeights.Normal);
        fabricaTexto.SetBinding(TextBlock.TextProperty, new Binding(caminho) { Converter = new NomeArquivoConverter() });
        fabricaTexto.SetBinding(FrameworkElement.ToolTipProperty, new Binding(caminho));
        fabricaTexto.SetValue(TextBlock.TextDecorationsProperty, TextDecorations.Underline);
        fabricaTexto.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        fabricaTexto.SetValue(TextBlock.ForegroundProperty, (Brush)Application.Current.Resources["AccentPrimary"]);
        fabricaTexto.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
        fabricaTexto.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((remetente, evento) =>
        {
            var elemento = (FrameworkElement)remetente;
            if (elemento.DataContext is not null)
            {
                aoAbrir(elemento.DataContext);
            }

            evento.Handled = true;
        }));

        return new DataGridTemplateColumn
        {
            Header = titulo,
            CellTemplate = new DataTemplate { VisualTree = fabricaTexto },
            ClipboardContentBinding = new Binding(caminho),
            SortMemberPath = caminho,
            Width = largura
        };
    }

    /// <summary>Quem abre a ficha de cada tabela (o autoteste abre a da primeira linha de cada tela).</summary>
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGrid, Action<object>> Abridores = new();

    internal static void ConfigurarLinhas<T>(
        DataGrid grade,
        Func<T, string> classeLinha,
        Func<T, ContextMenu>? menuContexto = null,
        Action<T>? aoDarDuploClique = null,
        Action<T>? aoAbrir = null)
        where T : class
    {
        if (aoAbrir is not null)
        {
            Abridores.AddOrUpdate(grade, item => { if (item is T registro) { aoAbrir(registro); } });
            // Ficha em modal: um clique na linha (ou Enter) abre o registro. Clique no cabeçalho ou na área vazia não abre.
            grade.Cursor = System.Windows.Input.Cursors.Hand;
            grade.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (!JanelaEscura.AcabouDeFecharDialogo && EncontrarAncestral<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: T item })
                {
                    aoAbrir(item);
                }
            };
            grade.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter && grade.SelectedItem is T item)
                {
                    e.Handled = true;
                    aoAbrir(item);
                }
            };
        }

        grade.LoadingRow += (_, e) =>
        {
            if (e.Row.Item is T item)
            {
                // A linha é reciclada entre itens: a opacidade é sempre reescrita.
                e.Row.Opacity = EtiquetaApoio.OpacidadeLinha(classeLinha(item));
            }
        };

        if (menuContexto is not null)
        {
            // Com ContextMenu nulo, o menu atribuído no ContextMenuOpening não aparecia no primeiro clique direito.
            grade.ContextMenu = new ContextMenu();
            grade.ContextMenuOpening += (_, e) =>
            {
                if (EncontrarAncestral<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: T item } linha)
                {
                    grade.SelectedItem = linha.Item;
                    grade.ContextMenu = menuContexto(item);
                }
                else
                {
                    e.Handled = true;
                }
            };
        }

        grade.MouseDoubleClick += (_, _) =>
        {
            if (aoDarDuploClique is not null && grade.SelectedItem is T item)
            {
                aoDarDuploClique(item);
            }
        };
    }

    private static T? EncontrarAncestral<T>(DependencyObject? origem) where T : DependencyObject
    {
        var atual = origem;
        while (atual is not null && atual is not T)
        {
            atual = VisualTreeHelper.GetParent(atual);
        }

        return atual as T;
    }
}
