using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Assetly.Dominio.Preferencias;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Casca da aplicação: sidebar, área de conteúdo, scrim de diálogo, painel de espera das operações em segundo
/// plano e o loop de atualização (intervalo configurável).
/// Não conhece nenhum módulo específico — só monta a lista de <see cref="IModulo"/> e itera sobre
/// ela para desenhar a sidebar, trocar de conteúdo e atualizar os dados. Adicionar um módulo novo
/// é criar uma classe implementando IModulo e adicionar uma linha na lista abaixo.
/// </summary>
internal sealed class TelaPrincipal
{
    private readonly ContextoAplicacao _contexto;
    private readonly Grid _raizComScrim = new();
    private readonly Border _scrim = new();
    private readonly Border _avisoDesfazer = new();
    private readonly TextBlock _textoDesfazer = new();
    private readonly System.Windows.Threading.DispatcherTimer _tempoDesfazer = new() { Interval = TimeSpan.FromSeconds(12) };
    private Guid? _ultimoLote;
    private readonly ContentControl _areaConteudo = new();
    private readonly List<IModulo> _modulos = [];
    private readonly List<ToggleButton> _botoesNavegacao = [];
    private readonly Dictionary<string, ToggleButton> _botoesPorTitulo = [];
    private readonly Dictionary<string, TextBlock> _contadoresNavegacao = [];
    private readonly TextBlock _rodapeBackup = new();
    private readonly Border _pontoBackup = new() { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _painelEspera = new();
    private readonly TextBlock _textoEspera = new();
    private readonly DockPanel _estrutura = new();
    private int _dialogosAbertos;
    private bool _emEspera;
    private bool _atualizando;
    private bool _falhaAtualizacaoNotificada;
    private DispatcherTimer? _atualizacaoTempoReal;
    private IModulo? _moduloVisivel;
    private DateOnly _diaDosAlertas;

    internal UIElement Raiz => _raizComScrim;

    internal UIElement SeloAmbiente { get; }

    internal IReadOnlyList<IModulo> Modulos => _modulos;

    /// <summary>Depois de cada recálculo dos alertas (abertura, alteração de dados, virada do dia) — para as notificações.</summary>
    internal event Action? AlertasAtualizados;

    private ModuloBackup? Backup => _modulos.OfType<ModuloBackup>().FirstOrDefault();

    /// <summary>Sincronização opcional entre computadores (ver ModuloBackup): ao abrir pode receber.</summary>
    internal void SincronizarAoAbrir() => Backup?.SincronizarAoAbrir();

    /// <summary>Antes de fechar: termina a operação em andamento e envia a sincronização; depois chama <paramref name="fechar"/>.</summary>
    internal void FinalizarAntesDeFechar(Action fechar)
    {
        if (Backup is { } backup)
        {
            backup.FinalizarAntesDeFechar(fechar);
        }
        else
        {
            fechar();
        }
    }

    /// <summary>Mostra um módulo mesmo que esteja oculto na barra lateral (usado pelo autoteste).</summary>
    internal void IrPara(string titulo)
    {
        if (_botoesPorTitulo.ContainsKey(titulo))
        {
            IrParaModulo(titulo);
            return;
        }

        SelecionarConteudo(_modulos.First(m => m.Titulo == titulo).Conteudo);
    }

    internal TelaPrincipal(ContextoAplicacao contexto, Action aplicarAparenciaEReconstruir, string? selecaoForcada = null, GerenciadorAtualizacoes? atualizacoes = null)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto), "contexto da aplicação é obrigatório");
        SeloAmbiente = CriarSeloAmbiente();
        JanelaEscura.AlternarScrim = visivel =>
        {
            _dialogosAbertos += visivel ? 1 : -1;
            _scrim.Visibility = _dialogosAbertos > 0 ? Visibility.Visible : Visibility.Collapsed;
        };

        OperacaoEmSegundoPlano.AlternarEspera = AlternarEspera;
        PreferenciasTabelas.Arquivo = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_contexto.Bloqueio.Arquivo)!, "interface.json");

        _modulos.Add(new ModuloPainel(_contexto, IrParaModulo));
        _modulos.Add(new ModuloAgenda(_contexto, IrParaModulo));
        _modulos.Add(new ModuloBens(_contexto));
        _modulos.Add(new ModuloPatrimonio(_contexto));
        _modulos.Add(ModuloFinancas.Criar(_contexto));
        _modulos.Add(ModuloInvestimentos.Criar(_contexto));
        _modulos.Add(new ModuloGarantias(_contexto));
        _modulos.Add(new ModuloManutencoes(_contexto));
        _modulos.Add(new ModuloDocumentos(_contexto));
        _modulos.Add(new ModuloAlertas(_contexto));
        _modulos.Add(new ModuloSaude(_contexto));
        _modulos.Add(new ModuloGastosSaude(_contexto));
        _modulos.Add(new ModuloSaudeFamilia(_contexto));
        _modulos.Add(ModulosVeiculoImovel.Automoveis(_contexto));
        _modulos.Add(ModulosVeiculoImovel.Imoveis(_contexto));
        _modulos.Add(new ModuloBackup(_contexto));

        var titulos = _modulos.Select(modulo => modulo.Titulo).ToList();
        var preferencias = _contexto.SincronizarModulosPreferencias().Executar(titulos);

        _modulos.Add(new ModuloConfiguracoes(_contexto, aplicarAparenciaEReconstruir, AtualizarIntervaloAtualizacao, atualizacoes));

        ConfigurarRaiz(preferencias, selecaoForcada);
        // Também na janela: depois de excluir (a tabela é recarregada) ou de fechar um diálogo, o foco pode ficar na própria
        // janela, fora desta raiz — e aí Ctrl+K e Ctrl+Z não chegavam aqui até o usuário clicar em algo.
        _raizComScrim.PreviewKeyDown += AoTeclar;
        _raizComScrim.Loaded += (_, _) =>
        {
            if (Window.GetWindow(_raizComScrim) is { } janela && !ReferenceEquals(janela, _janela))
            {
                _janela = janela;
                janela.PreviewKeyDown += AoTeclar;
            }
        };
        AtualizarTudo();
        IniciarAtualizacaoTempoReal(preferencias.IntervaloComoTimeSpan());
        _contexto.DadosAlterados += AoAlterarDados;
    }

    private Window? _janela;

    private void AoTeclar(object remetente, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.K && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control && _dialogosAbertos == 0 && !_emEspera)
        {
            e.Handled = true;
            AcoesApoio.ExecutarComTratamento(AbrirBuscaGeral);
        }
        else if (e.Key == System.Windows.Input.Key.Z && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
                 && _dialogosAbertos == 0 && !_emEspera && _ultimoLote is not null && e.OriginalSource is not System.Windows.Controls.Primitives.TextBoxBase)
        {
            e.Handled = true; // nas caixas de texto, Ctrl+Z continua desfazendo a digitação
            AcoesApoio.ExecutarComTratamento(DesfazerUltimaExclusao);
        }
    }

    /// <summary>Reprocessa os alertas automáticos (uma vez, antes de qualquer módulo ler alertas) e
    /// atualiza todos os módulos e contadores da barra lateral.</summary>
    internal void AtualizarTudo()
    {
        if (_atualizando)
        {
            return;
        }

        _atualizando = true;
        try
        {
            var hoje = ContextoApoio.Hoje();
            _contexto.LixeiraBens().EsvaziarVencidos(hoje);
            _contexto.ExclusoesRecentes().EsvaziarVencidas(DateTimeOffset.Now);
            ModuloAgenda.ExportarAutomaticamente(_contexto);
            _contexto.LancarMensalidadesConvenios().Executar(hoje);
            _contexto.GerarAlertasAutomaticos().Executar(hoje);
            _diaDosAlertas = hoje;
            foreach (var modulo in _modulos)
            {
                modulo.Atualizar();
            }

            AtualizarContadoresNavegacao();
        }
        finally
        {
            _atualizando = false;
        }

        AlertasAtualizados?.Invoke();
    }

    private void AoAlterarDados() => AcoesApoio.ExecutarComTratamento(AtualizarTudo);

    /// <summary>Ctrl+K: busca em todos os módulos e leva ao registro escolhido, já selecionado na tabela da tela dele.</summary>
    internal void AbrirBuscaGeral()
    {
        if (BuscaGeralDialogo.Escolher(_contexto) is not { } resultado)
        {
            return;
        }

        var titulo = resultado.Area switch
        {
            Aplicacao.CasoDeUso.AreaBusca.Bem => "Bens",
            Aplicacao.CasoDeUso.AreaBusca.Garantia => "Garantias",
            Aplicacao.CasoDeUso.AreaBusca.Manutencao => "Manutenções",
            Aplicacao.CasoDeUso.AreaBusca.Documento => "Documentos",
            Aplicacao.CasoDeUso.AreaBusca.Alerta => "Alertas",
            Aplicacao.CasoDeUso.AreaBusca.Convenio => "Convênios",
            Aplicacao.CasoDeUso.AreaBusca.GastoSaude => "Gastos de saúde",
            Aplicacao.CasoDeUso.AreaBusca.Imovel => ModulosVeiculoImovel.TituloImoveis,
            Aplicacao.CasoDeUso.AreaBusca.ContaFinanceira or Aplicacao.CasoDeUso.AreaBusca.Lancamento or Aplicacao.CasoDeUso.AreaBusca.Emprestimo => FinancasApoio.TituloModulo,
            Aplicacao.CasoDeUso.AreaBusca.Investimento => ModuloInvestimentos.Titulo,
            Aplicacao.CasoDeUso.AreaBusca.Despesa when _contexto.RepositorioVeiculo.BuscarPorBem(resultado.BemId) is null => ModulosVeiculoImovel.TituloImoveis,
            _ => ModulosVeiculoImovel.TituloAutomoveis
        };
        IrPara(titulo);
        _modulos.First(m => m.Titulo == titulo).Localizar(resultado.Chave);
    }

    /// <summary>Para o timer de atualização antes desta instância ser descartada — chamado pelo App
    /// ao reconstruir a janela após uma troca de aparência, para não deixar dois timers rodando.</summary>
    internal void Encerrar()
    {
        _atualizacaoTempoReal?.Stop();
        _contexto.DadosAlterados -= AoAlterarDados;
        if (_janela is not null)
        {
            _janela.PreviewKeyDown -= AoTeclar; // a tela é recriada ao trocar a aparência: sem isto, o atalho rodaria duas vezes
        }
    }

    internal void AtualizarIntervaloAtualizacao(TimeSpan intervalo)
    {
        if (_atualizacaoTempoReal is not null)
        {
            _atualizacaoTempoReal.Interval = intervalo;
        }
    }

    private void IniciarAtualizacaoTempoReal(TimeSpan intervalo)
    {
        _atualizacaoTempoReal = new DispatcherTimer { Interval = intervalo };
        _atualizacaoTempoReal.Tick += (_, _) => AtualizarPorTemporizador();
        _atualizacaoTempoReal.Start();
    }

    /// <summary>Ciclo automático, leve: os dados só mudam por ação do usuário ou por uma sincronização recebida —
    /// e as duas já atualizam tudo na hora (<see cref="ContextoAplicacao.DadosAlterados"/>). Aqui só o módulo visível
    /// é redesenhado; os alertas são refeitos e todos os módulos recarregados apenas na virada do dia (prazos mudam
    /// com a data). Também dispara o backup automático e o envio da sincronização, em segundo plano.
    /// <para>Não atualiza por trás de um diálogo aberto ou de uma operação em andamento e, se a atualização falhar
    /// (ex.: banco bloqueado por outro programa), avisa uma única vez — sem empilhar uma janela de erro a cada ciclo —
    /// e registra as falhas seguintes no log até a próxima atualização bem-sucedida.</para></summary>
    private void AtualizarPorTemporizador()
    {
        if (_dialogosAbertos > 0 || _emEspera)
        {
            return;
        }

        try
        {
            if (ContextoApoio.Hoje() != _diaDosAlertas)
            {
                AtualizarTudo();
            }
            else
            {
                _moduloVisivel?.Atualizar();
            }

            Backup?.ExecutarTarefasPeriodicas();
            CotacoesApoio.ObterSeDevida(_contexto);
            ServicosOnlineApoio.ObterDevidos(_contexto);
            IndexarDocumentos();
            _falhaAtualizacaoNotificada = false;
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException)
        {
            RegistroErros.Registrar("Falha na atualização automática", excecao);
            if (!_falhaAtualizacaoNotificada)
            {
                _falhaAtualizacaoNotificada = true;
                DialogoApoio.MostrarErro(excecao);
            }
        }
    }

    private void ConfigurarRaiz(ConfiguracaoPreferencias preferencias, string? selecaoForcada)
    {
        var recursos = Application.Current.Resources;
        var navegacao = NavegacaoLateral(preferencias, selecaoForcada);
        DockPanel.SetDock(navegacao, Dock.Left);
        _estrutura.Background = (Brush)recursos["BgSidebar"];
        _estrutura.Children.Add(navegacao);
        _estrutura.Children.Add(new Border
        {
            Background = (Brush)recursos["BgBase"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(1, 1, 0, 0),
            CornerRadius = new CornerRadius(14, 0, 0, 0),
            Child = _areaConteudo
        });
        // Algarismos tabulares em todo o conteúdo: valores e datas alinham em coluna sem fonte monoespaçada.
        System.Windows.Documents.Typography.SetNumeralAlignment(_raizComScrim, FontNumeralAlignment.Tabular);
        System.Windows.Documents.TextElement.SetForeground(_raizComScrim, (Brush)recursos["TextBody"]); // a janela já faz isso; aqui vale também para o autoteste, que desenha a raiz sem janela

        _scrim.Background = (Brush)recursos["DialogScrim"];
        _scrim.Visibility = Visibility.Collapsed;
        _scrim.IsHitTestVisible = false;

        _raizComScrim.Children.Add(_estrutura);
        _raizComScrim.Children.Add(_scrim);
        _raizComScrim.Children.Add(CriarAvisoDesfazer(recursos));
        _raizComScrim.Children.Add(CriarPainelEspera(recursos));
    }

    /// <summary>Aviso no rodapé logo depois de uma exclusão: "Excluído — ... · Desfazer". Some sozinho; Ctrl+Z e a Lixeira
    /// continuam desfazendo depois.</summary>
    private Border CriarAvisoDesfazer(ResourceDictionary recursos)
    {
        _textoDesfazer.FontSize = 13;
        _textoDesfazer.Foreground = (Brush)recursos["TextTitle"];
        _textoDesfazer.VerticalAlignment = VerticalAlignment.Center;
        _textoDesfazer.TextTrimming = TextTrimming.CharacterEllipsis;
        _textoDesfazer.MaxWidth = 520;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_textoDesfazer, System.Windows.Automation.AutomationLiveSetting.Polite);
        var desfazer = AcoesApoio.BotaoSecundario("Desfazer (Ctrl+Z)", DesfazerUltimaExclusao);
        _avisoDesfazer.Style = (Style)recursos["CardPanelStyle"];
        _avisoDesfazer.Padding = new Thickness(18, 10, 10, 10);
        _avisoDesfazer.HorizontalAlignment = HorizontalAlignment.Center;
        _avisoDesfazer.VerticalAlignment = VerticalAlignment.Bottom;
        _avisoDesfazer.Margin = new Thickness(0, 0, 0, 24);
        _avisoDesfazer.Effect = (System.Windows.Media.Effects.Effect)recursos["SombraSuspensa"]; // fica sobre o rodapé da tabela: a sombra o destaca
        _avisoDesfazer.Visibility = Visibility.Collapsed;
        _avisoDesfazer.Child = UiApoio.Linha(14, _textoDesfazer, desfazer);
        _tempoDesfazer.Tick += (_, _) =>
        {
            _tempoDesfazer.Stop();
            _avisoDesfazer.Visibility = Visibility.Collapsed;
        };
        ExclusaoApoio.AoExcluir = (descricao, lote) =>
        {
            _ultimoLote = lote;
            _textoDesfazer.Text = $"Excluído — {descricao}";
            _avisoDesfazer.Visibility = Visibility.Visible;
            _tempoDesfazer.Stop();
            _tempoDesfazer.Start();
        };
        return _avisoDesfazer;
    }

    private bool _indexando;

    /// <summary>Aos poucos (alguns documentos por ciclo, em segundo plano), lê o texto de dentro dos documentos para a busca.</summary>
    private void IndexarDocumentos()
    {
        if (_indexando || OperacaoEmSegundoPlano.EmAndamento)
        {
            return;
        }

        _indexando = true;
        var indice = _contexto.IndiceDocumentos();
        OperacaoEmSegundoPlano.Silenciosa(() =>
        {
            try
            {
                return indice.IndexarProximos(5);
            }
            finally
            {
                _indexando = false; // mesmo se a leitura falhar, o próximo ciclo tenta de novo
            }
        }, _ => { });
    }

    private void DesfazerUltimaExclusao()
    {
        _tempoDesfazer.Stop();
        _avisoDesfazer.Visibility = Visibility.Collapsed;
        if (_ultimoLote is { } lote)
        {
            _ultimoLote = null;
            ExclusaoApoio.Desfazer(_contexto, lote);
        }
    }

    /// <summary>Painel por cima de tudo enquanto uma operação pedida pelo usuário roda em segundo plano: a janela
    /// continua respondendo (move, redesenha), mas não aceita cliques nem teclas até a operação terminar.</summary>
    private Border CriarPainelEspera(ResourceDictionary recursos)
    {
        _textoEspera.FontSize = 13;
        _textoEspera.Foreground = (Brush)recursos["TextTitle"];
        _textoEspera.TextWrapping = TextWrapping.Wrap;
        _textoEspera.TextAlignment = TextAlignment.Center;
        var barra = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 4,
            Margin = new Thickness(0, 14, 0, 0),
            BorderThickness = new Thickness(0),
            Foreground = (Brush)recursos["AccentPrimary"],
            Background = (Brush)recursos["BgSurface2"]
        };
        var detalhe = UiApoio.Texto("Isso pode levar alguns instantes se houver muitos documentos.", 11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
        detalhe.Margin = new Thickness(0, 10, 0, 0);
        detalhe.HorizontalAlignment = HorizontalAlignment.Center;
        var cartao = new Border
        {
            Style = (Style)recursos["CardPanelStyle"],
            Padding = new Thickness(28, 22, 28, 22),
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = UiApoio.Coluna(0, _textoEspera, barra, detalhe)
        };
        _painelEspera.Background = (Brush)recursos["DialogScrim"];
        _painelEspera.Visibility = Visibility.Collapsed;
        _painelEspera.Child = cartao;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_textoEspera, System.Windows.Automation.AutomationLiveSetting.Polite);
        return _painelEspera;
    }

    private void AlternarEspera(string? mensagem)
    {
        _emEspera = mensagem is not null;
        _textoEspera.Text = mensagem ?? string.Empty;
        _painelEspera.Visibility = _emEspera ? Visibility.Visible : Visibility.Collapsed;
        _estrutura.IsEnabled = !_emEspera;
    }

    private Border CriarSeloAmbiente()
    {
        var recursos = Application.Current.Resources;
        var prefixo = _contexto.AmbienteTeste ? "StatusAviso" : "StatusOk";

        var ponto = new Border
        {
            Width = 5,
            Height = 5,
            CornerRadius = new CornerRadius(2.5),
            Background = (Brush)recursos[prefixo + "Border"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var texto = new TextBlock
        {
            Text = _contexto.RotuloAmbiente.ToUpperInvariant(),
            FontFamily = (FontFamily)recursos["FontUi"],
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)recursos[prefixo + "Text"],
            VerticalAlignment = VerticalAlignment.Center
        };

        return new Border { Child = UiApoio.Linha(6, ponto, texto), VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>Grupo de cada módulo na barra lateral. Dentro do grupo vale a ordem escolhida em Configurações.</summary>
    internal static string GrupoModulo(string titulo) => titulo switch
    {
        "Painel" or ModuloAgenda.TituloModulo or "Alertas" => "Início",
        FinancasApoio.TituloModulo or "Investimentos" => "Dinheiro",
        "Convênios" or "Gastos de saúde" or ModuloSaudeFamilia.TituloModulo => "Saúde",
        "Backup" or "Configurações" => "Sistema",
        _ => "Patrimônio"
    };

    private static readonly string[] OrdemGrupos = ["Início", "Patrimônio", "Dinheiro", "Saúde"];

    private UIElement NavegacaoLateral(ConfiguracaoPreferencias preferencias, string? selecaoForcada)
    {
        var recursos = Application.Current.Resources;

        var modulosPorTitulo = _modulos.ToDictionary(modulo => modulo.Titulo);
        var visiveisNaOrdem = preferencias.OrdemModulos
            .Where(titulo => !preferencias.ModulosOcultos.Contains(titulo))
            .Select(titulo => modulosPorTitulo[titulo])
            .ToList();

        var grupos = new StackPanel();
        foreach (var grupo in OrdemGrupos)
        {
            var doGrupo = visiveisNaOrdem.Where(m => GrupoModulo(m.Titulo) == grupo).ToList();
            if (doGrupo.Count == 0)
            {
                continue;
            }

            grupos.Children.Add(new TextBlock { Text = grupo, Style = (Style)recursos["GrupoMenuLateralStyle"] });
            foreach (var modulo in doGrupo)
            {
                grupos.Children.Add(RegistrarBotao(modulo));
            }
        }

        // Backup (se visível) e Configurações ficam fixos no rodapé, junto do estado dos dados.
        var sistema = new StackPanel();
        foreach (var modulo in visiveisNaOrdem.Where(m => GrupoModulo(m.Titulo) == "Sistema").Append(modulosPorTitulo["Configurações"]))
        {
            sistema.Children.Add(RegistrarBotao(modulo));
        }

        var paraSidebar = _botoesPorTitulo.Keys.Select(titulo => modulosPorTitulo[titulo]).ToList();
        var tituloSelecionado = selecaoForcada ?? preferencias.ResolverModuloInicial();
        var moduloSelecionado = tituloSelecionado is not null && _botoesPorTitulo.ContainsKey(tituloSelecionado)
            ? modulosPorTitulo[tituloSelecionado]
            : paraSidebar[0];
        _botoesPorTitulo[moduloSelecionado.Titulo].IsChecked = true;
        SelecionarConteudo(moduloSelecionado.Conteudo);

        // Uma linha só (ponto na cor da situação + texto): a lateral precisa caber inteira numa tela de ~770 px.
        _rodapeBackup.VerticalAlignment = VerticalAlignment.Center;
        var estadoDados = UiApoio.LinhaComCrescimento(8, _pontoBackup, _rodapeBackup);
        estadoDados.ToolTip = "Seus dados ficam só neste computador; o backup é a cópia de segurança.";
        estadoDados.Background = Brushes.Transparent;
        var conteudoRodape = UiApoio.Coluna(0, sistema, estadoDados);
        estadoDados.Margin = new Thickness(16, 8, 8, 0); // depois de Coluna, que zera a margem dos filhos
        var rodape = new Border
        {
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 6, 0, 10),
            Child = conteudoRodape
        };
        DockPanel.SetDock(rodape, Dock.Bottom);

        var buscar = BotaoBusca(recursos);
        DockPanel.SetDock(buscar, Dock.Top);

        // A lista rola quando não cabe na altura (janela pequena); busca e rodapé ficam sempre fixos.
        var listaRolavel = new ScrollViewer
        {
            Content = grupos,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Margin = new Thickness(0, 2, 0, 8)
        };
        var menu = new DockPanel { Width = 224, LastChildFill = true };
        menu.Children.Add(buscar);
        menu.Children.Add(rodape);
        menu.Children.Add(listaRolavel);

        return new Border { Padding = new Thickness(10, 10, 10, 0), Child = menu };
    }

    private ToggleButton RegistrarBotao(IModulo modulo)
    {
        var botao = BotaoNavegacao(modulo);
        _botoesNavegacao.Add(botao);
        _botoesPorTitulo[modulo.Titulo] = botao;
        return botao;
    }

    /// <summary>Atalho visível para a busca geral, com cara de campo de busca (Ctrl+K).</summary>
    private Button BotaoBusca(ResourceDictionary recursos)
    {
        var lupa = new TextBlock
        {
            Text = "\uE721",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 13,
            Foreground = (Brush)recursos["TextMuted"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var texto = new TextBlock { Text = "Buscar em tudo", FontWeight = FontWeights.Normal, Foreground = (Brush)recursos["TextMuted"], VerticalAlignment = VerticalAlignment.Center };
        var tecla = new Border
        {
            BorderBrush = (Brush)recursos["InputBorder"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 0, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Ctrl K", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)recursos["TextMuted"] }
        };
        var grade = UiApoio.LinhaComCrescimento(9, lupa, texto);
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(tecla, 2);
        grade.Children.Add(tecla);

        var buscar = new Button
        {
            Style = (Style)recursos["BotaoSecundarioStyle"],
            Background = (Brush)recursos["InputBg"],
            Content = grade,
            Height = 34,
            Padding = new Thickness(11, 0, 7, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = "Busca em bens, garantias, manutenções, documentos, alertas, saúde, veículos, imóveis e contas (Ctrl+K)"
        };
        System.Windows.Automation.AutomationProperties.SetName(buscar, "Buscar em tudo");
        buscar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(AbrirBuscaGeral);
        return buscar;
    }

    /// <summary>Ícone (fonte de símbolos do Windows) de cada módulo na barra lateral.</summary>
    private static string GlifoModulo(string titulo) => titulo switch
    {
        "Painel" => "\uECA5",
        "Agenda" => "\uE787",
        "Bens" => "\uE7B8",
        "Patrimônio" => "\uE9D2",
        "Finanças" => "\uE825",
        "Investimentos" => "\uEAFC",
        "Garantias" => "\uEA18",
        "Manutenções" => "\uE90F",
        "Documentos" => "\uE8A5",
        "Alertas" => "\uEA8F",
        "Convênios" => "\uE95E",
        "Gastos de saúde" => "\uE8C7",
        "Automóveis" => "\uE804",
        "Imóveis" => "\uE80F",
        "Backup" => "\uE81C",
        "Saúde da família" => "\uE716",
        "Configurações" => "\uE713",
        _ => "\uE7C3"
    };

    private ToggleButton BotaoNavegacao(IModulo modulo)
    {
        var recursos = Application.Current.Resources;
        var icone = new TextBlock
        {
            Text = GlifoModulo(modulo.Titulo),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 15,
            Width = 18,
            TextAlignment = TextAlignment.Center,
            Foreground = (Brush)recursos["SidebarIconNormal"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 11, 0)
        };

        var titulo = new TextBlock { Text = modulo.Titulo, Style = (Style)recursos["ItemMenuLateralTextoStyle"], VerticalAlignment = VerticalAlignment.Center };

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(icone, 0);
        Grid.SetColumn(titulo, 1);
        grade.Children.Add(icone);
        grade.Children.Add(titulo);

        if (modulo.ComContador)
        {
            // Pílula de pendências: some quando não há nada a fazer no módulo (ver AtualizarContadoresNavegacao).
            var contador = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var pilula = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 0, 6, 1),
                MinWidth = 20,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = contador
            };
            contador.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(pilula, 2);
            grade.Children.Add(pilula);
            _contadoresNavegacao[modulo.Titulo] = contador;
        }

        var botao = new ToggleButton
        {
            Style = (Style)recursos["SidebarItemStyle"],
            Content = grade,
            Margin = new Thickness(0, 0, 0, 1),
            ToolTip = modulo.Descricao
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, modulo.Titulo);

        void AtualizarEstadoVisual()
        {
            var selecionado = botao.IsChecked == true;
            icone.Foreground = (Brush)recursos[selecionado ? "SidebarIconSelected" : "SidebarIconNormal"];
            titulo.Foreground = (Brush)recursos[selecionado ? "TextTitle" : "TextSecondary"];
            titulo.FontWeight = selecionado ? FontWeights.SemiBold : FontWeights.Normal;
        }

        botao.Checked += (_, _) => AtualizarEstadoVisual();
        botao.Unchecked += (_, _) => AtualizarEstadoVisual();
        AtualizarEstadoVisual();

        botao.Click += (_, _) =>
        {
            if (botao.IsChecked != true)
            {
                botao.IsChecked = true;
                return;
            }

            SelecionarPorBotao(botao, modulo.Conteudo);
        };
        return botao;
    }

    private void SelecionarPorBotao(ToggleButton botao, UIElement conteudo)
    {
        foreach (var outro in _botoesNavegacao)
        {
            if (!ReferenceEquals(outro, botao))
            {
                outro.IsChecked = false;
            }
        }

        SelecionarConteudo(conteudo);
    }

    private void IrParaModulo(string titulo)
    {
        if (!_botoesPorTitulo.TryGetValue(titulo, out var botao) || botao.IsChecked == true)
        {
            return;
        }

        var modulo = _modulos.First(m => m.Titulo == titulo);
        botao.IsChecked = true;
        SelecionarPorBotao(botao, modulo.Conteudo);
    }

    /// <summary>O contador de cada módulo mostra o que pede ação nele (alertas abertos que se resolvem ali), em vermelho se
    /// algum é crítico, e some quando não há nada — o total de registros fica na dica do botão. Antes, a maioria contava o
    /// total e só Alertas contava pendências, com o mesmo visual.</summary>
    private void AtualizarContadoresNavegacao()
    {
        var recursos = Application.Current.Resources;
        var veiculos = _contexto.ListarVeiculos().Executar().Select(v => v.BemId).ToHashSet();
        var imoveis = _contexto.ListarImoveis().Executar().Select(i => i.BemId).ToHashSet();
        var pendentes = _contexto.ListarAlertas().Executar().Where(a => a.EstaAcionavel()).ToList();
        var porModulo = pendentes.ToLookup(a => ModuloDoAlerta.Titulo(a, veiculos, imoveis));
        var financeiras = _contexto.PlanejamentoFinanceiro().Pendencias(DateOnly.FromDateTime(DateTime.Now));

        foreach (var modulo in _modulos.Where(m => m.ComContador))
        {
            if (_botoesPorTitulo.TryGetValue(modulo.Titulo, out var botao))
            {
                botao.ToolTip = $"{modulo.Descricao} · {modulo.Contador} cadastrado{(modulo.Contador == 1 ? "" : "s")}";
            }

            if (!_contadoresNavegacao.TryGetValue(modulo.Titulo, out var contador))
            {
                continue;
            }

            var alertas = modulo.Titulo == "Alertas" ? pendentes : porModulo[modulo.Titulo].ToList();
            var quantidade = alertas.Count;
            var critico = alertas.Any(a => a.Severidade == Dominio.Alerta.SeveridadeAlerta.Critico);
            if (modulo.Titulo == FinancasApoio.TituloModulo)
            {
                quantidade += financeiras.Count;
                critico |= financeiras.Any(p => p.Critico);
            }

            contador.Text = quantidade.ToString();
            contador.Foreground = (Brush)recursos[critico ? "StatusPerigoText" : "StatusAvisoText"];
            var pilula = (Border)contador.Parent;
            pilula.Background = (Brush)recursos[critico ? "StatusPerigoBg" : "StatusAvisoBg"];
            pilula.Visibility = quantidade == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (botao is not null)
            {
                System.Windows.Automation.AutomationProperties.SetHelpText(botao, quantidade == 0 ? "nada pendente" : $"{quantidade} pendência(s)");
            }
        }

        var ultimo = _contexto.ObterConfiguracaoBackup().Executar().UltimoBackupEm;
        var dias = ultimo is null ? -1 : (int)(DateTimeOffset.Now - ultimo.Value).TotalDays;
        _rodapeBackup.Text = ultimo is null ? "nenhum backup ainda" : dias == 0 ? "último backup hoje" : dias == 1 ? "último backup ontem" : $"último backup há {dias} dias";
        _rodapeBackup.FontSize = 11.5;
        var atrasado = ultimo is null || dias > Aplicacao.CasoDeUso.LembreteBackup.DiasSemBackup;
        _rodapeBackup.Foreground = (Brush)recursos[atrasado ? "StatusAvisoText" : "TextMuted"];
        _pontoBackup.Background = (Brush)recursos[atrasado ? "StatusAvisoBorder" : "StatusOkBorder"];
    }

    /// <summary>Troca o conteúdo e leva o foco do teclado para ele — sem isso o foco ficava no botão
    /// da barra lateral e os atalhos do módulo (Ctrl+N, Ctrl+F, F2, Delete) não respondiam até o
    /// usuário clicar dentro da tela.</summary>
    private void SelecionarConteudo(UIElement conteudo)
    {
        _areaConteudo.Content = conteudo;
        _moduloVisivel = _modulos.FirstOrDefault(modulo => ReferenceEquals(modulo.Conteudo, conteudo));
        if (conteudo.Focusable)
        {
            conteudo.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => conteudo.Focus());
        }
    }
}
