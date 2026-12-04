using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Backup;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloBackup : IModulo
{
    private readonly ContextoAplicacao _contexto;
    private readonly Action _atualizarTela;
    private string? FalhaAutomatica { get => _contexto.FalhaBackupAutomatico; set => _contexto.FalhaBackupAutomatico = value; }
    private string? _falhaSincronizacao;
    private string? _avisoSincronizacao;

    /// <summary>Opções de quantos backups manter no destino (0 = todos).</summary>
    private static readonly IReadOnlyList<ItemValor<int>> OpcoesRetencao =
    [
        new(5, "os últimos 5"),
        new(10, "os últimos 10"),
        new(20, "os últimos 20"),
        new(30, "os últimos 30"),
        new(0, "todos (nunca apagar)")
    ];

    public string Titulo => "Backup";
    public string Descricao => "Cópia local dos seus dados";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloBackup(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        var recursos = Application.Current.Resources;

        var destinoTexto = new TextBlock
        {
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var abrirPasta = BotaoSecundario("Abrir pasta", AbrirPastaDestino);
        abrirPasta.Margin = new Thickness(14, 0, 0, 0);
        var escolherPasta = BotaoSecundario("Escolher pasta…", EscolherPastaBackup);
        escolherPasta.Margin = new Thickness(8, 0, 0, 0);
        var linhaDestino = new Grid();
        linhaDestino.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linhaDestino.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linhaDestino.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(destinoTexto, 0);
        Grid.SetColumn(abrirPasta, 1);
        Grid.SetColumn(escolherPasta, 2);
        linhaDestino.Children.Add(destinoTexto);
        linhaDestino.Children.Add(abrirPasta);
        linhaDestino.Children.Add(escolherPasta);
        var dicaDestino = Nota("Prefira um pendrive, HD externo ou uma pasta sincronizada com a nuvem: um backup no mesmo disco não protege contra falha do disco.");
        var retencaoCombo = ApoioFichas.ComboItens(OpcoesRetencao);
        retencaoCombo.Width = 200;
        System.Windows.Automation.AutomationProperties.SetName(retencaoCombo, "Backups mantidos no destino");
        retencaoCombo.HorizontalAlignment = HorizontalAlignment.Left;
        var rotuloRetencao = UiApoio.Texto("Manter no destino:", 12.5, FontWeights.Normal, (Brush)recursos["TextBody"]);
        rotuloRetencao.VerticalAlignment = VerticalAlignment.Center;
        var notaRetencao = Nota("Depois de cada backup, os mais antigos são apagados do destino — assim o pendrive ou o disco não enche e o backup automático não para de funcionar.");
        notaRetencao.TextWrapping = TextWrapping.Wrap;
        var cardDestino = CardConfiguracao("Destino do backup", "A pasta onde as cópias ficam e quantas guardar.",
            UiApoio.Coluna(10, linhaDestino, dicaDestino, UiApoio.Linha(10, rotuloRetencao, retencaoCombo), notaRetencao));

        var frequenciaCombo = Combo(FrequenciaBackup.Diaria);
        frequenciaCombo.Width = 160;
        System.Windows.Automation.AutomationProperties.SetName(frequenciaCombo, "Frequência do backup automático");
        var toggleAuto = BotaoSecundario("Ativar backup automático", () => AlternarAutoBackup(frequenciaCombo));
        var linhaAuto = UiApoio.Linha(12, toggleAuto, frequenciaCombo);
        var statusAuto = new TextBlock
        {
            FontSize = 11.5,
            Foreground = (Brush)recursos["TextMuted"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var cardAuto = CardConfiguracao("Backup automático", "Copiar sozinho todo dia ou toda semana.", UiApoio.Coluna(10, linhaAuto, statusAuto));

        var restaurarArquivo = BotaoSecundario("Restaurar de um arquivo .assetly…", RestaurarDeArquivo);
        var restaurar = BotaoSecundario("Restaurar de uma pasta…", RestaurarBackup);
        var testar = BotaoSecundario("Testar um backup…", TestarBackup);
        var notaRestaurar = Nota("Substitui os dados atuais pelos de um backup (arquivo \"Assetly-Backup-….assetly\" ou pasta \"Assetly-Backup-…\"). Antes, o estado atual é copiado automaticamente para a pasta de segurança — a restauração pode ser desfeita. " +
            "\"Testar um backup\" só abre e confere o backup (banco íntegro, todos os documentos presentes), sem mudar nada.");
        notaRestaurar.TextWrapping = TextWrapping.Wrap;
        var cardRestaurar = CardConfiguracao("Restaurar", "Voltar os dados de um backup, ou só testar se uma cópia está boa.", UiApoio.Coluna(10, UiApoio.Linha(8, restaurarArquivo, restaurar, testar), notaRestaurar));

        // Proteção por senha (AES-256): vale para backups manuais, automáticos, cópias em arquivo e sincronização.
        var statusSenha = Nota(string.Empty);
        statusSenha.TextWrapping = TextWrapping.Wrap;
        var botaoSenha = BotaoSecundario("Proteger com senha…", AlternarSenha);
        var trocarSenha = BotaoSecundario("Trocar senha…", () => DefinirSenha(troca: true));
        var cardSenha = CardConfiguracao("Proteção por senha", "Criptografar as cópias com uma senha (recomendado em pendrive e nuvem).", UiApoio.Coluna(10, UiApoio.Linha(8, botaoSenha, trocarSenha), statusSenha));

        // Sincronização opcional por uma pasta já sincronizada com a nuvem (OneDrive, Google Drive, Dropbox...).
        var statusSync = Nota(string.Empty);
        statusSync.TextWrapping = TextWrapping.Wrap;
        var escolherSync = BotaoSecundario("Escolher pasta sincronizada…", EscolherPastaSincronizacao);
        var sincronizarAgora = BotaoSecundario("Sincronizar agora", () => Sincronizar(manual: true));
        var desligarSync = BotaoSecundario("Desligar", DesligarSincronizacao);
        var notaSync = Nota("Use uma pasta do OneDrive, Google Drive ou Dropbox nos dois computadores. O Assetly guarda lá uma cópia única (protegida pela senha dos backups, se houver), " +
            "envia suas alterações ao fechar e traz as do outro computador ao abrir. Se os dois lados mudarem, você escolhe qual manter. Seus dados não passam por nenhum servidor do Assetly.");
        notaSync.TextWrapping = TextWrapping.Wrap;
        var cardSync = CardConfiguracao("Sincronização entre computadores (opcional)", "Usar os mesmos dados em dois computadores por uma pasta da nuvem.",
            UiApoio.Coluna(10, UiApoio.Linha(8, escolherSync, sincronizarAgora, desligarSync), statusSync, notaSync));

        var ultimoTexto = new TextBlock
        {
            FontFamily = (FontFamily)recursos["FontUi"],
            FontSize = 11,
            Foreground = (Brush)recursos["TextMuted"],
            VerticalAlignment = VerticalAlignment.Center
        };
        var executarAgora = new Button { Content = "Fazer backup agora", Style = (Style)recursos["BotaoPrimarioStyle"] };
        executarAgora.Click += (_, _) => ExecutarComTratamento(FazerBackupAgora);

        // "Salvar cópia em arquivo" é um backup manual: fica junto de "Fazer backup agora" (antes estava no card da senha).
        var exportarArquivo = BotaoSecundario("Salvar cópia em arquivo…", SalvarCopiaEmArquivo);
        var direitaCabecalho = UiApoio.Linha(12, ultimoTexto, exportarArquivo, executarAgora);
        var cabecalho = CabecalhoTela("Backup", "Escolha onde e com que frequência seus dados são copiados.", direitaCabecalho);
        cabecalho.Margin = new Thickness(0, 0, 0, 14);

        // O risco mais importante da tela (nunca houve backup, backup antigo ou falhando) não pode ficar num texto cinza no canto.
        var aviso = new FaixaAviso();
        aviso.Raiz.Margin = new Thickness(0);
        // Os quatro pontos que decidem se os dados estão protegidos, lidos de uma vez antes dos cards.
        var indicadores = new FaixaResumo();
        var cartoes = UiApoio.Coluna(14, aviso.Raiz, indicadores.Raiz, cardDestino, cardAuto, cardSenha, cardSync, cardRestaurar);
        indicadores.Raiz.Margin = new Thickness(-10, 10, 0, 0);

        var raiz = new Grid { Margin = UiApoio.MargemPagina };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var rolagem = new ScrollViewer { Content = cartoes, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(cabecalho, 0);
        Grid.SetRow(rolagem, 1);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(rolagem);
        Conteudo = raiz;

        var sincronizandoCombo = false;
        retencaoCombo.SelectionChanged += (_, _) =>
        {
            if (!sincronizandoCombo && retencaoCombo.SelectedItem is ItemValor<int> item)
            {
                ExecutarComTratamento(() => _contexto.DefinirRetencaoBackup().Executar(item.Valor));
            }
        };
        frequenciaCombo.SelectionChanged += (_, _) =>
        {
            if (sincronizandoCombo)
            {
                return;
            }

            ExecutarComTratamento(() =>
            {
                if (_contexto.ObterConfiguracaoBackup().Executar().AutoBackupHabilitado)
                {
                    _contexto.HabilitarAutoBackup().Executar(new HabilitarAutoBackupComando(ValorEnum<FrequenciaBackup>(frequenciaCombo)));
                    _atualizarTela?.Invoke();
                }
            });
        };

        _atualizarTela = () =>
        {
            var configuracao = _contexto.ObterConfiguracaoBackup().Executar();

            destinoTexto.Text = configuracao.CaminhoDestino ?? "Nenhuma pasta selecionada";
            destinoTexto.ToolTip = configuracao.CaminhoDestino;
            destinoTexto.Foreground = (Brush)recursos[configuracao.CaminhoDestino is null ? "TextMuted" : "TextBody"];
            abrirPasta.IsEnabled = configuracao.CaminhoDestino is not null;

            var lembrete = Aplicacao.CasoDeUso.LembreteBackup.Avaliar(configuracao, DateTimeOffset.Now,
                _contexto.RepositorioBem.Listar().Count > 0, FalhaAutomatica);
            aviso.Mostrar(lembrete?.Mensagem, lembrete?.Critico ?? false);
            ultimoTexto.Text = configuracao.UltimoBackupEm is null
                ? "nenhum backup realizado ainda"
                : $"último backup {Formatador.DataHora(configuracao.UltimoBackupEm.Value.LocalDateTime)}";

            toggleAuto.Content = configuracao.AutoBackupHabilitado ? "Desativar backup automático" : "Ativar backup automático";
            frequenciaCombo.IsEnabled = configuracao.CaminhoDestino is not null;
            sincronizandoCombo = true;
            var itens = (IEnumerable<ItemEnum<FrequenciaBackup>>)frequenciaCombo.ItemsSource;
            frequenciaCombo.SelectedItem = itens.First(item => item.Valor == configuracao.Frequencia);
            retencaoCombo.SelectedItem = OpcoesRetencao.FirstOrDefault(item => item.Valor == configuracao.ManterUltimos)
                ?? OpcoesRetencao.First(item => item.Valor == 0);
            sincronizandoCombo = false;

            statusAuto.Foreground = (Brush)recursos[FalhaAutomatica is null ? "TextMuted" : "StatusPerigoText"];
            statusAuto.Text = FalhaAutomatica is not null
                ? $"Último backup automático falhou: {FalhaAutomatica} Uma nova tentativa é feita no próximo ciclo."
                : !configuracao.AutoBackupHabilitado
                    ? configuracao.CaminhoDestino is null
                        ? "Sem pasta de destino: ao ativar, o Assetly pede para você escolher uma."
                        : "Backup automático desativado."
                    : $"Backup automático ativo — frequência {Formatador.TextoEnum(configuracao.Frequencia).ToLowerInvariant()}. Executado enquanto o Assetly estiver aberto.";

            botaoSenha.Content = configuracao.Criptografado ? "Remover senha…" : "Proteger com senha…";
            trocarSenha.Visibility = configuracao.Criptografado ? Visibility.Visible : Visibility.Collapsed;
            statusSenha.Foreground = (Brush)recursos[configuracao.Criptografado ? "StatusOkText" : "TextMuted"];
            statusSenha.Text = configuracao.Criptografado
                ? "Ativa: os backups são gravados num único arquivo .assetly criptografado (AES-256). Sem a senha não é possível restaurá-los — guarde-a num lugar seguro."
                : "Desativada: os backups ficam numa pasta comum, legível por quem tiver acesso ao destino. Ative para criptografar (recomendado em pendrive ou nuvem).";

            var sincronizacao = _contexto.ConfigurarSincronizacao().Obter();
            sincronizarAgora.IsEnabled = sincronizacao.Ativa;
            desligarSync.IsEnabled = sincronizacao.Ativa;
            statusSync.Foreground = (Brush)recursos[_falhaSincronizacao is not null ? "StatusPerigoText"
                : _avisoSincronizacao is not null && sincronizacao.Ativa ? "StatusAvisoText"
                : sincronizacao.Ativa ? "StatusOkText" : "TextMuted"];
            statusSync.Text = _falhaSincronizacao is not null
                ? $"Última sincronização falhou: {_falhaSincronizacao}"
                : _avisoSincronizacao is not null && sincronizacao.Ativa
                    ? $"Atenção: {_avisoSincronizacao}"
                : !sincronizacao.Ativa
                    ? "Desligada."
                    : $"Ligada — pasta {sincronizacao.Pasta}. " + (sincronizacao.UltimaSincronizacaoEm is { } quando
                        ? $"Última sincronização {Formatador.DataHora(quando.LocalDateTime)}."
                        : "Ainda não sincronizado.");

            var dias = configuracao.UltimoBackupEm is { } ultimo ? (int)(DateTimeOffset.Now - ultimo).TotalDays : (int?)null;
            indicadores.Mostrar(
                new Indicador("Último backup", dias is null ? "nunca" : dias == 0 ? "hoje" : dias == 1 ? "ontem" : $"há {dias} dias",
                    configuracao.UltimoBackupEm is { } em ? Formatador.DataHora(em.LocalDateTime) : "faça o primeiro agora",
                    dias is null || dias > Aplicacao.CasoDeUso.LembreteBackup.DiasSemBackup ? "StatusPerigo" : null),
                new Indicador("Destino", configuracao.CaminhoDestino is null ? "não escolhido" : System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(configuracao.CaminhoDestino)) is { Length: > 0 } nome ? nome : configuracao.CaminhoDestino,
                    configuracao.CaminhoDestino is null ? "pendrive, HD externo ou nuvem" : "fora deste disco protege contra falha do disco",
                    configuracao.CaminhoDestino is null ? "StatusAviso" : null, configuracao.CaminhoDestino),
                new Indicador("Automático", configuracao.AutoBackupHabilitado ? Formatador.TextoEnum(configuracao.Frequencia) : "desligado",
                    FalhaAutomatica is not null ? "última tentativa falhou" : configuracao.AutoBackupHabilitado ? "enquanto o Assetly estiver aberto" : "depende de você lembrar",
                    FalhaAutomatica is not null ? "StatusPerigo" : configuracao.AutoBackupHabilitado ? null : "StatusAviso"),
                new Indicador("Criptografia", configuracao.Criptografado ? "AES-256" : "sem senha",
                    configuracao.Criptografado ? "só abre com a sua senha" : "legível por quem acessar o destino", configuracao.Criptografado ? null : "StatusAviso"),
                new Indicador("Sincronização", sincronizacao.Ativa ? "ligada" : "desligada",
                    sincronizacao.Ativa ? (sincronizacao.UltimaSincronizacaoEm is { } s ? $"última {Formatador.DataHora(s.LocalDateTime)}" : "ainda não sincronizado") : "opcional, entre computadores",
                    _falhaSincronizacao is not null ? "StatusPerigo" : null));
        };
        _atualizarTela();
    }

    /// <summary>Só redesenha o card: o backup automático e o envio da sincronização ficam em
    /// <see cref="ExecutarTarefasPeriodicas"/>, chamado pelo ciclo da tela principal.</summary>
    public void Atualizar() => _atualizarTela();

    /// <summary>Backup automático (quando devido) e envio da sincronização (a cada 10 minutos), fora da thread da
    /// interface e sem bloquear nada. Falhas não interrompem o usuário com um diálogo a cada ciclo: ficam registradas
    /// no card (e no log) e são tentadas de novo no ciclo seguinte.</summary>
    internal void ExecutarTarefasPeriodicas()
    {
        var agora = DateTimeOffset.Now;
        var sincronizacao = _contexto.SincronizacaoAutomatica;
        OperacaoEmSegundoPlano.Silenciosa(() =>
        {
            Exception? falhaBackup = null;
            try
            {
                _contexto.VerificarEExecutarBackupAutomatico().Executar(agora);
            }
            catch (Exception excecao) when (excecao is not OutOfMemoryException)
            {
                falhaBackup = excecao;
            }

            return (FalhaBackup: falhaBackup, Sincronizacao: sincronizacao.DuranteUso(agora));
        }, resultado =>
        {
            if (resultado.FalhaBackup is null)
            {
                FalhaAutomatica = null;
            }
            else
            {
                if (FalhaAutomatica is null)
                {
                    RegistroErros.Registrar("Falha no backup automático", resultado.FalhaBackup);
                }

                FalhaAutomatica = MensagemErro(resultado.FalhaBackup);
            }

            AplicarSincronizacao(resultado.Sincronizacao);
            _atualizarTela();
        });
    }

    private void AlternarSenha()
    {
        var configuracao = _contexto.ObterConfiguracaoBackup().Executar();
        if (configuracao.Criptografado)
        {
            if (MostrarConfirmacao("Remover senha dos backups",
                    "Os próximos backups deixarão de ser criptografados. Backups antigos protegidos continuam exigindo a senha para restaurar. Deseja continuar?",
                    "Remover senha"))
            {
                _contexto.DesativarCriptografiaBackup().Executar();
                _atualizarTela();
            }

            return;
        }

        DefinirSenha(troca: false);
    }

    /// <summary>Liga a proteção ou troca a senha num passo só (antes era preciso remover e proteger de novo).</summary>
    private void DefinirSenha(bool troca)
    {
        var senha = CampoSenha();
        var confirmacao = CampoSenha();
        var texto = $"Mínimo de {Aplicacao.CasoDeUso.SenhaBackup.TamanhoMinimo} caracteres. A senha fica guardada neste computador protegida pelo Windows (só sua conta consegue lê-la), " +
            "para que os backups automáticos funcionem. Se você esquecer a senha, os backups criptografados não poderão ser restaurados.";
        if (troca)
        {
            texto += "\n\nOs backups já feitos continuam abrindo só com a senha antiga — guarde as duas enquanto eles existirem.";
        }

        if (_contexto.ConfigurarSincronizacao().Obter().Ativa)
        {
            texto += "\n\nA sincronização entre computadores usa esta mesma senha: no outro computador, defina a mesma senha em Backup → Proteção por senha, " +
                "senão ele não consegue abrir a cópia da pasta sincronizada (erro \"senha incorreta\").";
        }

        var aviso = Nota(texto);
        aviso.TextWrapping = TextWrapping.Wrap;
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Senha *", senha);
        AdicionarCampo(grade, 0, 1, "Confirme a senha *", confirmacao);
        Grid.SetRow(aviso, 1);
        Grid.SetColumnSpan(aviso, 2);
        aviso.Margin = new Thickness(0, 14, 0, 0);
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.Children.Add(aviso);
        if (MostrarFormulario(troca ? "Trocar a senha dos backups" : "Proteger backups com senha", grade,
                () => _contexto.AtivarCriptografiaBackup().Executar(senha.Password, confirmacao.Password), largura: 560))
        {
            _atualizarTela();
        }
    }

    private void SalvarCopiaEmArquivo()
    {
        var protegido = _contexto.SenhaBackupSalva() is not null;
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Salvar cópia completa do Assetly",
            FileName = $"Assetly-Backup-{DateTime.Now:yyyy-MM-dd_HH-mm}.assetly",
            DefaultExt = ".assetly",
            Filter = "Backup do Assetly (*.assetly)|*.assetly",
            InitialDirectory = DiretorioInicial(_contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino)
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var destino = dialogo.FileName;
        OperacaoEmSegundoPlano.ComEspera("Salvando a cópia…",
            () =>
            {
                _contexto.GerarArquivoBackup(destino);
                return destino;
            },
            salvo => MostrarInformacao("Cópia salva", $"Banco de dados e documentos salvos em um único arquivo{(protegido ? ", criptografado com a senha dos backups" : " (sem senha)")}:\n\n{salvo}"));
    }

    private static TextBlock Nota(string texto) =>
        UiApoio.Texto(texto, 11.5, FontWeights.Normal, (Brush)Application.Current.Resources["TextMuted"]);

    /// <summary>Sem pasta de destino, o primeiro clique em "Fazer backup agora" ou "Ativar backup automático" abre a escolha
    /// da pasta (antes, só mostrava um erro). Falso se o usuário desistiu.</summary>
    private bool GarantirDestino()
    {
        if (_contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino is not null)
        {
            return true;
        }

        EscolherPastaBackup();
        return _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino is not null;
    }

    private void FazerBackupAgora()
    {
        if (!GarantirDestino())
        {
            return;
        }

        OperacaoEmSegundoPlano.ComEspera("Fazendo o backup…", () => _contexto.ExecutarBackupAgora().Executar(), caminho =>
        {
            FalhaAutomatica = null;
            _atualizarTela();
            MostrarInformacao("Backup concluído", $"Banco de dados e documentos copiados para:\n\n{caminho}");
        });
    }

    private void AlternarAutoBackup(ComboBox frequenciaCombo)
    {
        var configuracao = _contexto.ObterConfiguracaoBackup().Executar();
        if (configuracao.AutoBackupHabilitado)
        {
            _contexto.DesabilitarAutoBackup().Executar();
        }
        else
        {
            if (!GarantirDestino())
            {
                return;
            }

            _contexto.HabilitarAutoBackup().Executar(new HabilitarAutoBackupComando(ValorEnum<FrequenciaBackup>(frequenciaCombo)));
        }

        _atualizarTela();
    }

    private void EscolherPastaBackup()
    {
        var configuracao = _contexto.ObterConfiguracaoBackup().Executar();
        var pasta = SelecionarPasta("Pasta onde os backups serão salvos", configuracao.CaminhoDestino);
        if (pasta is null)
        {
            return;
        }

        if (_contexto.DestinoBackupConflitaComDados(pasta))
        {
            throw new InvalidOperationException("o destino do backup não pode ficar dentro da pasta de dados do Assetly. Escolha outra pasta (de preferência em outro disco ou pendrive).");
        }

        _contexto.DefinirDestinoBackup().Executar(new DefinirDestinoBackupComando(pasta));
        FalhaAutomatica = null;
        _atualizarTela();
    }

    private void AbrirPastaDestino()
    {
        var destino = _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino;
        if (string.IsNullOrWhiteSpace(destino) || !Directory.Exists(destino))
        {
            throw new InvalidOperationException($"a pasta de destino não está acessível no momento: {destino}");
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{destino}\"") { UseShellExecute = true });
    }
}
