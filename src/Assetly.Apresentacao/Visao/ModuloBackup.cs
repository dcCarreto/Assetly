using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Backup;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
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
    public string Descricao => "Cópias dos seus dados e documentos";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloBackup(ContextoAplicacao contexto)
    {
        _contexto = contexto;

        // Seções que abrem numa janela pelo botão de cada linha: destino e retenção, automático, senha, sincronização e restauração.
        var destinoTexto = Texto(string.Empty, 13, "Text1");
        destinoTexto.TextTrimming = TextTrimming.CharacterEllipsis;
        var abrirPasta = BotaoSecundario("Abrir pasta", AbrirPastaDestino);
        var trocarPasta = BotaoSecundario("Escolher outra pasta…", EscolherPastaBackup);
        var retencaoCombo = ApoioFichas.ComboItens(OpcoesRetencao);
        retencaoCombo.Width = 200;
        System.Windows.Automation.AutomationProperties.SetName(retencaoCombo, "Backups mantidos no destino");
        var rotuloRetencao = Texto("Manter no destino:", 13, "Text1");
        rotuloRetencao.VerticalAlignment = VerticalAlignment.Center;
        var secaoDestino = UiApoio.Coluna(10, destinoTexto, UiApoio.Linha(8, abrirPasta, trocarPasta),
            Nota("Prefira um pendrive, HD externo ou uma pasta sincronizada com a nuvem: um backup no mesmo disco não protege contra falha do disco."),
            UiApoio.Linha(10, rotuloRetencao, retencaoCombo),
            Nota("Depois de cada backup, os mais antigos são apagados do destino — assim o pendrive ou o disco não enche e o backup automático não para de funcionar."));

        var frequenciaCombo = Combo(FrequenciaBackup.Diaria);
        frequenciaCombo.Width = 160;
        System.Windows.Automation.AutomationProperties.SetName(frequenciaCombo, "Frequência do backup automático");
        var toggleAuto = BotaoSecundario("Ativar backup automático", () => AlternarAutoBackup(frequenciaCombo));
        var statusAuto = Nota(string.Empty);
        var secaoAuto = UiApoio.Coluna(10, UiApoio.Linha(12, toggleAuto, frequenciaCombo), statusAuto);

        // Proteção por senha (AES-256): vale para backups manuais, automáticos, cópias em arquivo e sincronização.
        var statusSenha = Nota(string.Empty);
        var botaoSenha = BotaoSecundario("Proteger com senha…", AlternarSenha);
        var trocarSenha = BotaoSecundario("Trocar senha…", () => DefinirSenha(troca: true));
        var secaoSenha = UiApoio.Coluna(10, UiApoio.Linha(8, botaoSenha, trocarSenha), statusSenha);

        // Sincronização opcional por uma pasta já sincronizada com a nuvem (OneDrive, Google Drive, Dropbox...).
        var statusSync = Nota(string.Empty);
        var sincronizarAgora = BotaoSecundario("Sincronizar agora", () => Sincronizar(manual: true));
        var desligarSync = BotaoSecundario("Desligar", DesligarSincronizacao);
        var secaoSync = UiApoio.Coluna(10, UiApoio.Linha(8, BotaoSecundario("Escolher pasta sincronizada…", EscolherPastaSincronizacao), sincronizarAgora, desligarSync), statusSync,
            Nota("Use uma pasta do OneDrive, Google Drive ou Dropbox nos dois computadores. O Assetly guarda lá uma cópia única (protegida pela senha dos backups, se houver), " +
                "envia suas alterações ao fechar e traz as do outro computador ao abrir. Se os dois lados mudarem, você escolhe qual manter. Seus dados não passam por nenhum servidor do Assetly."));

        var secaoRestaurar = UiApoio.Coluna(10,
            UiApoio.Linha(8, BotaoSecundario("Restaurar de um arquivo .assetly…", RestaurarDeArquivo), BotaoSecundario("Restaurar de uma pasta…", RestaurarBackup),
                BotaoSecundario("Testar um backup…", TestarBackup)),
            Nota("Substitui os dados atuais pelos de um backup (arquivo \"Assetly-Backup-….assetly\" ou pasta \"Assetly-Backup-…\"). Antes, o estado atual é copiado automaticamente para a pasta de segurança — a restauração pode ser desfeita. " +
                "\"Testar um backup\" só abre e confere o backup (banco íntegro, todos os documentos presentes), sem mudar nada."));

        var heroi = new Heroi(this);

        var destino = LinhaBackup("folder", "Destino", secaoDestino);
        var senha = LinhaBackup("lock", "Proteção por senha", secaoSenha);
        var automatico = LinhaBackup("calendar-clock", "Backup automático", secaoAuto);
        var sincronizacaoLinha = LinhaBackup("refresh-cw", "Sincronizar entre computadores", secaoSync);
        var restaurar = LinhaBackup("rotate-ccw", "Restaurar ou testar uma cópia", secaoRestaurar);
        restaurar.Linha.BorderThickness = new Thickness(0);
        restaurar.Mostrar("Testar não altera seus dados atuais.", "—", "neutro", "Abrir cópia…", null);
        var lista = Card(new Thickness(0));
        lista.Child = UiApoio.RecortarCantos(UiApoio.Coluna(0, destino.Linha, senha.Linha, automatico.Linha, sincronizacaoLinha.Linha, restaurar.Linha), 11);

        var historico = UiApoio.Coluna(8);
        var cardHistorico = Card(new Thickness(20));
        cardHistorico.Child = UiApoio.Coluna(14, Texto("Histórico", 16, "Text1", FontWeights.SemiBold), historico);

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cardHistorico.VerticalAlignment = VerticalAlignment.Top;
        lista.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(cardHistorico, 2);
        grade.Children.Add(lista);
        grade.Children.Add(cardHistorico);
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Na janela estreita o Histórico desce para baixo da lista.
        grade.SizeChanged += (_, _) =>
        {
            var estreita = grade.ActualWidth < 900;
            grade.ColumnDefinitions[1].Width = new GridLength(estreita ? 0 : 20);
            grade.ColumnDefinitions[2].Width = estreita ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(cardHistorico, estreita ? 0 : 2);
            Grid.SetRow(cardHistorico, estreita ? 1 : 0);
            cardHistorico.Margin = new Thickness(0, estreita ? 20 : 0, 0, 0);
        };

        var salvar = new Button
        {
            Style = (Style)Recursos["BotaoSecundarioStyle"],
            Content = UiApoio.Linha(6, Icone.Criar("file-down", 15, Pincel("Text2")), Texto("Salvar cópia em arquivo…", 13, "Text1", FontWeights.Medium))
        };
        System.Windows.Automation.AutomationProperties.SetName(salvar, "Salvar cópia em arquivo…");
        salvar.Click += (_, _) => ExecutarComTratamento(SalvarCopiaEmArquivo);
        var cabecalho = CabecalhoTela("Backup", "Cópias dos seus dados e documentos, onde e quando você escolher.", salvar);

        var corpo = UiApoio.Coluna(20, heroi.Raiz, grade);
        corpo.Margin = new Thickness(0, 20, 0, 0);
        var raiz = new Grid { Margin = UiApoio.MargemPagina };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var rolagem = new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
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

        (string? Destino, DateTimeOffset? Ultimo)? historicoDe = null;
        _atualizarTela = () =>
        {
            var configuracao = _contexto.ObterConfiguracaoBackup().Executar();
            var sincronizacao = _contexto.ConfigurarSincronizacao().Obter();
            heroi.Mostrar(configuracao);

            destinoTexto.Text = configuracao.CaminhoDestino ?? "Nenhuma pasta escolhida";
            destinoTexto.ToolTip = configuracao.CaminhoDestino;
            abrirPasta.IsEnabled = configuracao.CaminhoDestino is not null;
            if (configuracao.CaminhoDestino is null)
            {
                destino.Mostrar("A pasta onde as cópias ficam e quantas guardar.", "Não escolhido", "etiqueta-vencida", "Escolher pasta…", EscolherPastaBackup);
            }
            else
            {
                destino.Mostrar(configuracao.CaminhoDestino, configuracao.ManterUltimos == 0 ? "Guarda todas" : $"Guarda {configuracao.ManterUltimos}",
                    "etiqueta-em-dia", "Ajustar…", null);
            }

            toggleAuto.Content = configuracao.AutoBackupHabilitado ? "Desativar backup automático" : "Ativar backup automático";
            frequenciaCombo.IsEnabled = configuracao.CaminhoDestino is not null;
            sincronizandoCombo = true;
            var itens = (IEnumerable<ItemEnum<FrequenciaBackup>>)frequenciaCombo.ItemsSource;
            frequenciaCombo.SelectedItem = itens.First(item => item.Valor == configuracao.Frequencia);
            retencaoCombo.SelectedItem = OpcoesRetencao.FirstOrDefault(item => item.Valor == configuracao.ManterUltimos)
                ?? OpcoesRetencao.First(item => item.Valor == 0);
            sincronizandoCombo = false;

            statusAuto.Foreground = Pincel(FalhaAutomatica is null ? "Text2" : "StatusVencidoText");
            statusAuto.Text = FalhaAutomatica is not null
                ? $"Último backup automático falhou: {FalhaAutomatica} Uma nova tentativa é feita no próximo ciclo."
                : !configuracao.AutoBackupHabilitado
                    ? configuracao.CaminhoDestino is null
                        ? "Sem pasta de destino: ao ativar, o Assetly pede para você escolher uma."
                        : "Backup automático desativado."
                    : $"Backup automático ativo — frequência {Formatador.TextoEnum(configuracao.Frequencia).ToLowerInvariant()}. Executado enquanto o Assetly estiver aberto.";
            if (FalhaAutomatica is not null && configuracao.AutoBackupHabilitado)
            {
                automatico.Mostrar(FalhaAutomatica, "Falhou", "etiqueta-vencida", "Ajustar…", null);
            }
            else if (configuracao.AutoBackupHabilitado)
            {
                automatico.Mostrar("Copia sozinho enquanto o Assetly estiver aberto.", Formatador.TextoEnum(configuracao.Frequencia), "etiqueta-em-dia", "Ajustar…", null);
            }
            else
            {
                automatico.Mostrar("Copia sozinho todo dia, semana ou mês.", "Desligado", "etiqueta-a-vencer", "Ligar…", null);
            }

            botaoSenha.Content = configuracao.Criptografado ? "Remover senha…" : "Proteger com senha…";
            trocarSenha.Visibility = configuracao.Criptografado ? Visibility.Visible : Visibility.Collapsed;
            statusSenha.Text = configuracao.Criptografado
                ? "Ativa: os backups são gravados num único arquivo .assetly criptografado (AES-256). Sem a senha não é possível restaurá-los — guarde-a num lugar seguro."
                : "Desativada: os backups ficam numa pasta comum, legível por quem tiver acesso ao destino. Ative para criptografar (recomendado em pendrive ou nuvem).";
            if (configuracao.Criptografado)
            {
                senha.Mostrar("As cópias só abrem com a sua senha (AES-256).", "Com senha", "etiqueta-em-dia", "Ajustar…", null);
            }
            else
            {
                senha.Mostrar("Recomendada para pendrive e nuvem. Sem a senha, a cópia não abre.", "Sem senha", "etiqueta-a-vencer", "Definir senha…", () => DefinirSenha(troca: false));
            }

            sincronizarAgora.IsEnabled = sincronizacao.Ativa;
            desligarSync.IsEnabled = sincronizacao.Ativa;
            statusSync.Foreground = Pincel(_falhaSincronizacao is not null ? "StatusVencidoText"
                : _avisoSincronizacao is not null && sincronizacao.Ativa ? "StatusAvisoText"
                : sincronizacao.Ativa ? "StatusEmDia" : "Text2");
            statusSync.Text = _falhaSincronizacao is not null
                ? $"Última sincronização falhou: {_falhaSincronizacao}"
                : _avisoSincronizacao is not null && sincronizacao.Ativa
                    ? $"Atenção: {_avisoSincronizacao}"
                : !sincronizacao.Ativa
                    ? "Desligada."
                    : $"Ligada — pasta {sincronizacao.Pasta}. " + (sincronizacao.UltimaSincronizacaoEm is { } quando
                        ? $"Última sincronização {Formatador.DataHora(quando.LocalDateTime)}."
                        : "Ainda não sincronizado.");
            if (!sincronizacao.Ativa)
            {
                sincronizacaoLinha.Mostrar("Usa uma pasta do OneDrive, Google Drive ou Dropbox.", "Desligado", "neutro", "Configurar…", null);
            }
            else
            {
                var (selo, classe) = _falhaSincronizacao is not null ? ("Falhou", "etiqueta-vencida")
                    : _avisoSincronizacao is not null ? ("Atenção", "etiqueta-a-vencer") : ("Ligada", "etiqueta-em-dia");
                sincronizacaoLinha.Mostrar(sincronizacao.UltimaSincronizacaoEm is { } s ? $"Última sincronização {Formatador.DataHora(s.LocalDateTime)}." : "Ainda não sincronizado.",
                    selo, classe, "Ajustar…", null);
            }

            // Listar o destino pode ser lento (pendrive, nuvem): só de novo quando o destino ou o último backup mudam.
            if (historicoDe != (configuracao.CaminhoDestino, configuracao.UltimoBackupEm))
            {
                historicoDe = (configuracao.CaminhoDestino, configuracao.UltimoBackupEm);
                MostrarHistorico(historico, configuracao.CaminhoDestino);
            }
        };
        _atualizarTela();
    }

    /// <summary>Linha da lista: tile do ícone, título e ajuda, selo do estado e o botão. Sem ação direta, o botão abre a
    /// seção numa janela (nome "Abrir: …", que o autoteste procura).</summary>
    private static (Border Linha, Action<string, string, string, string, Action?> Mostrar) LinhaBackup(string icone, string titulo, FrameworkElement secao)
    {
        var tile = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(8),
            Background = Pincel("Ink5"),
            Child = Icone.Criar(icone, 17, Pincel("Text2")),
            VerticalAlignment = VerticalAlignment.Center
        };
        var ajuda = Texto(string.Empty, 12, "Text2");
        ajuda.TextWrapping = TextWrapping.Wrap;
        var textos = UiApoio.Coluna(2, Texto(titulo, 14, "Text1", FontWeights.Medium), ajuda);
        textos.VerticalAlignment = VerticalAlignment.Center;
        textos.Margin = new Thickness(14, 0, 14, 0);
        var selo = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        Action? direta = null;
        var botao = BotaoSecundario(string.Empty, () =>
        {
            if (direta is not null)
            {
                direta();
            }
            else
            {
                AbrirSecao(titulo, secao);
            }
        });
        botao.VerticalAlignment = VerticalAlignment.Center;

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(textos, 1);
        Grid.SetColumn(selo, 2);
        Grid.SetColumn(botao, 3);
        grade.Children.Add(tile);
        grade.Children.Add(textos);
        grade.Children.Add(selo);
        grade.Children.Add(botao);
        var linha = new Border { BorderBrush = Pincel("LineSoft"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(20, 16, 20, 16), Child = grade };
        return (linha, (textoAjuda, textoSelo, classe, textoBotao, acao) =>
        {
            ajuda.Text = textoAjuda;
            selo.Content = EtiquetaApoio.CriarEtiqueta(textoSelo, classe);
            botao.Content = textoBotao;
            direta = acao;
            System.Windows.Automation.AutomationProperties.SetName(botao, acao is null ? "Abrir: " + titulo : textoBotao);
        });
    }

    /// <summary>As cópias que estão no destino, da mais nova, com data, tamanho e "Testar"; sem nenhuma, o estado vazio.</summary>
    /// <summary>Lê as cópias do destino fora da thread da interface (pendrive lento, pasta de rede, OneDrive): esqueleto
    /// enquanto lê, bloco de erro com "Tentar de novo" se o destino não estiver acessível, e a lista ou o estado vazio.</summary>
    private async void MostrarHistorico(StackPanel historico, string? destino)
    {
        var leitura = ++_leituraHistorico;
        historico.Children.Clear();
        var copias = (IReadOnlyList<Aplicacao.Servico.CopiaBackup>)[];
        if (destino is not null)
        {
            historico.Children.Add(EstadosApoio.Esqueleto());
            try
            {
                copias = await Task.Run(() => Directory.Exists(destino)
                    ? _contexto.CopiasBackup(destino)
                    : throw new DirectoryNotFoundException(destino));
            }
            catch (Exception excecao) when (excecao is IOException or UnauthorizedAccessException)
            {
                if (leitura == _leituraHistorico)
                {
                    historico.Children.Clear();
                    historico.Children.Add(EstadosApoio.BlocoErro("Não deu para ler o destino",
                        $"{destino} não está acessível. Confira se o pendrive ou o disco está conectado.", "Tentar de novo",
                        () => MostrarHistorico(historico, destino)));
                }

                return;
            }

            if (leitura != _leituraHistorico)
            {
                return; // outra leitura começou depois desta (destino trocado)
            }

            historico.Children.Clear();
        }

        if (copias.Count == 0)
        {
            var moldura = new System.Windows.Shapes.Rectangle
            {
                Stroke = Pincel("LineStrong"),
                StrokeThickness = 1,
                StrokeDashArray = [4, 3],
                RadiusX = 10,
                RadiusY = 10
            };
            var explicacao = Texto("Cada backup aparece aqui com data, tamanho e um botão para testar se a cópia abre.", 12, "Text2");
            explicacao.TextWrapping = TextWrapping.Wrap;
            explicacao.TextAlignment = TextAlignment.Center;
            explicacao.MaxWidth = 240;
            var vazio = UiApoio.Coluna(10, Icone.Criar("archive", 24, Pincel("Text3")),
                Texto(destino is null ? "Nenhuma cópia feita" : "Nenhuma cópia no destino", 14, "Text1"), explicacao);
            foreach (UIElement filho in vazio.Children)
            {
                ((FrameworkElement)filho).HorizontalAlignment = HorizontalAlignment.Center;
            }

            vazio.Margin = new Thickness(12, 28, 12, 28);
            historico.Children.Add(new Grid { Children = { moldura, vazio } });
            return;
        }

        const int Mostradas = 8;
        foreach (var copia in copias.Take(Mostradas))
        {
            var caminho = copia.Caminho;
            var textos = UiApoio.Coluna(2, Texto(Formatador.DataHora(copia.Em), 14, "Text1"),
                Texto($"{Tamanho(copia.Bytes)} · {(File.Exists(caminho) ? "arquivo .assetly" : "pasta")}", 12, "Text2"));
            textos.VerticalAlignment = VerticalAlignment.Center;
            var testar = BotaoSecundario("Testar", () => TestarCopia(caminho));
            testar.VerticalAlignment = VerticalAlignment.Center;
            var linha = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(testar, Dock.Right);
            linha.Children.Add(testar);
            linha.Children.Add(textos);
            historico.Children.Add(linha);
        }

        if (copias.Count > Mostradas)
        {
            historico.Children.Add(Texto($"E mais {copias.Count - Mostradas} no destino.", 12, "Text2"));
        }
    }

    private int _leituraHistorico;

    private static string Tamanho(long bytes) => bytes < 1048576
        ? $"{Math.Max(1, bytes / 1024)} KB"
        : $"{(bytes / 1048576m).ToString(bytes < 10 * 1048576 ? "0.#" : "0", PtBr)} MB";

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

    private static TextBlock Nota(string texto) => new() { Text = texto, FontSize = 12, Foreground = Pincel("Text2"), TextWrapping = TextWrapping.Wrap };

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
            _contexto.NotificarAlteracao(); // o rodapé da barra lateral ("Último backup hoje") muda na hora, não no próximo ciclo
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
