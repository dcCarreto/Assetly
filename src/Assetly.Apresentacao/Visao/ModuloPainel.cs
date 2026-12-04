using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Assetly.Dominio.Alerta;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Garantia;
using Assetly.Dominio.Manutencao;
using Assetly.Dominio.Saude;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Central do Assetly: o patrimônio líquido e do que ele é feito, o resultado do mês, o que pede ação (por prazo) e
/// quanto de cada área está em dia. Os números de bens consideram só bens em uso (ativos ou em manutenção) — garantia
/// vencida de um item descartado não é pendência. "O que fazer agora" junta alertas pendentes, documentos ausentes e
/// pendências do financeiro; garantias/manutenções/convênios com problema já viram alerta automático, então não são
/// somados de novo.
/// </summary>
internal sealed class ModuloPainel : IModulo
{
    /// <summary>Abaixo desta largura os quatro indicadores passam a uma grade 2×2 (os valores em R$ não cabem em quatro colunas).</summary>
    private const double LarguraQuatroColunas = 920;

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irParaModulo;
    private readonly Grid _indicadores = new();
    private readonly StackPanel _painelAcoes = new();
    private readonly TextBlock _contadorAcoes = new();
    private readonly TextBlock _horarioVerificacao = new();
    private readonly FaixaAviso _avisoBackup;
    private readonly ContentControl _primeirosPassos = new() { Focusable = false };
    private readonly ContentControl _composicao = new() { Focusable = false };
    private readonly ContentControl _situacao = new() { Focusable = false };

