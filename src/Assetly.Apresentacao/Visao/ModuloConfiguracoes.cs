using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Preferencias;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Módulo fixo na barra lateral (não aparece na lista reordenável/ocultável de
/// <see cref="ConfiguracaoPreferencias"/> — <see cref="TelaPrincipal"/> sempre o anexa por último).
/// À esquerda, um índice com o estado de cada seção; à direita, os grupos com uma linha por ajuste
/// (rótulo e ajuda | controle), que muda ali mesmo. Densidade e módulos pedem reconstrução da árvore
/// visual (ver AparenciaApoio); o módulo inicial vale no próximo lançamento; o intervalo aplica ao vivo.</summary>
internal sealed partial class ModuloConfiguracoes : IModulo
{
    private readonly ContextoAplicacao _contexto;
    private readonly Action _aplicarAparenciaEReconstruir;
    private readonly Action<TimeSpan> _aplicarIntervaloAtualizacao;
    private readonly ContentControl _modulosSlot = new();
    private readonly GerenciadorAtualizacoes? _atualizacoes;
    /// <summary>O que mostra estado (ajudas, índice, botões): refeito a cada mudança aqui e quando os dados mudam.</summary>
    private readonly List<Action> _refrescar = [];

    public string Titulo => "Configurações";
    public string Descricao => "Aparência e módulos";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloConfiguracoes(ContextoAplicacao contexto, Action aplicarAparenciaEReconstruir, Action<TimeSpan> aplicarIntervaloAtualizacao,
        IPagina pessoas, IPagina categorias, GerenciadorAtualizacoes? atualizacoes = null)
    {
        _contexto = contexto;
        _aplicarAparenciaEReconstruir = aplicarAparenciaEReconstruir;
        _aplicarIntervaloAtualizacao = aplicarIntervaloAtualizacao;
        _atualizacoes = atualizacoes;

        var preferencias = _contexto.ObterPreferencias().Executar();
        var versao = GrupoVersao(preferencias.AtualizarAutomaticamente);
        var aparencia = GrupoAparencia(preferencias);
        var atualizacao = GrupoAtualizacao(preferencias);
        var cadastros = Grupo("Cadastros", null,
            LinhaAjuste("Pessoas da família", Ajuda("Responsáveis pelos bens, titulares de contas e convênios, dependentes no IR."),
                BotaoAbrir("Abrir", "Pessoas da família", () => AbrirPaginaEmJanela(pessoas, _contexto))),
            LinhaAjuste("Categorias", Ajuda("Categorias e subcategorias dos lançamentos. Também no \"Mais\" de Lançamentos."),
                BotaoAbrir("Abrir", "Categorias", () => AbrirPaginaEmJanela(categorias, _contexto))));
        var avisos = GrupoAvisos();
        var servicos = GrupoServicosOnline();
        var privacidade = GrupoPrivacidade();
        var dados = GrupoDadosLocais();

        var grupos = UiApoio.Coluna(20, versao, aparencia, atualizacao, cadastros, avisos, servicos, privacidade, dados);
        var rolagem = new ScrollViewer { Content = grupos, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };

        var indice = UiApoio.Coluna(2);
        var entradas = new List<Border>();
        void Entrada(string titulo, FrameworkElement grupo, Func<(string Texto, string Cor)> estado)
        {
            var nome = Texto(titulo, 14, "Text1");
            var situacao = Texto(string.Empty, 12, "Text2");
            situacao.TextTrimming = TextTrimming.CharacterEllipsis;
            var item = new Border
            {
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(8),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = UiApoio.Coluna(1, nome, situacao)
            };
            AutomationProperties.SetName(item, titulo);
            item.MouseLeftButtonUp += (_, _) =>
            {
                foreach (var outra in entradas)
                {
                    var selecionada = ReferenceEquals(outra, item);
                    outra.Background = selecionada ? Pincel("Ink4") : Brushes.Transparent;
                    ((TextBlock)((StackPanel)outra.Child).Children[0]).FontWeight = selecionada ? FontWeights.SemiBold : FontWeights.Normal;
                }

                rolagem.ScrollToVerticalOffset(grupo.TranslatePoint(new Point(), grupos).Y);
            };
            _refrescar.Add(() =>
            {
                var (texto, cor) = estado();
                situacao.Text = texto;
                situacao.Foreground = Pincel(cor);
            });
            entradas.Add(item);
            indice.Children.Add(item);
        }

        Entrada("Versão e atualizações", versao, EstadoVersao);
        Entrada("Aparência", aparencia, () => (Formatador.TextoEnum(Preferencias().DensidadeTabela), "Text2"));
        Entrada("Módulos", aparencia, () =>
        {
            var atuais = Preferencias();
            return ($"{atuais.OrdemModulos.Count(m => !atuais.ModulosOcultos.Contains(m))} de {atuais.OrdemModulos.Count} visíveis", "Text2");
        });
        Entrada("Atualização da tela", atualizacao, () => ($"a cada {Formatador.TextoEnum(Preferencias().IntervaloAtualizacao)}", "Text2"));
        Entrada("Cadastros", cadastros, () => ("pessoas e categorias", "Text2"));
        Entrada("Avisos de vencimento", avisos, () => (TextoDias(Dominio.Compartilhado.Antecedencias.Atual.Garantias), "Text2"));
        Entrada("Serviços online", servicos, () => (EstadoServicos(), "Text2"));
        Entrada("Segundo plano e privacidade", privacidade, () => (EstadoPrivacidade(), "Text2"));
        Entrada("Dados locais", dados, () => ($"{Megabytes(_ocupacao.Bytes)} neste computador", "Text2"));
        entradas[0].Background = Pincel("Ink4");
        ((TextBlock)((StackPanel)entradas[0].Child).Children[0]).FontWeight = FontWeights.SemiBold;

        var corpo = new Grid { Margin = new Thickness(0, 20, 0, 0) };
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(rolagem, 2);
        corpo.Children.Add(indice);
        corpo.Children.Add(rolagem);

        var cabecalho = CabecalhoTela("Configurações", "Cada ajuste mostra o estado atual e muda aqui mesmo.", null);
        var raiz = new Grid { Margin = UiApoio.MargemPagina };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(corpo, 1);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(corpo);
        Conteudo = raiz;

        _modulosSlot.Content = PainelModulos(preferencias);
        Refrescar();
    }

    public void Atualizar() => Refrescar();

    private void Refrescar()
    {
        foreach (var refrescar in _refrescar)
        {
            refrescar();
        }
    }

    private ConfiguracaoPreferencias Preferencias() => _contexto.ObterPreferencias().Executar();

    /// <summary>Grupo em card: título 16/600, descrição opcional e as linhas separadas por um traço.</summary>
    private static Border Grupo(string titulo, string? descricao, params UIElement[] linhas)
    {
        var cabeca = UiApoio.Coluna(2, Texto(titulo, 16, "Text1", FontWeights.SemiBold));
        if (descricao is not null)
        {
            var texto = Texto(descricao, 13, "Text2");
            texto.TextWrapping = TextWrapping.Wrap;
            cabeca.Children.Add(texto);
        }

        cabeca.Margin = new Thickness(20, 16, 20, 12);
        var card = Card(new Thickness(0));
        card.Child = UiApoio.RecortarCantos(UiApoio.Coluna(0, [cabeca, .. linhas]), 11);
        return card;
    }

    /// <summary>Linha de ajuste: rótulo 14 e ajuda 12 à esquerda; o controle (interruptor, lista, botão ou texto) à direita.</summary>
    private static Border LinhaAjuste(string rotulo, TextBlock? ajuda, params FrameworkElement[] controles)
    {
        var textos = UiApoio.Coluna(2, Texto(rotulo, 14, "Text1"));
        if (ajuda is not null)
        {
            textos.Children.Add(ajuda);
        }

        textos.VerticalAlignment = VerticalAlignment.Center;
        var direita = UiApoio.Linha(8, controles);
        direita.VerticalAlignment = VerticalAlignment.Center;
        direita.Margin = new Thickness(16, 0, 0, 0);
        foreach (var controle in controles)
        {
            controle.VerticalAlignment = VerticalAlignment.Center;
        }

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(direita, 1);
        grade.Children.Add(textos);
        grade.Children.Add(direita);
        return new Border { BorderBrush = Pincel("LineSoft"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 12, 20, 12), Child = grade };
    }

    private static TextBlock Ajuda(string texto) => new() { Text = texto, FontSize = 12, Foreground = Pincel("Text2"), TextWrapping = TextWrapping.Wrap };

    private static ToggleButton Interruptor(string nome, bool ligado)
    {
        var interruptor = new ToggleButton { Style = (Style)Recursos["InterruptorStyle"], IsChecked = ligado };
        AutomationProperties.SetName(interruptor, nome);
        return interruptor;
    }

    /// <summary>Botão que abre uma janela; o nome "Abrir: …" é o que o autoteste procura para desenhar cada uma.</summary>
    private static Button BotaoAbrir(string texto, string secao, Action abrir)
    {
        var botao = BotaoSecundario(texto, abrir);
        AutomationProperties.SetName(botao, "Abrir: " + secao);
        return botao;
    }

    private static ComboBox Lista(ComboBox combo, string nome)
    {
        combo.Width = 200;
        AutomationProperties.SetName(combo, nome);
        return combo;
    }

    /// <summary>Versão instalada e atualizações do programa: estado atual, verificação manual, reinício
    /// para aplicar uma versão baixada e a opção de desligar a atualização automática.</summary>
    private Border GrupoVersao(bool automaticaAtiva)
    {
        var estado = Ajuda(string.Empty);
        var procurar = BotaoSecundario("Procurar agora", () => { });
        procurar.Click += async (_, _) =>
        {
            if (_atualizacoes is null)
            {
                return;
            }

            procurar.IsEnabled = false;
            try
            {
                await _atualizacoes.VerificarAsync(manual: true);
                if (_atualizacoes.Estado == EstadoAtualizacao.Atualizado)
                {
                    MostrarInformacao("Atualizações", $"Você já está na versão mais recente ({_atualizacoes.VersaoAtual}).");
                }
            }
            catch (Exception excecao) when (excecao is not OutOfMemoryException)
            {
                MostrarErro(excecao);
            }
            finally
            {
                Refrescar();
            }
        };

        var reiniciar = new Button { Content = "Reiniciar e atualizar", Style = (Style)Recursos["BotaoPrimarioStyle"] };
        reiniciar.Click += (_, _) => ExecutarComTratamento(() => ((App)Application.Current).ConfirmarReinicioParaAtualizar());

        var automatica = Interruptor("Procurar atualizações ao abrir", automaticaAtiva);
        automatica.Click += (_, _) => ExecutarComTratamento(() => _contexto.DefinirAtualizacaoAutomatica().Executar(automatica.IsChecked == true));

        var publicadas = BotaoSecundario("Ver versões", () =>
            Process.Start(new ProcessStartInfo(GerenciadorAtualizacoes.PaginaReleases) { UseShellExecute = true }));

        _refrescar.Add(() =>
        {
            var gerenciador = _atualizacoes;
            estado.Text = gerenciador?.DescricaoEstado() ?? "A atualização automática só funciona na versão instalada pelo instalador.";
            automatica.IsEnabled = gerenciador?.Disponivel == true;
            procurar.IsEnabled = gerenciador is not null && gerenciador.Estado is not (EstadoAtualizacao.Procurando or EstadoAtualizacao.Baixando);
            reiniciar.Visibility = gerenciador?.Estado == EstadoAtualizacao.Pronta ? Visibility.Visible : Visibility.Collapsed;
        });

        if (_atualizacoes is not null)
        {
            // O gerenciador vive mais que esta tela (a tela é recriada ao mudar a aparência), então a
            // inscrição é desfeita quando o grupo sai da árvore visual.
            Action aoMudar = Refrescar;
            _atualizacoes.Mudou += aoMudar;
            estado.Unloaded += (_, _) => _atualizacoes.Mudou -= aoMudar;
            estado.Loaded += (_, _) =>
            {
                _atualizacoes.Mudou -= aoMudar;
                _atualizacoes.Mudou += aoMudar;
            };
        }

        return Grupo("Versão e atualizações", null,
            LinhaAjuste($"Assetly {_atualizacoes?.VersaoAtual ?? "em desenvolvimento"}", estado, reiniciar, procurar),
            LinhaAjuste("Procurar atualizações ao abrir", Ajuda("Ao abrir e a cada 6 horas consulta a página de versões do Assetly e baixa a nova, se houver. Não envia dados seus."), automatica),
            LinhaAjuste("Versões publicadas", Ajuda("O que mudou em cada versão, no site do Assetly."), publicadas));
    }

    private (string, string) EstadoVersao()
    {
        var versao = _atualizacoes?.VersaoAtual ?? "desenvolvimento";
        return _atualizacoes?.Estado switch
        {
            EstadoAtualizacao.Atualizado => ($"{versao} · mais recente", "StatusEmDia"),
            EstadoAtualizacao.Pronta => ($"{versao} · versão nova pronta", "Teal"),
            EstadoAtualizacao.Procurando => ($"{versao} · procurando…", "Text2"),
            EstadoAtualizacao.Baixando => ($"{versao} · baixando…", "Text2"),
            EstadoAtualizacao.Falhou => ($"{versao} · a busca falhou", "Text2"),
            _ => (versao, "Text2")
        };
    }

    private Border GrupoAparencia(ConfiguracaoPreferencias preferencias)
    {
        var densidade = Lista(Combo(preferencias.DensidadeTabela), "Densidade das listas");
        densidade.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            _contexto.DefinirDensidadeTabela().Executar(new DefinirDensidadeTabelaComando(ValorEnum<DensidadeTabela>(densidade)));
            _aplicarAparenciaEReconstruir();
        });

        var organizar = BotaoAbrir("Organizar…", "Módulos", () => AbrirSecao("Módulos na barra lateral", _modulosSlot));

        return Grupo("Aparência e módulos", null,
            LinhaAjuste("Densidade das listas", Ajuda("Confortável mostra 56 px por linha; compacta, 40 px."), densidade),
            LinhaAjuste("Abrir o Assetly em", Ajuda("A tela que aparece primeiro, a partir da próxima abertura."), ComboModuloInicial(preferencias)),
            LinhaAjuste("Módulos na barra lateral", Ajuda("Quais aparecem e em que ordem."), organizar));
    }

    private Border GrupoAtualizacao(ConfiguracaoPreferencias preferencias)
    {
        var intervalo = Lista(Combo(preferencias.IntervaloAtualizacao), "Intervalo de atualização");
        intervalo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            var atualizado = _contexto.DefinirIntervaloAtualizacao().Executar(new DefinirIntervaloAtualizacaoComando(ValorEnum<IntervaloAtualizacao>(intervalo)));
            _aplicarIntervaloAtualizacao(atualizado.IntervaloComoTimeSpan());
            Refrescar();
        });
        return Grupo("Atualização da tela", null,
            LinhaAjuste("Atualizar as telas a cada", Ajuda("De quanto em quanto tempo as telas buscam os dados de novo sozinhas."), intervalo));
    }

    private UIElement PainelModulos(ConfiguracaoPreferencias preferencias)
    {
        var linhas = new List<UIElement>();
        var ordem = preferencias.OrdemModulos;
        for (var indice = 0; indice < ordem.Count; indice++)
        {
            linhas.Add(LinhaModulo(preferencias, ordem[indice], indice, ordem.Count));
        }

        var nota = new TextBlock
        {
            Text = "Na barra lateral, os módulos ficam no grupo indicado e a ordem vale dentro de cada grupo. Ordem e visibilidade são aplicadas na hora. Configurações fica sempre visível.",
            FontSize = 12,
            Foreground = Pincel("Text2"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        };

        return UiApoio.Coluna(16, UiApoio.Coluna(8, [.. linhas]), nota);
    }

    private UIElement LinhaModulo(ConfiguracaoPreferencias preferencias, string titulo, int indice, int total)
    {
        var visivel = !preferencias.ModulosOcultos.Contains(titulo);

        var checkbox = new CheckBox
        {
            Style = (Style)Recursos["CheckBoxStyle"],
            Content = titulo,
            IsChecked = visivel,
            VerticalAlignment = VerticalAlignment.Center
        };
        checkbox.Click += (_, _) =>
        {
            ExecutarComTratamento(() =>
            {
                if (checkbox.IsChecked == true)
                {
                    _contexto.MostrarModulo().Executar(new MostrarModuloComando(titulo));
                }
                else
                {
                    _contexto.OcultarModulo().Executar(new OcultarModuloComando(titulo));
                }
            });

            _aplicarAparenciaEReconstruir();
        };

        var subir = BotaoSecundario("▲", () =>
        {
            _contexto.MoverModuloParaCima().Executar(new MoverModuloComando(titulo));
            _aplicarAparenciaEReconstruir();
        });
        subir.IsEnabled = indice > 0;
        subir.Padding = new Thickness(10, 2, 10, 2);

        var descer = BotaoSecundario("▼", () =>
        {
            _contexto.MoverModuloParaBaixo().Executar(new MoverModuloComando(titulo));
            _aplicarAparenciaEReconstruir();
        });
        descer.IsEnabled = indice < total - 1;
        descer.Padding = new Thickness(10, 2, 10, 2);

        // O grupo da barra lateral: a ordem escolhida aqui vale dentro de cada grupo.
        var grupo = Texto(TelaPrincipal.GrupoModulo(titulo), 12, "Text2");
        grupo.VerticalAlignment = VerticalAlignment.Center;
        grupo.Margin = new Thickness(10, 0, 0, 0);
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(grupo, 1);
        var botoes = UiApoio.Linha(6, subir, descer);
        Grid.SetColumn(botoes, 2);
        grade.Children.Add(checkbox);
        grade.Children.Add(grupo);
        grade.Children.Add(botoes);
        return grade;
    }

    private ComboBox ComboModuloInicial(ConfiguracaoPreferencias preferencias)
    {
        var visiveis = preferencias.OrdemModulos.Where(titulo => !preferencias.ModulosOcultos.Contains(titulo)).ToList();
        var combo = Lista(new ComboBox
        {
            Style = (Style)Recursos["ComboDialogoStyle"],
            ItemsSource = visiveis,
            SelectedItem = preferencias.ResolverModuloInicial()
        }, "Módulo que abre ao iniciar");
        combo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
            _contexto.DefinirModuloInicial().Executar(new DefinirModuloInicialComando((string?)combo.SelectedItem)));
        return combo;
    }
}
