using System.Diagnostics;
using System.IO;
using System.Windows;
using Assetly.Aplicacao.Servico;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Preferencias;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Módulo fixo na barra lateral (não aparece na lista reordenável/ocultável de
/// <see cref="ConfiguracaoPreferencias"/> — <see cref="TelaPrincipal"/> sempre o anexa por último).
/// Cor/densidade pedem reconstrução da árvore visual para refletir em toda a janela (ver
/// AparenciaApoio); ordem/visibilidade/módulo inicial só valem no próximo lançamento; intervalo de
/// atualização aplica ao vivo — ver a nota de cada card abaixo.</summary>
internal sealed partial class ModuloConfiguracoes : IModulo
{
    private readonly ContextoAplicacao _contexto;
    private readonly Action _aplicarAparenciaEReconstruir;
    private readonly Action<TimeSpan> _aplicarIntervaloAtualizacao;
    private readonly ContentControl _modulosSlot = new();
    private readonly Action _atualizarTela;
    private readonly GerenciadorAtualizacoes? _atualizacoes;
    private Action? _atualizarVersao;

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

        var preferenciasIniciais = _contexto.ObterPreferencias().Executar();

        var corCombo = Combo(preferenciasIniciais.CorDestaque);
        System.Windows.Automation.AutomationProperties.SetName(corCombo, "Cor de destaque");
        corCombo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            _contexto.DefinirCorDestaque().Executar(new DefinirCorDestaqueComando(ValorEnum<CorDestaque>(corCombo)));
            _aplicarAparenciaEReconstruir();
        });

        var densidadeCombo = Combo(preferenciasIniciais.DensidadeTabela);
        System.Windows.Automation.AutomationProperties.SetName(densidadeCombo, "Densidade das tabelas");
        densidadeCombo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            _contexto.DefinirDensidadeTabela().Executar(new DefinirDensidadeTabelaComando(ValorEnum<DensidadeTabela>(densidadeCombo)));
            _aplicarAparenciaEReconstruir();
        });

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Cor de destaque", corCombo);
        AdicionarCampo(grade, 0, 1, "Densidade da tabela", densidadeCombo);
        var cardAparencia = CardConfiguracao("Aparência", "Cor de destaque e densidade das tabelas.", grade);

        var cardModulos = CardConfiguracao("Módulos", "Quais aparecem na barra lateral, em que ordem e qual abre primeiro.", _modulosSlot);
        // Cadastros de apoio que saíram das telas de leitura: abrem a tela inteira numa janela.
        var cardPessoas = CardConfiguracao("Pessoas da família", "Quem é da família: responsável pelos bens, titular de contas e convênios, dependentes no IR.",
            () => AbrirPaginaEmJanela(pessoas, _contexto));
        var cardCategorias = CardConfiguracao("Categorias", "Categorias e subcategorias dos lançamentos e o grupo de cada uma. Também no \"Mais\" de Lançamentos.",
            () => AbrirPaginaEmJanela(categorias, _contexto));

        var intervaloCombo = Combo(preferenciasIniciais.IntervaloAtualizacao);
        System.Windows.Automation.AutomationProperties.SetName(intervaloCombo, "Intervalo de atualização");
        intervaloCombo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            var atualizado = _contexto.DefinirIntervaloAtualizacao().Executar(new DefinirIntervaloAtualizacaoComando(ValorEnum<IntervaloAtualizacao>(intervaloCombo)));
            _aplicarIntervaloAtualizacao(atualizado.IntervaloComoTimeSpan());
        });
        intervaloCombo.Width = 200;
        intervaloCombo.HorizontalAlignment = HorizontalAlignment.Left;
        var cardAtualizacao = CardConfiguracao("Atualização dos dados na tela", "De quanto em quanto tempo as telas se atualizam sozinhas.", intervaloCombo);

        var cabecalho = CabecalhoTela("Configurações", "Personalize aparência, navegação e comportamento do Assetly.", null);
        cabecalho.Margin = new Thickness(0, 0, 0, 14);

        var cartoes = UiApoio.Coluna(14, CardVersao(preferenciasIniciais.AtualizarAutomaticamente), cardAparencia, cardModulos, cardPessoas, cardCategorias, cardAtualizacao, CardAvisos(), CardServicosOnline(), CardSegundoPlanoPrivacidade(), CardDadosLocais());

        var rolagem = new ScrollViewer { Content = cartoes, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var raiz = new Grid { Margin = UiApoio.MargemPagina };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(cabecalho, 0);
        Grid.SetRow(rolagem, 1);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(rolagem);
        Conteudo = raiz;

        _atualizarTela = () => _modulosSlot.Content = PainelModulos(_contexto.ObterPreferencias().Executar());
        _atualizarTela();
    }

    public void Atualizar() => _atualizarVersao?.Invoke();

    /// <summary>Versão instalada e atualizações do programa: estado atual, verificação manual, reinício
    /// para aplicar uma versão baixada e a opção de desligar a atualização automática.</summary>
    private Border CardVersao(bool automaticaAtiva)
    {
        var recursos = Application.Current.Resources;
        var versao = new TextBlock
        {
            FontFamily = (FontFamily)recursos["FontUi"],
            FontSize = 12,
            Foreground = (Brush)recursos["TextBody"],
            Text = $"Versão instalada: {_atualizacoes?.VersaoAtual ?? "desenvolvimento"}"
        };
        var estado = UiApoio.Texto(string.Empty, 12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);

        var automatica = CaixaMarcacao("Procurar e baixar versões novas automaticamente (ao abrir e a cada 6 horas)", automaticaAtiva);
        automatica.Click += (_, _) => ExecutarComTratamento(() => _contexto.DefinirAtualizacaoAutomatica().Executar(automatica.IsChecked == true));

        var procurar = BotaoSecundario("Procurar atualizações agora", () => { });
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
                procurar.IsEnabled = true;
                _atualizarVersao?.Invoke();
            }
        };

        var reiniciar = new Button { Content = "Reiniciar e atualizar", Style = (Style)recursos["BotaoPrimarioStyle"] };
        reiniciar.Click += (_, _) => ExecutarComTratamento(() => ((App)Application.Current).ConfirmarReinicioParaAtualizar());

        var novidades = BotaoSecundario("Ver versões publicadas", () =>
            Process.Start(new ProcessStartInfo(GerenciadorAtualizacoes.PaginaReleases) { UseShellExecute = true }));

        var botoes = UiApoio.Linha(10, procurar, reiniciar, novidades);
        _atualizarVersao = () =>
        {
            var gerenciador = _atualizacoes;
            estado.Text = gerenciador?.DescricaoEstado() ?? "Atualização automática disponível apenas na versão instalada pelo instalador.";
            var disponivel = gerenciador?.Disponivel == true;
            automatica.IsEnabled = disponivel;
            procurar.IsEnabled = gerenciador is not null && gerenciador.Estado is not (EstadoAtualizacao.Procurando or EstadoAtualizacao.Baixando);
            reiniciar.Visibility = gerenciador?.Estado == EstadoAtualizacao.Pronta ? Visibility.Visible : Visibility.Collapsed;
        };
        _atualizarVersao();

        if (_atualizacoes is not null)
        {
            // O gerenciador vive mais que esta tela (a tela é recriada ao mudar a aparência), então a
            // inscrição é desfeita quando o card sai da árvore visual.
            Action aoMudar = () => _atualizarVersao?.Invoke();
            _atualizacoes.Mudou += aoMudar;
            estado.Unloaded += (_, _) => _atualizacoes.Mudou -= aoMudar;
            estado.Loaded += (_, _) =>
            {
                _atualizacoes.Mudou -= aoMudar;
                _atualizacoes.Mudou += aoMudar;
            };
        }

        return CardConfiguracao("Versão e atualizações", "A versão instalada e a busca de versões novas.", UiApoio.Coluna(10, versao, estado, automatica, botoes));
    }

    private UIElement PainelModulos(ConfiguracaoPreferencias preferencias)
    {
        var linhas = new List<UIElement>();
        var ordem = preferencias.OrdemModulos;
        for (var indice = 0; indice < ordem.Count; indice++)
        {
            linhas.Add(LinhaModulo(preferencias, ordem[indice], indice, ordem.Count));
        }

        var listaModulos = UiApoio.Coluna(8, [.. linhas]);

        var rotuloInicial = new TextBlock { Text = "Módulo inicial ao abrir", Style = (Style)Application.Current.Resources["RotuloKpiStyle"] };
        var comboInicial = ComboModuloInicial(preferencias);
        var blocoInicial = UiApoio.Coluna(6, rotuloInicial, comboInicial);

        var nota = new TextBlock
        {
            Text = "Na barra lateral, os módulos ficam no grupo indicado e a ordem vale dentro de cada grupo. Ordem e visibilidade são aplicadas na hora. O módulo inicial vale a partir da próxima abertura do Assetly. Configurações fica sempre visível.",
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextMuted"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        };

        return UiApoio.Coluna(16, listaModulos, blocoInicial, nota);
    }

    private UIElement LinhaModulo(ConfiguracaoPreferencias preferencias, string titulo, int indice, int total)
    {
        var visivel = !preferencias.ModulosOcultos.Contains(titulo);

        var checkbox = new CheckBox
        {
            Style = (Style)Application.Current.Resources["CheckBoxStyle"],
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
        var grupo = new TextBlock
        {
            Text = TelaPrincipal.GrupoModulo(titulo),
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextMuted"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(checkbox, 0);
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
        var combo = new ComboBox
        {
            Style = (Style)Application.Current.Resources["ComboDialogoStyle"],
            ItemsSource = visiveis,
            SelectedItem = preferencias.ResolverModuloInicial(),
            Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        System.Windows.Automation.AutomationProperties.SetName(combo, "Módulo que abre ao iniciar");
        combo.SelectionChanged += (_, _) => ExecutarComTratamento(() =>
        {
            _contexto.DefinirModuloInicial().Executar(new DefinirModuloInicialComando((string?)combo.SelectedItem));
        });
        return combo;
    }
}
