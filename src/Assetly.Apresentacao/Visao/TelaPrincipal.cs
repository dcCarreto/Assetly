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
    private Border _avisoDesfazer = new();
    private readonly TextBlock _textoDesfazer = new();
    private readonly System.Windows.Threading.DispatcherTimer _tempoDesfazer = new() { Interval = TimeSpan.FromSeconds(12) };
    private Guid? _ultimoLote;
    private readonly ContentControl _areaConteudo = new();
    private readonly List<IModulo> _modulos = [];
    private readonly List<ToggleButton> _botoesNavegacao = [];
    private readonly Dictionary<string, ToggleButton> _botoesPorTitulo = [];
    private readonly Dictionary<string, TextBlock> _contadoresNavegacao = [];
    private readonly TextBlock _rodapeBackup = new();
    private readonly Border _pontoBackup = new() { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _barraLateral = new();
    private readonly List<ItemNavegacao> _itensNavegacao = [];
    private readonly List<UIElement> _somenteLarga = [];
    private readonly List<UIElement> _somenteTrilho = [];
    private bool? _emTrilho;
    private readonly ModuloBens _bens;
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

    /// <summary>Leva ao módulo (e à aba) de um título: de módulo, de aba ou um nome antigo, de antes do agrupamento em 9 módulos
    /// (o Painel, a Agenda e os alertas ainda falam "Garantias", "Alertas", "Automóveis"). Mostra o módulo mesmo que esteja oculto
    /// na barra lateral (Ctrl+K e o autoteste).</summary>
    internal void IrPara(string titulo)
    {
        if (Resolver(titulo) is not { } alvo)
        {
            return;
        }

        if (_botoesPorTitulo.TryGetValue(alvo.Modulo.Titulo, out var botao))
        {
            botao.IsChecked = true;
            SelecionarPorBotao(botao, alvo.Modulo.Conteudo);
        }
        else
        {
            SelecionarPorBotao(null, alvo.Modulo.Conteudo);
        }

        if (alvo.Pagina is not null)
        {
            ((ModuloComAbas)alvo.Modulo).MostrarPagina(alvo.Pagina);
        }
    }

    private static readonly Dictionary<string, string> NomesAntigos = new()
    {
        ["Alertas"] = "Pendências",
        ["Gastos de saúde"] = "Gastos",
        [ModuloSaudeFamilia.TituloModulo] = "Compromissos",
        ["Automóveis"] = ModulosVeiculoImovel.TituloAutomoveis,
        ["Cartões"] = "Contas e cartões"
    };

    /// <summary>O módulo de um título e, quando ele é o nome de uma aba (ou a aba que tem o nome do próprio módulo, como Bens › Bens), a aba.</summary>
    private (IModulo Modulo, IPagina? Pagina)? Resolver(string titulo)
    {
        titulo = NomesAntigos.GetValueOrDefault(titulo, titulo);
        if (_modulos.FirstOrDefault(m => m.Titulo == titulo) is { } modulo)
        {
            return (modulo, (modulo as ModuloComAbas)?.Paginas.FirstOrDefault(p => p.Titulo == titulo));
        }

        foreach (var abas in _modulos.OfType<ModuloComAbas>())
        {
            if (abas.Paginas.FirstOrDefault(p => p.Titulo == titulo) is { } pagina)
            {
                return (abas, pagina);
            }
        }

        return null;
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

        // 9 módulos (mais Backup e Configurações): o que sempre pertence a outro vira aba dele.
        _bens = new ModuloBens(_contexto) { Navegar = IrPara };
        var agenda = new ModuloAgenda(_contexto, IrPara);
        var compromissos = new ModuloSaudeFamilia(_contexto);
        _modulos.Add(new ModuloPainel(_contexto, IrPara));
        _modulos.Add(new ModuloComAbas(ModuloAgenda.TituloModulo, "Prazos e pendências", () => agenda.Contador, agenda, new ModuloAlertas(_contexto)));
        _modulos.Add(new ModuloPatrimonio(_contexto, IrPara));
        _modulos.Add(new ModuloComAbas("Bens", "Inventário, garantias, manutenções e documentos", () => _bens.Contador,
            _bens, new ModuloGarantias(_contexto), new ModuloManutencoes(_contexto), new ModuloDocumentos(_contexto)));
        _modulos.Add(ModulosVeiculoImovel.Automoveis(_contexto));
        _modulos.Add(ModulosVeiculoImovel.Imoveis(_contexto));
        _modulos.Add(ModuloFinancas.Criar(_contexto, IrPara));
        _modulos.Add(ModuloInvestimentos.Criar(_contexto));
        _modulos.Add(new ModuloComAbas("Saúde", "Compromissos, gastos e convênios", () => compromissos.Contador,
            compromissos, new ModuloGastosSaude(_contexto), new ModuloSaude(_contexto)));
        _modulos.Add(new ModuloBackup(_contexto));

        var titulos = _modulos.Select(modulo => modulo.Titulo).ToList();
        var preferencias = _contexto.SincronizarModulosPreferencias().Executar(titulos);

        _modulos.Add(new ModuloConfiguracoes(_contexto, aplicarAparenciaEReconstruir, AtualizarIntervaloAtualizacao,
            new PaginaPessoas(_contexto, _bens), new PaginaCategorias(_contexto), atualizacoes));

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

        // Pessoa da família: mora em Configurações, então a busca abre a ficha dela direto.
        if (resultado.Area == Aplicacao.CasoDeUso.AreaBusca.Bem && _contexto.RepositorioBem.BuscarPorId(resultado.BemId) is { Tipo: Dominio.Bem.TipoBem.Pessoa } pessoa)
        {
            _bens.AbrirFicha(pessoa);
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
        Resolver(titulo)?.Modulo.Localizar(resultado.Chave);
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
        _estrutura.Children.Add(new Border { Background = (Brush)recursos["Ink1"], Child = _areaConteudo });
        // Abaixo de 1180 px a barra lateral vira o trilho de ícones de 64 px.
        _raizComScrim.SizeChanged += (_, e) => AplicarTrilho(e.NewSize.Width < (double)recursos["SidebarRailBreakpoint"]);
        // Algarismos tabulares em todo o conteúdo: valores e datas alinham em coluna sem fonte monoespaçada.
        System.Windows.Documents.Typography.SetNumeralAlignment(_raizComScrim, FontNumeralAlignment.Tabular);
        System.Windows.Documents.TextElement.SetForeground(_raizComScrim, (Brush)recursos["TextBody"]); // a janela já faz isso; aqui vale também para o autoteste, que desenha a raiz sem janela

        _scrim.Background = (Brush)recursos["DialogScrim"];
        _scrim.Visibility = Visibility.Collapsed;
        _scrim.IsHitTestVisible = false;

        _raizComScrim.Children.Add(_estrutura);
        _raizComScrim.Children.Add(_scrim);
        _raizComScrim.Children.Add(CriarAvisoDesfazer());
        _raizComScrim.Children.Add(CriarPainelEspera(recursos));
    }

    /// <summary>Toast no rodapé logo depois de uma exclusão: "Garantia: ... foi para a lixeira · Desfazer · Ctrl Z". Some sozinho;
    /// Ctrl+Z e a Lixeira continuam desfazendo depois.</summary>
    private Border CriarAvisoDesfazer()
    {
        _textoDesfazer.MaxWidth = 520;
        _avisoDesfazer = EstadosApoio.Toast(_textoDesfazer, DesfazerUltimaExclusao);
        _avisoDesfazer.MinWidth = 380;
        _avisoDesfazer.HorizontalAlignment = HorizontalAlignment.Center;
        _avisoDesfazer.VerticalAlignment = VerticalAlignment.Bottom;
        _avisoDesfazer.Margin = new Thickness(0, 0, 0, 24);
        _avisoDesfazer.Visibility = Visibility.Collapsed;
        _tempoDesfazer.Tick += (_, _) =>
        {
            _tempoDesfazer.Stop();
            _avisoDesfazer.Visibility = Visibility.Collapsed;
        };
        ExclusaoApoio.AoExcluir = (descricao, lote) =>
        {
            _ultimoLote = lote;
            _textoDesfazer.Text = $"{descricao} foi para a lixeira";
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

    /// <summary>Grupo de cada módulo na barra lateral ("" = o primeiro, sem rótulo). Dentro do grupo vale a ordem escolhida em Configurações.</summary>
    internal static string GrupoModulo(string titulo) => titulo switch
    {
        "Painel" or ModuloAgenda.TituloModulo => "",
        FinancasApoio.TituloModulo or "Investimentos" => "Dinheiro",
        "Saúde" => "Família",
        "Backup" or "Configurações" => "Sistema",
        _ => "Patrimônio"
    };

    private static readonly string[] OrdemGrupos = ["", "Patrimônio", "Dinheiro", "Família"];

    private sealed record ItemNavegacao(FrameworkElement Icone, TextBlock Titulo, Border? Selo, FrameworkElement Linha);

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

            if (grupo.Length > 0)
            {
                // No trilho o rótulo dá lugar a uma divisória fina.
                var rotulo = new TextBlock { Text = grupo, Style = (Style)recursos["GrupoMenuLateralStyle"] };
                var divisoria = new Border { Height = 1, Background = (Brush)recursos["Line"], Margin = new Thickness(8, 10, 8, 10), Visibility = Visibility.Collapsed };
                _somenteLarga.Add(rotulo);
                _somenteTrilho.Add(divisoria);
                grupos.Children.Add(rotulo);
                grupos.Children.Add(divisoria);
            }

            foreach (var modulo in doGrupo)
            {
                grupos.Children.Add(RegistrarBotao(modulo));
            }
        }

        // Backup (se visível) e Configurações ficam fixos no rodapé, junto do estado do backup.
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

        // "● Nenhum backup ainda": vermelho sem backup ou com backup antigo, verde em dia.
        _rodapeBackup.VerticalAlignment = VerticalAlignment.Center;
        _rodapeBackup.FontSize = 12;
        _rodapeBackup.TextTrimming = TextTrimming.CharacterEllipsis;
        var estadoDados = UiApoio.LinhaComCrescimento(8, _pontoBackup, _rodapeBackup);
        estadoDados.ToolTip = "Seus dados ficam só neste computador; o backup é a cópia de segurança.";
        estadoDados.Background = Brushes.Transparent;
        estadoDados.Margin = new Thickness(10, 8, 10, 2);
        _somenteLarga.Add(estadoDados);
        var rodape = new Border
        {
            BorderBrush = (Brush)recursos["LineSoft"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 10, 0, 0),
            Child = new StackPanel { Children = { sistema, estadoDados } }
        };
        DockPanel.SetDock(rodape, Dock.Bottom);

        var buscar = BotaoBusca(recursos);
        var buscarTrilho = BotaoBuscaTrilho(recursos);
        _somenteLarga.Add(buscar);
        _somenteTrilho.Add(buscarTrilho);
        var topo = new StackPanel { Children = { buscar, buscarTrilho } };
        DockPanel.SetDock(topo, Dock.Top);

        // A lista rola quando não cabe na altura (janela pequena); busca e rodapé ficam sempre fixos.
        var listaRolavel = new ScrollViewer
        {
            Content = grupos,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Margin = new Thickness(0, 0, 0, 8)
        };
        var menu = new DockPanel { LastChildFill = true };
        menu.Children.Add(topo);
        menu.Children.Add(rodape);
        menu.Children.Add(listaRolavel);

        _barraLateral.Background = (Brush)recursos["Ink0"];
        _barraLateral.BorderBrush = (Brush)recursos["LineSoft"];
        _barraLateral.BorderThickness = new Thickness(0, 0, 1, 0);
        _barraLateral.Padding = new Thickness(12, 8, 12, 12);
        _barraLateral.Child = menu;
        AplicarTrilho(false);
        return _barraLateral;
    }

    /// <summary>Barra de 232 px com nomes ou trilho de 64 px só com ícones (o número de vencidos fica no canto do ícone e o nome
    /// na dica). Some: busca larga, rótulos dos grupos e a linha do backup; aparece: a lupa e as divisórias.</summary>
    private void AplicarTrilho(bool trilho)
    {
        if (_emTrilho == trilho)
        {
            return;
        }

        _emTrilho = trilho;
        var recursos = Application.Current.Resources;
        _barraLateral.Width = (double)recursos[trilho ? "SidebarRailWidth" : "SidebarWidth"];
        foreach (var elemento in _somenteLarga)
        {
            elemento.Visibility = trilho ? Visibility.Collapsed : Visibility.Visible;
        }

        foreach (var elemento in _somenteTrilho)
        {
            elemento.Visibility = trilho ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var item in _itensNavegacao)
        {
            item.Titulo.Visibility = trilho ? Visibility.Collapsed : Visibility.Visible;
            item.Icone.Margin = new Thickness(0, 0, trilho ? 0 : 10, 0);
            item.Linha.HorizontalAlignment = trilho ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            if (item.Selo is { } selo)
            {
                // No trilho, sobreposto no canto de cima à direita do item (2 px das bordas).
                selo.VerticalAlignment = trilho ? VerticalAlignment.Top : VerticalAlignment.Center;
                selo.Margin = trilho ? new Thickness(0, -9, -14, 0) : new Thickness(0);
            }
        }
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
        var lupa = Icone.Criar("search", 15, (Brush)recursos["Text3"]);
        var texto = new TextBlock { Text = "Buscar em tudo", FontSize = 13, Foreground = (Brush)recursos["Text3"], VerticalAlignment = VerticalAlignment.Center };
        var tecla = new Border
        {
            Background = (Brush)recursos["Ink5"],
            CornerRadius = (CornerRadius)recursos["RadiusBadge"],
            Padding = new Thickness(6, 2, 6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Ctrl K", FontFamily = (FontFamily)recursos["FontMono"], FontSize = 11, Foreground = (Brush)recursos["Text2"] }
        };
        var grade = UiApoio.LinhaComCrescimento(8, lupa, texto);
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(tecla, 2);
        grade.Children.Add(tecla);

        var buscar = new Button
        {
            Style = (Style)recursos["BotaoSecundarioStyle"],
            Background = (Brush)recursos["Ink2"],
            BorderBrush = (Brush)recursos["Line"],
            Content = grade,
            Height = 36,
            Padding = new Thickness(10, 0, 8, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 0, 0, 10)
        };
        System.Windows.Automation.AutomationProperties.SetName(buscar, "Buscar em tudo");
        System.Windows.Automation.AutomationProperties.SetHelpText(buscar, "Ctrl+K");
        buscar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(AbrirBuscaGeral);
        return buscar;
    }

    /// <summary>No trilho, a busca vira só a lupa, do tamanho de um item.</summary>
    private Button BotaoBuscaTrilho(ResourceDictionary recursos)
    {
        var buscar = new Button
        {
            Style = (Style)recursos["BotaoIconeStyle"],
            Content = Icone.Criar("search", 18, (Brush)recursos["Text3"]),
            Width = double.NaN,
            Height = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 0, 0, 10),
            ToolTip = "Buscar em tudo (Ctrl+K)"
        };
        System.Windows.Automation.AutomationProperties.SetName(buscar, "Buscar em tudo");
        buscar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(AbrirBuscaGeral);
        return buscar;
    }

    /// <summary>Ícone Lucide de cada módulo na barra lateral (ver Temas/Icones.xaml).</summary>
    private static string IconeModulo(string titulo) => titulo switch
    {
        "Painel" => "layout-dashboard",
        "Agenda" => "calendar-days",
        "Patrimônio" => "chart-pie",
        "Bens" => "package",
        "Veículos" => "car",
        "Imóveis" => "house",
        "Finanças" => "wallet",
        "Investimentos" => "trending-up",
        "Saúde" => "heart-pulse",
        "Backup" => "hard-drive-download",
        "Configurações" => "settings",
        _ => "package"
    };

    private ToggleButton BotaoNavegacao(IModulo modulo)
    {
        var recursos = Application.Current.Resources;
        var icone = Icone.Criar(IconeModulo(modulo.Titulo), 18, (Brush)recursos["Text3"]);
        icone.Margin = new Thickness(0, 0, 10, 0);
        var titulo = new TextBlock { Text = modulo.Titulo, Style = (Style)recursos["ItemMenuLateralTextoStyle"], VerticalAlignment = VerticalAlignment.Center };

        var linha = new Grid();
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(titulo, 1);
        linha.Children.Add(icone);
        linha.Children.Add(titulo);
        var conteudo = new Grid { Children = { linha } };

        Border? selo = null;
        if (modulo.ComContador)
        {
            // Só vencidos, em vermelho; some quando não há nenhum (ver AtualizarContadoresNavegacao).
            var contador = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)recursos["StatusVencidoText"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            // Fundo opaco por baixo do vermelho a 16%: no trilho o selo fica sobre o ícone, que não pode aparecer através do número.
            selo = new Border
            {
                Background = (Brush)recursos["Ink0"],
                CornerRadius = (CornerRadius)recursos["RadiusBadge"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = new Border
                {
                    Background = (Brush)recursos["StatusVencidoTab"],
                    CornerRadius = (CornerRadius)recursos["RadiusBadge"],
                    Padding = new Thickness(6, 0, 6, 0),
                    MinWidth = 20,
                    Height = 20,
                    Child = contador
                }
            };
            conteudo.Children.Add(selo);
            _contadoresNavegacao[modulo.Titulo] = contador;
        }

        _itensNavegacao.Add(new ItemNavegacao(icone, titulo, selo, linha));
        var botao = new ToggleButton
        {
            Style = (Style)recursos["SidebarItemStyle"],
            Content = conteudo,
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = $"{modulo.Titulo} · {modulo.Descricao}"
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, modulo.Titulo);

        void AtualizarEstadoVisual()
        {
            var selecionado = botao.IsChecked == true;
            icone.Stroke = (Brush)recursos[selecionado ? "Teal" : "Text3"];
            titulo.Foreground = (Brush)recursos[selecionado ? "Text1" : "Text2"];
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

    private void SelecionarPorBotao(ToggleButton? botao, UIElement conteudo)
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

    /// <summary>O número de cada módulo é só o de vencidos (alertas e contas do financeiro que passaram do prazo), em vermelho, e some
    /// quando não há nenhum; a Agenda mostra o total. As abas mostram o mesmo número da parte delas. O total de registros fica na dica.</summary>
    private void AtualizarContadoresNavegacao()
    {
        var recursos = Application.Current.Resources;
        var veiculos = _contexto.ListarVeiculos().Executar().Select(v => v.BemId).ToHashSet();
        var imoveis = _contexto.ListarImoveis().Executar().Select(i => i.BemId).ToHashSet();
        // Vencido = passou do prazo, a mesma regra do "O que fazer agora" do Painel.
        var hoje = ContextoApoio.Hoje();
        var vencidos = _contexto.ListarAlertas().Executar()
            .Where(a => a.EstaAcionavel() && ModuloPainel.GrupoPrazo(a.PrazoEm, hoje) == 0).ToList();
        var financeiras = _contexto.PlanejamentoFinanceiro().Pendencias(hoje).Count(p => ModuloPainel.GrupoPrazo(p.Prazo, hoje) == 0);

        var porModulo = new Dictionary<IModulo, int>();
        var porPagina = new Dictionary<IPagina, int>();
        var agenda = Resolver(ModuloAgenda.TituloModulo)?.Modulo;
        foreach (var alerta in vencidos)
        {
            if (Resolver(ModuloDoAlerta.Titulo(alerta, veiculos, imoveis)) is { } alvo && !ReferenceEquals(alvo.Modulo, agenda))
            {
                porModulo[alvo.Modulo] = porModulo.GetValueOrDefault(alvo.Modulo) + 1;
                if (alvo.Pagina is not null)
                {
                    porPagina[alvo.Pagina] = porPagina.GetValueOrDefault(alvo.Pagina) + 1;
                }
            }
        }

        if (Resolver(FinancasApoio.TituloModulo)?.Modulo is { } financas)
        {
            porModulo[financas] = financeiras;
        }

        if (agenda is not null)
        {
            porModulo[agenda] = vencidos.Count + financeiras;
        }

        if (Resolver("Pendências")?.Pagina is { } pendencias)
        {
            porPagina[pendencias] = vencidos.Count;
        }

        foreach (var modulo in _modulos.Where(m => m.ComContador))
        {
            if (_botoesPorTitulo.TryGetValue(modulo.Titulo, out var botao))
            {
                botao.ToolTip = $"{modulo.Titulo} · {modulo.Descricao} · {modulo.Contador} cadastrado{(modulo.Contador == 1 ? "" : "s")}";
            }

            (modulo as ModuloComAbas)?.MostrarVencidos(pagina => porPagina.GetValueOrDefault(pagina));
            if (!_contadoresNavegacao.TryGetValue(modulo.Titulo, out var contador))
            {
                continue;
            }

            var quantidade = porModulo.GetValueOrDefault(modulo);
            contador.Text = quantidade.ToString(System.Globalization.CultureInfo.CurrentCulture);
            ((Border)((Border)contador.Parent).Parent).Visibility = quantidade == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (botao is not null)
            {
                System.Windows.Automation.AutomationProperties.SetHelpText(botao, quantidade == 0 ? "nada vencido" : $"{quantidade} vencido(s)");
            }
        }

        var ultimo = _contexto.ObterConfiguracaoBackup().Executar().UltimoBackupEm;
        var dias = ultimo is null ? -1 : (int)(DateTimeOffset.Now - ultimo.Value).TotalDays;
        _rodapeBackup.Text = ultimo is null ? "Nenhum backup ainda" : dias == 0 ? "Último backup hoje" : dias == 1 ? "Último backup ontem" : $"Último backup há {dias} dias";
        var atrasado = ultimo is null || dias > Aplicacao.CasoDeUso.LembreteBackup.DiasSemBackup;
        var cor = (Brush)recursos[atrasado ? "StatusVencido" : "StatusEmDia"];
        _rodapeBackup.Foreground = cor;
        _pontoBackup.Background = cor;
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