    public string Titulo => "Painel";
    public string Descricao => "Patrimônio, mês e pendências";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloPainel(ContextoAplicacao contexto, Action<string> irParaModulo)
    {
        _contexto = contexto;
        _irParaModulo = irParaModulo;
        var recursos = Application.Current.Resources;

        _horarioVerificacao.FontSize = 11.5;
        _horarioVerificacao.Foreground = (Brush)recursos["TextMuted"];
        _horarioVerificacao.VerticalAlignment = VerticalAlignment.Center;
        // Notificar dispara o ciclo completo da tela principal: reprocessa os alertas automáticos e atualiza todos os módulos.
        var reprocessar = AcoesApoio.BotaoMais(("Verificar pendências de novo agora", _contexto.NotificarAlteracao, true));
        var direitaCabecalho = UiApoio.Linha(12, _horarioVerificacao, reprocessar);
        var cabecalho = CabecalhoTela("Painel", "Seu patrimônio, o resultado do mês e o que pede atenção — num só lugar.", direitaCabecalho);
        cabecalho.Margin = new Thickness(0, 0, 0, 16);

        _indicadores.Margin = new Thickness(0, 0, 0, 16);
        _indicadores.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                PosicionarIndicadores(e.NewSize.Width);
            }
        };

        // Uma lista só, por prazo, com tudo o que pede ação.
        var linkVerTodos = new TextBlock { Text = "Ver alertas", Style = (Style)recursos["PanelLinkStyle"], Cursor = Cursors.Hand };
        linkVerTodos.MouseLeftButtonUp += (_, _) => _irParaModulo("Alertas");
        var listaAcoes = PainelListaCard("O que fazer agora", _contadorAcoes, linkVerTodos, _painelAcoes);

        var lateral = new ScrollViewer
        {
            Content = UiApoio.Coluna(16, _composicao, _situacao),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            Margin = new Thickness(16, 0, 0, 0)
        };
        var corpo = new Grid();
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MinWidth = 280, MaxWidth = 460 });
        Grid.SetColumn(lateral, 1);
        corpo.Children.Add(listaAcoes);
        corpo.Children.Add(lateral);

        _avisoBackup = new FaixaAviso("Ir para Backup", () => _irParaModulo("Backup"));

        var raiz = new Grid { Margin = UiApoio.MargemPagina };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var topo = UiApoio.Coluna(0, _avisoBackup.Raiz, _primeirosPassos);
        Grid.SetRow(topo, 1);
        Grid.SetRow(_indicadores, 2);
        Grid.SetRow(corpo, 3);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(topo);
        raiz.Children.Add(_indicadores);
        raiz.Children.Add(corpo);
        Conteudo = raiz;
    }

    private void AtualizarAvisoBackup(bool temDados)
    {
        var aviso = Aplicacao.CasoDeUso.LembreteBackup.Avaliar(_contexto.ObterConfiguracaoBackup().Executar(), DateTimeOffset.Now, temDados,
            _contexto.FalhaBackupAutomatico);
        _avisoBackup.Mostrar(aviso?.Mensagem, aviso?.Critico ?? false);
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var bens = _contexto.ListarBens().Executar();
        var emUso = bens.Where(b => b.Status is StatusBem.Ativo or StatusBem.EmManutencao).Select(b => b.Id).ToHashSet();
        var nomeBem = NomesBens(_contexto);
        var garantias = _contexto.ListarGarantias().Executar().Where(g => emUso.Contains(g.BemId)).ToList();
        var manutencoes = _contexto.ListarManutencoes().Executar().Where(m => emUso.Contains(m.BemId)).ToList();
        var convenios = _contexto.ListarSaude().Executar().Where(s => emUso.Contains(s.BemId)).ToList();
        var documentos = _contexto.ListarDocumentos().Executar();
        var alertas = _contexto.ListarAlertas().Executar();
        var despesas = _contexto.ListarDespesas().Executar();
        var veiculos = _contexto.ListarVeiculos().Executar().Select(v => v.BemId).ToHashSet();
        var imoveis = _contexto.ListarImoveis().Executar().Select(i => i.BemId).ToHashSet();
        string ModuloDoAlerta(Alerta alerta) => Visao.ModuloDoAlerta.Titulo(alerta, veiculos, imoveis);

        var documentosAusentes = documentos.Where(d => d.Status == StatusDocumento.Ausente && emUso.Contains(d.BemId)).ToList();
        var pendentes = alertas.Where(a => a.EstaAcionavel()).ToList();

        var acoes = pendentes
            .Select(a => new Prioridade(CategoriaAlerta(a.Tipo), nomeBem(a.BemId), a.Mensagem, Formatador.ClasseEtiqueta(a.Severidade), a.PrazoEm,
                (int)a.Severidade, ModuloDoAlerta(a)))
            .Concat(documentosAusentes.Select(d => new Prioridade("Arquivo", nomeBem(d.BemId), $"{d.Nome.Valor}: arquivo não encontrado",
                Formatador.ClasseEtiqueta(StatusDocumento.Ausente), null, (int)SeveridadeAlerta.Aviso, "Documentos")))
            .ToList();
        acoes.AddRange(_contexto.PlanejamentoFinanceiro().Pendencias(hoje).Select(p => new Prioridade("Finanças", p.Titulo, p.Mensagem,
            p.Critico ? "etiqueta-critico" : "etiqueta-aviso", p.Prazo, (int)(p.Critico ? SeveridadeAlerta.Critico : SeveridadeAlerta.Aviso), FinancasApoio.TituloModulo)));

        _horarioVerificacao.Text = $"verificado {Formatador.DataHora(DateTime.Now)}";
        AtualizarPrimeirosPassos(bens);
        AtualizarAvisoBackup(bens.Count > 0 || documentos.Count > 0);

        var consolidado = _contexto.PatrimonioConsolidado(hoje);
        var resumoBens = _contexto.CalcularPatrimonio().Executar(hoje);
        var bensSemPessoas = bens.Where(b => b.Tipo != TipoBem.Pessoa).ToList();
        var emUsoSemPessoas = bensSemPessoas.Count(b => b.Status is StatusBem.Ativo or StatusBem.EmManutencao);
        AtualizarIndicadores(hoje, acoes, consolidado, resumoBens, emUsoSemPessoas, bensSemPessoas.Count);
        _composicao.Content = CardComposicao(consolidado);
        _situacao.Content = CardSituacao(hoje, emUsoSemPessoas, pendentes.Count(a => a.Tipo == TipoAlerta.DocumentoAusente),
            garantias, manutencoes, convenios, despesas);

        _contadorAcoes.Text = acoes.Count.ToString();
        _painelAcoes.Children.Clear();
        // No Painel, só as mais urgentes: a lista inteira (com dezenas de itens) abre numa janela.
        Listar(_painelAcoes, acoes, hoje, ItensNoPainel);
        if (acoes.Count > ItensNoPainel)
        {
            var verTodas = AcoesApoio.BotaoSecundario($"Ver todas as {acoes.Count} pendências", () => MostrarTodas(acoes, hoje));
            verTodas.HorizontalAlignment = HorizontalAlignment.Left;
            verTodas.Margin = new Thickness(18, 14, 18, 16);
            _painelAcoes.Children.Add(verTodas);
        }

        if (_painelAcoes.Children.Count == 0)
        {
            _painelAcoes.Children.Add(TextoVazio("Nada pendente. Garantias, contas, manutenções e documentos estão em dia."));
        }
    }

    private const int ItensNoPainel = 6;
    private Window? _janelaTodas;

    private void Listar(Panel painel, IReadOnlyList<Prioridade> acoes, DateOnly hoje, int limite)
    {
        var restantes = limite;
        foreach (var grupo in acoes.GroupBy(a => GrupoPrazo(a.Prazo, hoje)).OrderBy(g => g.Key))
        {
            if (restantes <= 0)
            {
                break;
            }

            painel.Children.Add(TituloGrupo($"{NomesGrupos[grupo.Key]} · {grupo.Count()}"));
            foreach (var acao in grupo.OrderByDescending(a => a.Severidade).ThenBy(a => a.Prazo ?? DateOnly.MaxValue).ThenBy(a => a.Bem, StringComparer.CurrentCulture)
                         .Take(restantes))
            {
                painel.Children.Add(LinhaPrioridade(acao));
                restantes--;
            }
        }
    }

    private void MostrarTodas(IReadOnlyList<Prioridade> acoes, DateOnly hoje)
    {
        var lista = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        Listar(lista, acoes, hoje, int.MaxValue);
        var janela = new Window
        {
            Title = $"O que fazer agora ({acoes.Count})",
            Width = 760,
            Height = Math.Min(760, SystemParameters.WorkArea.Height - 80),
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        _janelaTodas = janela;
        janela.Closed += (_, _) => _janelaTodas = null;
        JanelaEscura.PrepararDialogo(janela, janela.Title, new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        DialogoApoio.ExibirModal(janela);
    }

    // ------------------------------------------------------------------ indicadores

    private void AtualizarIndicadores(DateOnly hoje, IReadOnlyList<Prioridade> acoes, Aplicacao.Financeiro.PatrimonioConsolidado consolidado,
        Aplicacao.CasoDeUso.ResumoPatrimonio resumoBens, int bensEmUso, int bensCadastrados)
    {
        var doMes = FinancasApoio.MovimentosDoMes(_contexto.LivroCaixa().Movimentos(), hoje);
        var receitas = doMes.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor);
        var saidas = doMes.Where(m => m.Tipo == TipoLancamento.Despesa).Sum(m => m.Valor);
        var resultado = receitas - saidas;
        var vencidas = acoes.Count(a => GrupoPrazo(a.Prazo, hoje) == 0);
        var proximas = acoes.Count(a => GrupoPrazo(a.Prazo, hoje) == 1);
        var nomeMes = hoje.ToDateTime(TimeOnly.MinValue).ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        _indicadores.Children.Clear();
        _indicadores.Children.Add(ComDica(ResumoOperacao("Patrimônio líquido", Inteiro(consolidado.Liquido),
                consolidado.TotalDividas == 0 ? $"ativos R$ {Formatador.Compacto(consolidado.TotalAtivos)} · sem dívidas"
                    : $"ativos R$ {Formatador.Compacto(consolidado.TotalAtivos)} · dívidas R$ {Formatador.Compacto(consolidado.TotalDividas)}",
                consolidado.Liquido < 0 ? "StatusPerigo" : "StatusOk"),
            "Bens (valor estimado hoje) + contas + investimentos − financiamentos, empréstimos e faturas de cartão.", "Patrimônio"));
        _indicadores.Children.Add(ComDica(ResumoOperacao($"Resultado de {nomeMes}", (resultado > 0 ? "+" : "") + Inteiro(resultado),
                $"entrou R$ {Formatador.Compacto(receitas)} · saiu R$ {Formatador.Compacto(saidas)}",
                resultado >= 0 ? "StatusOk" : "StatusAviso"),
            "Receitas menos despesas lançadas neste mês, em reais (pagas ou previstas).", FinancasApoio.TituloModulo));
        _indicadores.Children.Add(ComDica(ResumoOperacao("O que fazer agora", acoes.Count.ToString(),
                acoes.Count == 0 ? "tudo em dia" : $"{vencidas} vencido{(vencidas == 1 ? "" : "s")} · {proximas} nos próximos 7 dias",
                vencidas > 0 ? "StatusPerigo" : acoes.Count > 0 ? "StatusAviso" : "StatusOk"),
            "Alertas pendentes, arquivos ausentes e pendências do financeiro — a lista completa está logo abaixo.", "Alertas"));
        _indicadores.Children.Add(ComDica(ResumoOperacao("Bens em uso", bensEmUso.ToString(),
                resumoBens.ValorCompra == 0 ? $"de {bensCadastrados} cadastrado{(bensCadastrados == 1 ? "" : "s")}"
                    : $"valem R$ {Formatador.Compacto(resumoBens.ValorAtual)} · {1 - resumoBens.PercentualDepreciado:P0} da compra",
                "StatusInfo"),
            "Valor estimado hoje pela depreciação de cada tipo de bem (ou pelo valor informado/FIPE), comparado ao que foi pago.", "Bens"));
        PosicionarIndicadores(_indicadores.ActualWidth);
    }

    private Border ComDica(Border card, string dica, string modulo)
    {
        card.ToolTip = dica + $"\nClique para abrir {modulo}.";
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => _irParaModulo(modulo);
        return card;
    }

    private void PosicionarIndicadores(double largura)
    {
        var colunas = largura is > 0 and < LarguraQuatroColunas ? 2 : 4;
        _indicadores.ColumnDefinitions.Clear();
        _indicadores.RowDefinitions.Clear();
        for (var i = 0; i < colunas; i++)
        {
            _indicadores.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        for (var i = 0; i < _indicadores.Children.Count; i++)
        {
            var card = (FrameworkElement)_indicadores.Children[i];
            var coluna = i % colunas;
            var linha = i / colunas;
            while (_indicadores.RowDefinitions.Count <= linha)
            {
                _indicadores.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            Grid.SetColumn(card, coluna);
            Grid.SetRow(card, linha);
            card.Margin = new Thickness(coluna == 0 ? 0 : 6, linha == 0 ? 0 : 12, coluna == colunas - 1 ? 0 : 6, 0);
        }
    }

    private static string Inteiro(decimal valor) => valor.ToString("C0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    // ------------------------------------------------------------------ composição do patrimônio

    /// <summary>Do que o patrimônio é feito (bens, contas, investimentos) e duas leituras de especialista: o peso das dívidas
    /// sobre os ativos e quanto está em forma líquida (contas e aplicações) — imóveis e veículos demoram a virar dinheiro.</summary>
    private Border CardComposicao(Aplicacao.Financeiro.PatrimonioConsolidado consolidado)
    {
        var recursos = Application.Current.Resources;
        var partes = new (string Nome, decimal Valor, string Cor)[]
        {
            ("Bens", consolidado.Bens, "Serie1"),
            ("Investimentos", consolidado.Investimentos, "Serie2"),
            ("Contas", consolidado.Contas, "Serie3")
        };
        var positivas = partes.Where(p => p.Valor > 0).ToList();
        var total = positivas.Sum(p => p.Valor);

        var conteudo = new StackPanel();
        if (total <= 0)
        {
            conteudo.Children.Add(UiApoio.Texto("Cadastre bens, contas ou investimentos para ver do que seu patrimônio é feito.", 12, FontWeights.Normal, (Brush)recursos["TextMuted"]));
            return CardSecao("Composição do patrimônio", "valores de hoje", conteudo, "Patrimônio");
        }

        var barra = new Grid { Height = 10, Margin = new Thickness(0, 2, 0, 14) };
        foreach (var parte in positivas)
        {
            barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(parte.Valor / total), GridUnitType.Star) });
            var segmento = new Border { Background = (Brush)recursos[parte.Cor], Margin = new Thickness(0, 0, barra.Children.Count < positivas.Count - 1 ? 2 : 0, 0) };
            Grid.SetColumn(segmento, barra.Children.Count);
            barra.Children.Add(segmento);
        }

        conteudo.Children.Add(UiApoio.RecortarCantos(barra, 5));
        foreach (var parte in partes)
        {
            var amostra = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = (Brush)recursos[parte.Cor], VerticalAlignment = VerticalAlignment.Center };
            conteudo.Children.Add(LinhaValor(UiApoio.Linha(8, amostra, Rotulo(parte.Nome)),
                $"{Inteiro(parte.Valor)}", total > 0 && parte.Valor > 0 ? (parte.Valor / total).ToString("P0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) : "—"));
        }

        conteudo.Children.Add(new Border { Height = 1, Background = (Brush)recursos["CardBorder"], Margin = new Thickness(0, 8, 0, 8) });
        var endividamento = consolidado.TotalAtivos > 0 ? consolidado.TotalDividas / consolidado.TotalAtivos : 0;
        var liquidez = consolidado.TotalAtivos > 0 ? (consolidado.Contas + consolidado.Investimentos) / consolidado.TotalAtivos : 0;
        conteudo.Children.Add(Leitura("Endividamento", $"{endividamento:P1} dos ativos",
            consolidado.TotalDividas == 0 ? "sem dívidas" : $"R$ {Formatador.Compacto(consolidado.TotalDividas)} em financiamentos, empréstimos e cartões",
            endividamento > 0.5m ? "StatusPerigoText" : endividamento > 0.3m ? "StatusAvisoText" : "TextBody",
            "Dívidas ÷ ativos. Acima de 30% merece atenção; acima de 50%, metade do que você tem está comprometida."));
        conteudo.Children.Add(Leitura("Liquidez", $"{liquidez:P1} dos ativos",
            $"R$ {Formatador.Compacto(consolidado.Contas + consolidado.Investimentos)} em contas e aplicações",
            "TextBody",
            "Parte do patrimônio que vira dinheiro rápido (contas e investimentos). Imóveis e veículos levam meses para vender."));
        return CardSecao("Composição do patrimônio", "valores de hoje · clique para ver o detalhamento", conteudo, "Patrimônio");
    }

    private static TextBlock Rotulo(string texto) => new()
    {
        Text = texto,
        FontSize = 12.5,
        Foreground = (Brush)Application.Current.Resources["TextBody"],
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Grid LinhaValor(UIElement esquerda, string valor, string extra)
    {
        var recursos = Application.Current.Resources;
        var valorTexto = new TextBlock { Text = valor, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)recursos["TextTitle"], VerticalAlignment = VerticalAlignment.Center };
        var extraTexto = new TextBlock { Text = extra, FontSize = 12, Foreground = (Brush)recursos["TextMuted"], Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var grade = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(valorTexto, 1);
        Grid.SetColumn(extraTexto, 2);
        grade.Children.Add(esquerda);
        grade.Children.Add(valorTexto);
        grade.Children.Add(extraTexto);
        return grade;
    }

    private static UIElement Leitura(string rotulo, string valor, string detalhe, string corValor, string dica)
    {
        var recursos = Application.Current.Resources;
        var linha = LinhaValor(Rotulo(rotulo), valor, string.Empty);
        ((TextBlock)linha.Children[1]).Foreground = (Brush)recursos[corValor];
        linha.Children.RemoveAt(2);
        var detalheTexto = new TextBlock { Text = detalhe, FontSize = 11.5, Foreground = (Brush)recursos["TextMuted"], TextTrimming = TextTrimming.CharacterEllipsis };
        var coluna = UiApoio.Coluna(0, linha, detalheTexto);
        coluna.Margin = new Thickness(0, 2, 0, 6);
        coluna.ToolTip = dica;
        coluna.Background = Brushes.Transparent;
        return coluna;
    }

    // ------------------------------------------------------------------ situação dos cadastros

    /// <summary>Quanto de cada área está em dia, com barra de progresso: a leitura de "conformidade" que um gestor de
    /// patrimônio faz primeiro. Só aparecem as áreas com algum cadastro.</summary>
    private Border CardSituacao(DateOnly hoje, int bensEmUso, int semNotaFiscal, IReadOnlyList<Garantia> garantias,
        IReadOnlyList<Manutencao> manutencoes, IReadOnlyList<Saude> convenios, IReadOnlyList<Despesa> despesas)
    {
        var areas = new List<(string Nome, int EmDia, int Total, string Leitura, string Status, string Modulo)>();

        if (bensEmUso > 0)
        {
            var comNota = Math.Max(0, bensEmUso - semNotaFiscal);
            areas.Add(("Notas fiscais", comNota, bensEmUso, semNotaFiscal == 0 ? "todos os bens com nota" : $"{semNotaFiscal} sem nota fiscal",
                semNotaFiscal == 0 ? "StatusOk" : "StatusAviso", "Documentos"));
        }

        var garantiasConsideradas = garantias.Where(g => g.StatusEm(hoje) != StatusGarantia.NaoIniciada).ToList();
        if (garantiasConsideradas.Count > 0)
        {
            var vencidas = garantiasConsideradas.Count(g => g.StatusEm(hoje) == StatusGarantia.Vencida);
            var aVencer = garantiasConsideradas.Count(g => g.StatusEm(hoje) == StatusGarantia.PertoDoVencimento);
            areas.Add(("Garantias em vigor", garantiasConsideradas.Count - vencidas, garantiasConsideradas.Count,
                Juntar((vencidas, "vencida", "vencidas"), (aVencer, "a vencer", "a vencer")) ?? "todas em vigor",
                vencidas + aVencer > 0 ? "StatusAviso" : "StatusOk", "Garantias"));
        }

        var manutencoesAbertas = manutencoes.Where(m => m.StatusEm(hoje) is StatusManutencao.Agendada or StatusManutencao.Atrasada).ToList();
        if (manutencoesAbertas.Count > 0)
        {
            var atrasadas = manutencoesAbertas.Count(m => m.StatusEm(hoje) == StatusManutencao.Atrasada);
            areas.Add(("Manutenções no prazo", manutencoesAbertas.Count - atrasadas, manutencoesAbertas.Count,
                atrasadas == 0 ? "nenhuma atrasada" : $"{atrasadas} atrasada{(atrasadas == 1 ? "" : "s")}",
                atrasadas > 0 ? "StatusPerigo" : "StatusOk", "Manutenções"));
        }

        var conveniosAtivos = convenios.Where(s => s.StatusEm(hoje) is not (StatusSaude.Cancelada or StatusSaude.NaoIniciada)).ToList();
        if (conveniosAtivos.Count > 0)
        {
            var vencidos = conveniosAtivos.Count(s => s.StatusEm(hoje) == StatusSaude.Vencida);
            var aVencer = conveniosAtivos.Count(s => s.StatusEm(hoje) == StatusSaude.PertoDoVencimento);
            areas.Add(("Convênios vigentes", conveniosAtivos.Count - vencidos, conveniosAtivos.Count,
                Juntar((vencidos, "vencido", "vencidos"), (aVencer, "a vencer", "a vencer")) ?? "todos vigentes",
                vencidos > 0 ? "StatusPerigo" : aVencer > 0 ? "StatusAviso" : "StatusOk", "Convênios"));
        }

        var contasAbertas = despesas.Where(d => d.StatusEm(hoje) != StatusDespesa.Paga).ToList();
        if (contasAbertas.Count > 0)
        {
            var vencidas = contasAbertas.Count(d => d.StatusEm(hoje) == StatusDespesa.Vencida);
            areas.Add(("Contas dos bens em dia", contasAbertas.Count - vencidas, contasAbertas.Count,
                vencidas == 0 ? "nenhuma vencida" : $"{vencidas} vencida{(vencidas == 1 ? "" : "s")} (IPVA, condomínio, multas…)",
                vencidas > 0 ? "StatusPerigo" : "StatusOk", "Alertas"));
        }

        var conteudo = new StackPanel();
        foreach (var area in areas)
        {
            conteudo.Children.Add(LinhaArea(area.Nome, area.EmDia, area.Total, area.Leitura, area.Status, area.Modulo));
        }

        if (areas.Count == 0)
        {
            conteudo.Children.Add(UiApoio.Texto("Aparece aqui quando houver bens, garantias, manutenções, convênios ou contas cadastrados.", 12, FontWeights.Normal,
                (Brush)Application.Current.Resources["TextMuted"]));
        }

        return CardSecao("Situação dos cadastros", "quanto de cada área está em dia", conteudo, null);
    }

    private static string? Juntar(params (int Quantidade, string Singular, string Plural)[] partes)
    {
        var textos = partes.Where(p => p.Quantidade > 0).Select(p => $"{p.Quantidade} {(p.Quantidade == 1 ? p.Singular : p.Plural)}").ToList();
        return textos.Count == 0 ? null : string.Join(" · ", textos);
    }

    private UIElement LinhaArea(string nome, int emDia, int total, string leitura, string status, string modulo)
    {
        var recursos = Application.Current.Resources;
        var proporcao = total == 0 ? 1 : (double)emDia / total;
        var cabeca = LinhaValor(Rotulo(nome), $"{emDia} de {total}", proporcao.ToString("P0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));
        cabeca.Margin = new Thickness(0);

        var barra = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 5), Background = (Brush)recursos["TrilhoBarra"] };
        barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(proporcao, GridUnitType.Star) });
        barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - proporcao, GridUnitType.Star) });
        barra.Children.Add(new Border { Background = (Brush)recursos[status + "Border"] });

        var leituraTexto = new TextBlock { Text = leitura, FontSize = 11.5, Foreground = (Brush)recursos[status == "StatusOk" ? "TextMuted" : status + "Text"], TextTrimming = TextTrimming.CharacterEllipsis };
        var bloco = new StackPanel { Children = { cabeca, UiApoio.RecortarCantos(barra, 3), leituraTexto } };
        var linha = new Border
        {
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(-10, 0, -10, 2),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = $"Clique para abrir {modulo}.",
            Child = bloco
        };
        linha.MouseEnter += (_, _) => linha.Background = (Brush)recursos["BgSurface1"];
        linha.MouseLeave += (_, _) => linha.Background = Brushes.Transparent;
        linha.MouseLeftButtonUp += (_, _) => _irParaModulo(modulo);
        return linha;
    }

    /// <summary>Card da coluna da direita: título, legenda curta e conteúdo; com <paramref name="modulo"/>, o card todo leva a ele.</summary>
    private Border CardSecao(string titulo, string legenda, UIElement conteudo, string? modulo)
    {
        var recursos = Application.Current.Resources;
        var tituloTexto = new TextBlock { Text = titulo, Style = (Style)recursos["PanelTituloStyle"] };
        var legendaTexto = new TextBlock { Text = legenda, Style = (Style)recursos["LegendaStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
        var card = new Border
        {
            Style = (Style)recursos["CardPanelStyle"],
            Padding = new Thickness(20, 16, 20, 14),
            Child = new StackPanel { Children = { tituloTexto, legendaTexto, conteudo } }
        };
        legendaTexto.Margin = new Thickness(0, 2, 0, 14);
        if (modulo is not null)
        {
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => _irParaModulo(modulo);
        }

        return card;
    }

    // ------------------------------------------------------------------ primeiros passos

    /// <summary>Primeiro uso: enquanto nenhum bem foi cadastrado, o painel mostra os três passos que deixam o Assetly útil e
    /// seguro, com o que já foi feito marcado. Some sozinho depois do primeiro bem.</summary>
    private void AtualizarPrimeirosPassos(IReadOnlyList<Bem> bens)
    {
        if (bens.Any(b => b.Tipo != TipoBem.Pessoa))
        {
            _primeirosPassos.Content = null;
            return;
        }

        var recursos = Application.Current.Resources;
        var temDestino = _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino is not null;
        var temPessoas = bens.Any(b => b.Tipo == TipoBem.Pessoa);

        UIElement Passo(int numero, bool feito, string texto, string detalhe, string botao, string modulo)
        {
            var marca = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = (Brush)recursos[feito ? "StatusOkBg" : "AccentSoft"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0),
                Child = new TextBlock
                {
                    Text = feito ? "✓" : numero.ToString(),
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)recursos[feito ? "StatusOkText" : "AccentPrimary"],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var titulo = UiApoio.Texto(texto, 13, FontWeights.SemiBold, (Brush)recursos[feito ? "TextSecondary" : "TextTitle"]);
            var ajuda = UiApoio.Texto(detalhe, 11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
            var textos = UiApoio.Coluna(2, titulo, ajuda);
            textos.VerticalAlignment = VerticalAlignment.Center;
            var acao = AcoesApoio.BotaoSecundario(botao, () => _irParaModulo(modulo));
            acao.IsEnabled = !feito;
            acao.Margin = new Thickness(12, 0, 0, 0);
            var linha = new Grid();
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(textos, 1);
            Grid.SetColumn(acao, 2);
            linha.Children.Add(marca);
            linha.Children.Add(textos);
            linha.Children.Add(acao);
            return linha;
        }

        var titulo = new TextBlock { Text = "Primeiros passos", Style = (Style)recursos["PanelTituloStyle"] };
        _primeirosPassos.Content = new Border
        {
            Style = (Style)recursos["CardPanelStyle"],
            Padding = new Thickness(20, 16, 20, 18),
            Margin = new Thickness(0, 0, 0, 16),
            Child = UiApoio.Coluna(14, titulo,
                Passo(1, temDestino, "Escolha onde guardar os backups",
                    "Um pendrive, HD externo ou pasta do OneDrive/Google Drive. Sem isso, um defeito no computador leva todos os dados.", "Ir para Backup", "Backup"),
                Passo(2, temPessoas, "Cadastre as pessoas da família (opcional)",
                    "Em Bens, com o tipo \"Pessoa (titular)\": cada bem pode ter um responsável, e convênios e gastos de saúde são de uma pessoa.", "Ir para Bens", "Bens"),
                Passo(3, false, "Cadastre o primeiro bem",
                    "Comece pelos de maior valor ou com garantia. Uma planilha com vários bens também pode ser importada.", "Ir para Bens", "Bens"))
        };
    }

    // ------------------------------------------------------------------ o que fazer agora

    private static readonly string[] NomesGrupos = ["Vencido", "Próximos 7 dias", "Próximos 30 dias", "Mais adiante", "Sem prazo"];

    /// <summary>0 = vencido, 1 = próximos 7 dias, 2 = próximos 30 dias, 3 = depois, 4 = sem prazo.</summary>
    internal static int GrupoPrazo(DateOnly? prazo, DateOnly hoje) => prazo switch
    {
        null => 4,
        { } data when data < hoje => 0,
        { } data when data <= hoje.AddDays(7) => 1,
        { } data when data <= hoje.AddDays(30) => 2,
        _ => 3
    };

    private static TextBlock TituloGrupo(string texto) => new()
    {
        Text = texto,
        FontSize = 11.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = (Brush)Application.Current.Resources["TextMuted"],
        Margin = new Thickness(18, 14, 18, 4)
    };

    private sealed record Prioridade(string Categoria, string Bem, string Detalhe, string ClasseCss, DateOnly? Prazo, int Severidade, string Modulo);

    private static string CategoriaAlerta(TipoAlerta tipo) => tipo switch
    {
        TipoAlerta.GarantiaVencendo or TipoAlerta.GarantiaVencida => "Garantia",
        TipoAlerta.ManutencaoProxima or TipoAlerta.ManutencaoAtrasada => "Manutenção",
        TipoAlerta.ConvenioVencendo or TipoAlerta.ConvenioVencido => "Convênio",
        TipoAlerta.DocumentoAusente => "Nota fiscal",
        TipoAlerta.DocumentoVencendo or TipoAlerta.DocumentoVencido => "Documento",
        TipoAlerta.LicenciamentoVencendo or TipoAlerta.LicenciamentoVencido => "Licenciamento",
        TipoAlerta.SeguroVencendo or TipoAlerta.SeguroVencido => "Seguro",
        TipoAlerta.RevisaoVeiculo => "Revisão",
        TipoAlerta.ContaVencendo or TipoAlerta.ContaVencida => "Conta",
        TipoAlerta.ContratoAluguel => "Aluguel",
        _ => "Alerta"
    };

    /// <summary>Linha clicável: leva ao módulo onde a pendência é resolvida.</summary>
    private Border LinhaClicavel(UIElement conteudo, string modulo, string dica)
    {
        var borda = new Border
        {
            BorderBrush = (Brush)Application.Current.Resources["RowDivider"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 0, 18, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = dica,
            Child = conteudo
        };
        borda.MouseEnter += (_, _) => borda.Background = (Brush)Application.Current.Resources["BgSurface1"];
        borda.MouseLeave += (_, _) => borda.Background = Brushes.Transparent;
        borda.MouseLeftButtonUp += (_, _) =>
        {
            _janelaTodas?.Close();
            _irParaModulo(modulo);
        };
        return borda;
    }

    private UIElement LinhaPrioridade(Prioridade prioridade)
    {
        var recursos = Application.Current.Resources;
        var badge = EtiquetaApoio.CriarEtiqueta(prioridade.Categoria, prioridade.ClasseCss);
        badge.VerticalAlignment = VerticalAlignment.Center;

        var bemLabel = new TextBlock
        {
            Text = prioridade.Bem,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)recursos["TextTitle"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var detalheLabel = new TextBlock
        {
            Text = prioridade.Detalhe,
            FontSize = 12,
            Foreground = (Brush)recursos["TextSecondary"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var textos = UiApoio.Coluna(2, bemLabel, detalheLabel);
        textos.VerticalAlignment = VerticalAlignment.Center;
        textos.Margin = new Thickness(10, 0, 10, 0);

        var prazoLabel = new TextBlock
        {
            Text = Formatador.Data(prioridade.Prazo),
            FontSize = 12,
            Foreground = (Brush)recursos["TextSecondary"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        var grade = new Grid { Height = 54 };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
        Grid.SetColumn(badge, 0);
        Grid.SetColumn(textos, 1);
        Grid.SetColumn(prazoLabel, 2);
        grade.Children.Add(badge);
        grade.Children.Add(textos);
        grade.Children.Add(prazoLabel);

        return LinhaClicavel(grade, prioridade.Modulo, $"{prioridade.Bem}: {prioridade.Detalhe}\nClique para abrir {prioridade.Modulo}.");
    }

    private static TextBlock TextoVazio(string texto) => new()
    {
        Text = texto,
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)Application.Current.Resources["TextSecondary"],
        Margin = new Thickness(18, 14, 18, 14)
    };
}
