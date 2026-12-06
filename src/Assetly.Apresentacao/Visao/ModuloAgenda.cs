using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using Assetly.Aplicacao.CasoDeUso;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Agenda: todas as datas (garantias, documentos, manutenções, contas, faturas, licenciamento, seguro...) num lugar só.
/// Desenho do protótipo: linha do tempo agrupada por urgência e, ao lado, o mini-calendário do mês e a exportação para o celular.
/// Clicar num item mostra o detalhe e leva ao módulo dele.</summary>
internal sealed class ModuloAgenda : IModulo, IPagina
{
    internal const string TituloModulo = "Agenda";
    private const int DiasPassados = 365;
    private const int DiasFuturos = 365;
    private const int DiasIcs = 90;

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irParaModulo;
    private readonly TextBox _busca;
    private readonly Border _linhaDoTempo = Card(new Thickness(0));
    private readonly Border _calendario = Card(new Thickness(20, 18, 20, 18));
    private readonly TextBlock _textoIcs = new() { FontSize = 13, Foreground = Pincel("Text2"), TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
    private IReadOnlyList<EventoAgenda> _eventos = [];
    private DateOnly _mesCalendario = new(Hoje().Year, Hoje().Month, 1);

    public string Titulo => "Próximos";
    public string Descricao => "Vencimentos por data";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador { get; private set; }

    internal ModuloAgenda(ContextoAplicacao contexto, Action<string> irParaModulo)
    {
        _contexto = contexto;
        _irParaModulo = irParaModulo;
        FrameworkElement? direitaCabecalho = null;
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar na agenda", "Novo lembrete", () => MenuNovoLembrete(((Panel)direitaCabecalho!).Children[^1]));
        direitaCabecalho = direita;
        _busca = busca;
        _busca.TextChanged += (_, _) => MostrarLinhaDoTempo();
        InserirNoCabecalho(direita, ((Panel)direita).Children.Count - 1, AcoesApoio.BotaoMais(
            ("Exportar para o calendário (.ics)…", ExportarIcs, true),
            ("Manter o calendário sempre atualizado (pasta da nuvem)…", ConfigurarExportacaoAutomatica, true)));
        var cabecalho = CabecalhoTela(TituloModulo,
            "Todos os prazos e compromissos, de todos os módulos. Pendências se resolvem sozinhas quando o registro é corrigido.", direita);
        cabecalho.Margin = new Thickness(0, 0, 0, 18);

        var lateral = new StackPanel { Children = { _calendario, Margem(CardIcs(), new Thickness(0, 20, 0, 0)) } };
        _linhaDoTempo.VerticalAlignment = VerticalAlignment.Top;
        var corpo = new Grid();
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        corpo.Children.Add(_linhaDoTempo);
        Grid.SetColumn(lateral, 2);
        corpo.Children.Add(lateral);
        var rolagem = new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        // Lugar das abas logo abaixo do cabeçalho, como nas telas de tabela (ver ModuloComAbas).
        var abas = new ContentControl { Focusable = false };
        var raiz = new Grid { Margin = UiApoio.MargemPagina, Tag = abas };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(abas, 1);
        Grid.SetRow(rolagem, 2);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(abas);
        raiz.Children.Add(rolagem);
        raiz.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                _busca.Focus();
                e.Handled = true;
            }
        };
        Conteudo = raiz;
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        _eventos = _contexto.AgendaVencimentos().Eventos(hoje.AddDays(-DiasPassados), hoje.AddDays(DiasFuturos));
        Contador = _eventos.Count(e => e.Pendente && e.Data >= hoje && e.Data <= hoje.AddDays(7));
        var noIcs = ParaIcs(hoje).Count;
        _textoIcs.Text = $"Gera um arquivo .ics com os próximos {DiasIcs} dias ({Quantos(noIcs, "item", "itens")}). Valores não vão no arquivo, só títulos e datas.";
        MostrarLinhaDoTempo();
        MostrarCalendario();
    }

    private List<EventoAgenda> ParaIcs(DateOnly hoje) => _eventos.Where(e => e.Pendente && e.Data <= hoje.AddDays(DiasIcs)).ToList();

    /// <summary>Cor, fundo do selo e título de cada faixa de urgência.</summary>
    private static (string Cor, string Fundo, string Titulo) Faixa(UrgenciaAgenda urgencia) => urgencia switch
    {
        UrgenciaAgenda.Vencido => ("StatusVencido", "StatusVencidoBg", "Vencidos"),
        UrgenciaAgenda.ProximosSeteDias => ("StatusEmBreve", "StatusEmBreveBg", "Próximos 7 dias"),
        UrgenciaAgenda.AteOFimDoMes => ("StatusInfo", "StatusInfoBg", "Até o fim do mês"),
        _ => ("Text2", "StatusNeutroBg", "Mais adiante")
    };

    private void MostrarLinhaDoTempo()
    {
        var hoje = Hoje();
        var termo = _busca.Text.Trim();
        var eventos = termo.Length == 0 ? _eventos
            : _eventos.Where(e => $"{e.Titulo} {e.Detalhe} {e.Modulo} {Onde(e)}".Contains(termo, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var grupos = AgendaVencimentos.Agrupar(eventos, hoje);
        var pilha = new StackPanel();
        foreach (var grupo in grupos)
        {
            var (cor, fundo, titulo) = Faixa(grupo.Urgencia);
            var ponto = new Ellipse { Width = 7, Height = 7, Fill = Pincel(cor), VerticalAlignment = VerticalAlignment.Center };
            pilha.Children.Add(new Border
            {
                Background = Pincel("LinhaDia"),
                BorderBrush = Pincel("LineSoft"),
                BorderThickness = new Thickness(0, pilha.Children.Count == 0 ? 0 : 1, 0, 1),
                Padding = new Thickness(20, 14, 20, 8),
                Child = UiApoio.Linha(8, ponto, Texto(titulo, 13, cor, FontWeights.SemiBold), Texto(grupo.Eventos.Count.ToString(PtBr), 13, "Text3"))
            });
            foreach (var evento in grupo.Eventos)
            {
                pilha.Children.Add(Linha(evento, grupo.Urgencia, cor, fundo, hoje));
            }
        }

        _linhaDoTempo.Padding = grupos.Count == 0 ? new Thickness(24, 20, 24, 20) : new Thickness(0);
        _linhaDoTempo.Child = grupos.Count > 0 ? UiApoio.RecortarCantos(pilha, 11)
            : Vazio(termo.Length > 0 ? "Nada em aberto com esse texto."
                : $"Nada em aberto nos próximos {AgendaVencimentos.DiasMaisAdiante} dias. Garantias, documentos com validade, manutenções, contas, licenciamento, seguros e faturas aparecem aqui pela data.");
    }

    /// <summary>Linha: dia grande com o mês (vencidos e outros meses) ou o dia da semana, título, "ícone Módulo · registro", valor e selo do prazo.</summary>
    private Button Linha(EventoAgenda evento, UrgenciaAgenda urgencia, string cor, string fundo, DateOnly hoje)
    {
        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });

        var outroMes = urgencia == UrgenciaAgenda.Vencido || evento.Data.Month != hoje.Month || evento.Data.Year != hoje.Year;
        var embaixo = evento.Data.ToString(outroMes ? "MMM" : "ddd", PtBr).TrimEnd('.');
        var dia = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var texto in new[] { Texto(evento.Data.Day.ToString("00", PtBr), 18, "Text1", FontWeights.SemiBold), Texto(embaixo, 11, "Text3") })
        {
            texto.HorizontalAlignment = HorizontalAlignment.Center;
            texto.LineHeight = texto.FontSize * 1.1;
            dia.Children.Add(texto);
        }

        var titulo = Texto(evento.Titulo, 14, "Text1", FontWeights.Medium);
        titulo.TextTrimming = TextTrimming.CharacterEllipsis;
        var onde = Texto(Onde(evento), 12, "Text2");
        onde.TextTrimming = TextTrimming.CharacterEllipsis;
        var icone = Margem(Icone.Criar(IconeDe(evento), 13, Pincel("Text3")), new Thickness(0, 0, 6, 0));
        DockPanel.SetDock(icone, Dock.Left);
        var meio = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0),
            Children = { titulo, Margem(new DockPanel { Children = { icone, onde } }, new Thickness(0, 2, 0, 0)) } };
        Grid.SetColumn(meio, 1);

        var valor = Texto(evento.Valor is { } v ? (evento.Moeda == ApoioFichas.MoedaPadrao ? Centavos(v) : Formatador.Valor(v, evento.Moeda)) : string.Empty, 14, "Text1");
        valor.VerticalAlignment = VerticalAlignment.Center;
        valor.Margin = new Thickness(0, 0, 16, 0);
        Grid.SetColumn(valor, 2);

        var selo = new Border
        {
            Background = Pincel(fundo),
            CornerRadius = new CornerRadius(4),
            Height = 22,
            Padding = new Thickness(8, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = Formatador.Prazo(evento.Data, hoje), FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Pincel(cor), VerticalAlignment = VerticalAlignment.Center }
        };
        Grid.SetColumn(selo, 3);
        grade.Children.Add(dia);
        grade.Children.Add(meio);
        grade.Children.Add(valor);
        grade.Children.Add(selo);

        var botao = new Button { Style = (Style)Recursos["LinhaListaStyle"], Padding = new Thickness(20, 10, 20, 10), BorderThickness = new Thickness(0, 0, 0, 1), Content = grade };
        System.Windows.Automation.AutomationProperties.SetName(botao, $"{evento.Titulo}, {Formatador.Data(evento.Data)}, {Formatador.Prazo(evento.Data, hoje)}");
        botao.Click += (_, _) => ExecutarComTratamento(() => AbrirFicha(evento));
        return botao;
    }

    /// <summary>"Módulo · registro" da linha: a área do Assetly e o bem, a pessoa ou a aba de onde o prazo vem.</summary>
    internal static string Onde(EventoAgenda e)
    {
        var detalhe = e.Detalhe.Split(" · ")[0].Trim();
        string Com(string area, string registro) => registro.Length > 0 && registro != "—" ? $"{area} · {registro}" : area;
        return e.Modulo switch
        {
            "Garantias" => "Bens · Garantias",
            "Manutenções" or "Documentos" => Com("Bens", detalhe),
            "Saúde da família" or "Convênios" => Com("Saúde", detalhe),
            "Finanças" => e.Chave.StartsWith("fatura-", StringComparison.Ordinal) ? "Finanças · Cartões" : "Finanças · Lançamentos",
            "Investimentos" => "Investimentos · Imposto de renda",
            "Veículos" when e.Chave.StartsWith("licenciamento-", StringComparison.Ordinal) || e.Chave.StartsWith("seguro-", StringComparison.Ordinal)
                => "Veículos · Documentação",
            _ => Com(e.Modulo, detalhe)
        };
    }

    private static string IconeDe(EventoAgenda e) => e.Modulo switch
    {
        "Garantias" => "shield-check",
        "Manutenções" => "wrench",
        "Documentos" => "file-text",
        "Saúde da família" when e.Titulo.StartsWith("Vacina", StringComparison.Ordinal) => "syringe",
        "Saúde da família" or "Convênios" => "heart-pulse",
        "Veículos" => "car",
        "Imóveis" => "house",
        "Finanças" when e.Chave.StartsWith("fatura-", StringComparison.Ordinal) => "credit-card",
        "Finanças" => "wallet",
        "Investimentos" => "trending-up",
        _ => "calendar-days"
    };

    private void AbrirFicha(EventoAgenda evento) =>
        FichaDialogo.Mostrar(new Ficha(evento.Titulo, null, null,
                evento.Valor is { } v ? (evento.Moeda == ApoioFichas.MoedaPadrao ? Centavos(v) : Formatador.Valor(v, evento.Moeda)) : null,
                $"{Formatador.Data(evento.Data)} · {Formatador.Prazo(evento.Data, Hoje())} · {Onde(evento)}",
            [new SecaoFicha("Detalhe", [], evento.Detalhe.Length == 0 ? null : evento.Detalhe)]),
            new AcaoFicha($"Abrir {evento.Modulo}", () => _irParaModulo(evento.Modulo)), [], [], null);

    /// <summary>Não há lembrete solto: cada prazo nasce no registro dele. O botão leva ao lugar de criar cada tipo.</summary>
    private void MenuNovoLembrete(UIElement botao)
    {
        var menu = new ContextMenu { PlacementTarget = botao, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (texto, icone, destino) in new[]
                 {
                     ("Conta a pagar ou a receber", "wallet", "Lançamentos"),
                     ("Manutenção de um bem", "wrench", "Manutenções"),
                     ("Consulta, exame ou vacina", "heart-pulse", "Compromissos"),
                     ("Documento com validade", "file-text", "Documentos"),
                     ("Garantia", "shield-check", "Garantias")
                 })
        {
            var item = new MenuItem { Header = texto, Icon = Icone.Criar(icone, 15) };
            item.Click += (_, _) => ExecutarComTratamento(() => _irParaModulo(destino));
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    /// <summary>Mini-calendário do mês: hoje com borda teal, dias que já passaram apagados e um ponto pela urgência do dia.</summary>
    private void MostrarCalendario()
    {
        var hoje = Hoje();
        Button Seta(string icone, int meses, string nome)
        {
            var seta = new Button { Style = (Style)Recursos["BotaoTextoStyle"], Padding = new Thickness(0), Height = 24, Content = Icone.Criar(icone, 16, Pincel("Text2")) };
            System.Windows.Automation.AutomationProperties.SetName(seta, nome);
            seta.Click += (_, _) =>
            {
                _mesCalendario = _mesCalendario.AddMonths(meses);
                MostrarCalendario();
            };
            return seta;
        }

        var nomeMes = _mesCalendario.ToString("MMMM 'de' yyyy", PtBr);
        var setas = UiApoio.Linha(6, Seta("chevron-left", -1, "Mês anterior"), Seta("chevron-right", 1, "Próximo mês"));
        DockPanel.SetDock(setas, Dock.Right);
        var topo = new DockPanel { Children = { setas, Texto(char.ToUpperInvariant(nomeMes[0]) + nomeMes[1..], 15, "Text1", FontWeights.SemiBold) } };

        var semana = new UniformGrid { Columns = 7, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var letra in new[] { "D", "S", "T", "Q", "Q", "S", "S" })
        {
            var t = Texto(letra, 11, "Text3");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            semana.Children.Add(t);
        }

        // A urgência mais alta de cada dia com algo em aberto.
        var urgencias = _eventos.Where(e => e.Pendente && e.Data.Year == _mesCalendario.Year && e.Data.Month == _mesCalendario.Month)
            .GroupBy(e => e.Data.Day)
            .ToDictionary(g => g.Key, g => g.Min(e => AgendaVencimentos.Urgencia(e.Data, hoje) ?? UrgenciaAgenda.MaisAdiante));
        var dias = new UniformGrid { Columns = 7, Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < (int)_mesCalendario.DayOfWeek; i++)
        {
            dias.Children.Add(new Border());
        }

        for (var d = 1; d <= DateTime.DaysInMonth(_mesCalendario.Year, _mesCalendario.Month); d++)
        {
            var data = new DateOnly(_mesCalendario.Year, _mesCalendario.Month, d);
            var ponto = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                Fill = urgencias.TryGetValue(d, out var u) ? Pincel(u switch
                {
                    UrgenciaAgenda.Vencido => "StatusVencido",
                    UrgenciaAgenda.ProximosSeteDias => "StatusEmBreve",
                    _ => "StatusInfo"
                }) : Brushes.Transparent };
            var numero = Texto(d.ToString(PtBr), 13, data < hoje ? "Text3" : "Text1");
            numero.HorizontalAlignment = HorizontalAlignment.Center;
            var eHoje = data == hoje;
            dias.Children.Add(new Border
            {
                Height = 36,
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Background = eHoje ? Pincel("TealSoft") : Brushes.Transparent,
                BorderBrush = eHoje ? Pincel("TealEdge") : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { numero, ponto } }
            });
        }

        var legenda = new StackPanel();
        foreach (var (cor, texto) in new[] { ("StatusVencido", "Vencido · precisa de ação"), ("StatusEmBreve", "Vence em até 7 dias"), ("StatusInfo", "Agendado") })
        {
            var item = UiApoio.Linha(8, new Ellipse { Width = 7, Height = 7, Fill = Pincel(cor), VerticalAlignment = VerticalAlignment.Center }, Texto(texto, 12, "Text2"));
            item.Margin = new Thickness(0, legenda.Children.Count == 0 ? 0 : 6, 0, 0);
            legenda.Children.Add(item);
        }

        var rodape = new Border { BorderBrush = Pincel("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Margin = new Thickness(0, 12, 0, 0), Child = legenda };
        _calendario.Child = new StackPanel { Children = { topo, semana, dias, rodape } };
    }

    private Border CardIcs()
    {
        var exportar = new Button
        {
            Style = (Style)Recursos["BotaoSecundarioStyle"],
            Height = 36,
            Background = Pincel("Ink4"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 10, 0, 0),
            Content = UiApoio.Linha(8, Icone.Criar("calendar-plus", 15, Pincel("Teal")), new TextBlock { Text = "Exportar para o calendário", VerticalAlignment = VerticalAlignment.Center })
        };
        System.Windows.Automation.AutomationProperties.SetName(exportar, "Exportar para o calendário");
        exportar.Click += (_, _) => ExecutarComTratamento(ExportarIcs);
        var card = Card(new Thickness(20, 18, 20, 18));
        card.Child = new StackPanel { Children = { Texto("No calendário do celular", 15, "Text1", FontWeights.SemiBold), Margem(_textoIcs, new Thickness(0, 10, 0, 0)), exportar } };
        return card;
    }

    /// <summary>Salva um .ics com o que está em aberto daqui a um ano (lembrete na véspera), para importar no calendário.</summary>
    /// <summary>Pasta escolhida para o .ics ser regravado a cada mudança (opcional, só neste computador).</summary>
    private static string ArquivoConfiguracao(ContextoAplicacao contexto) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(contexto.Bloqueio.Arquivo))!, "agenda-ics.txt");

    internal static string? PastaAutomatica(ContextoAplicacao contexto) =>
        File.Exists(ArquivoConfiguracao(contexto)) && File.ReadAllText(ArquivoConfiguracao(contexto)).Trim() is { Length: > 0 } pasta ? pasta : null;

    /// <summary>Com a opção ligada, regrava "Assetly-agenda.ics" na pasta escolhida (os mesmos eventos são atualizados no
    /// calendário que assina o arquivo). Falhas (pasta fora do ar) não interrompem nada.</summary>
    internal static void ExportarAutomaticamente(ContextoAplicacao contexto)
    {
        if (PastaAutomatica(contexto) is not { } pasta || !Directory.Exists(pasta))
        {
            return;
        }

        try
        {
            var hoje = ContextoApoio.Hoje();
            var eventos = contexto.AgendaVencimentos().Eventos(hoje.AddDays(-DiasPassados), hoje.AddDays(DiasFuturos));
            var arquivo = Path.Combine(pasta, "Assetly-agenda.ics");
            var conteudo = AgendaVencimentos.ParaIcs(eventos, DateTimeOffset.Now);
            // Só regrava quando muda (fora a data de geração), para não acordar a nuvem a cada ciclo.
            string SemCarimbo(string texto) => string.Join("\r\n", texto.Split("\r\n").Where(l => !l.StartsWith("DTSTAMP", StringComparison.Ordinal)));
            if (!File.Exists(arquivo) || SemCarimbo(File.ReadAllText(arquivo)) != SemCarimbo(conteudo))
            {
                File.WriteAllText(arquivo, conteudo, new UTF8Encoding(false));
            }
        }
        catch (Exception excecao) when (excecao is IOException or UnauthorizedAccessException)
        {
            RegistroErros.Registrar("Não foi possível atualizar o .ics da agenda", excecao);
        }
    }

    private void ConfigurarExportacaoAutomatica()
    {
        var atual = PastaAutomatica(_contexto);
        if (atual is not null)
        {
            var escolha = MostrarEscolha("Calendário sempre atualizado", $"O arquivo Assetly-agenda.ics é regravado a cada mudança em:\n{atual}",
                "Trocar a pasta", "Desligar", "Fechar");
            if (escolha == 1)
            {
                File.Delete(ArquivoConfiguracao(_contexto));
                return;
            }

            if (escolha != 0)
            {
                return;
            }
        }

        var pasta = SelecionarPasta("Pasta para o calendário (uma pasta do OneDrive ou Google Drive permite abrir no celular)", atual);
        if (pasta is null)
        {
            return;
        }

        File.WriteAllText(ArquivoConfiguracao(_contexto), pasta);
        ExportarAutomaticamente(_contexto);
        MostrarInformacao("Calendário sempre atualizado", "Pronto: Assetly-agenda.ics fica sempre em dia nessa pasta. Importe-o uma vez no calendário " +
            "(ou assine o arquivo, se o seu calendário permitir); exportar de novo atualiza os mesmos eventos, sem duplicar.");
    }

    private void ExportarIcs()
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar a agenda para o calendário",
            FileName = $"assetly-agenda-{Hoje():yyyy-MM-dd}.ics",
            Filter = "Calendário (*.ics)|*.ics"
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var eventos = ParaIcs(Hoje());
        File.WriteAllText(dialogo.FileName, AgendaVencimentos.ParaIcs(eventos, DateTimeOffset.Now), new UTF8Encoding(false));
        MostrarInformacao("Agenda exportada", $"{eventos.Count} compromisso(s) com lembrete na véspera em:\n{dialogo.FileName}\n\n"
            + "Importe o arquivo no Google Agenda, no Outlook ou abra-o no celular. Exportar de novo atualiza os mesmos eventos.");
    }
}
