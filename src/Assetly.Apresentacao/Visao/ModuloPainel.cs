using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Alerta;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Garantia;
using Assetly.Dominio.Manutencao;
using Assetly.Dominio.Saude;
using static Assetly.Apresentacao.Visao.ContextoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Painel: uma história em quatro blocos, cada um com uma ação. Quanto valho (patrimônio líquido e do que é feito), como foi o
/// mês (entradas e saídas, pagas e a pagar), o que vence (vencidos e próximos 7 dias) e o que falta (quanto de cada cadastro
/// está completo). Só resume: cada número mora numa tela e o bloco leva até ela. O aviso de backup fica no topo até o primeiro
/// backup. Os bens contam só os em uso (ativos ou em manutenção): garantia vencida de um item descartado não é pendência.
/// </summary>
internal sealed class ModuloPainel : IModulo
{
    /// <summary>Abaixo desta largura de conteúdo os blocos ficam numa coluna só: a janela mínima (980 px, barra em trilho) dá
    /// 916 px; a menor janela com a barra larga (1180 px) dá 948.</summary>
    private const double LarguraDuasColunas = 932;
    private const int VencidosNoPainel = 6;
    private const int ProximosNoPainel = 3;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irPara;
    private readonly TextBlock _subtitulo;
    private readonly ContentControl _avisoBackup = new() { Focusable = false };
    private readonly ContentControl _primeirosPassos = new() { Focusable = false };
    private readonly Grid _grade = new();
    private readonly Border _patrimonio = Card(new Thickness(24));
    private readonly Border _mes = Card(new Thickness(24));
    private readonly Border _atencao = Card(new Thickness(0));
    private readonly Border _cadastros = Card(new Thickness(24, 20, 24, 20));
    private readonly StackPanel _pagina = new();
    private bool? _umaColuna;

    public string Titulo => "Painel";
    public string Descricao => "Patrimônio, mês e pendências";
    public bool ComContador => false;
    public UIElement Conteudo { get; }
    public int Contador => 0;

    internal ModuloPainel(ContextoAplicacao contexto, Action<string> irPara)
    {
        _contexto = contexto;
        _irPara = irPara;

        // Notificar dispara o ciclo completo da tela principal: reprocessa os alertas automáticos e atualiza todos os módulos.
        var mais = AcoesApoio.BotaoMais(("Verificar pendências de novo agora", _contexto.NotificarAlteracao, true));
        var cabecalho = LayoutApoio.CabecalhoTela("Painel", string.Empty, mais);
        _subtitulo = (TextBlock)((StackPanel)((Grid)cabecalho).Children[0]).Children[1]; // a linha de baixo do título (CabecalhoTela)

        foreach (var largura in new[] { 1.75, 1 })
        {
            _grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(largura, GridUnitType.Star) });
        }

        _grade.Children.Add(_patrimonio);
        _grade.Children.Add(_mes);
        _grade.Children.Add(_atencao);
        _grade.Children.Add(_cadastros);

        _pagina.Children.Add(cabecalho);
        _pagina.Children.Add(_avisoBackup);
        _pagina.Children.Add(_primeirosPassos);
        _pagina.Children.Add(_grade);
        var rolagem = new ScrollViewer { Content = _pagina, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        rolagem.SizeChanged += (_, e) => Distribuir(e.NewSize.Width < LarguraDuasColunas);
        Distribuir(false);
        Conteudo = rolagem;
    }

    /// <summary>Grade 1,75fr / 1fr com 20 px entre os blocos; na janela mínima, uma coluna com rolagem e margens menores.</summary>
    private void Distribuir(bool umaColuna)
    {
        if (_umaColuna == umaColuna)
        {
            return;
        }

        _umaColuna = umaColuna;
        _pagina.Margin = umaColuna ? new Thickness(20, 20, 20, 24) : new Thickness(32, 28, 32, 32);
        _grade.ColumnDefinitions[1].Width = umaColuna ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        _grade.RowDefinitions.Clear();
        var blocos = new[] { _patrimonio, _mes, _atencao, _cadastros };
        for (var i = 0; i < (umaColuna ? 4 : 2); i++)
        {
            _grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < blocos.Length; i++)
        {
            var coluna = umaColuna ? 0 : i % 2;
            var linha = umaColuna ? i : i / 2;
            Grid.SetColumn(blocos[i], coluna);
            Grid.SetRow(blocos[i], linha);
            blocos[i].Margin = new Thickness(0, linha == 0 ? 0 : 20, !umaColuna && coluna == 0 ? 20 : 0, 0);
        }

        foreach (UIElement filho in _pagina.Children)
        {
            ((FrameworkElement)filho).Margin = new Thickness(0, 0, 0, ReferenceEquals(filho, _grade) ? 0 : 20);
        }
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var agora = DateTime.Now;
        var data = agora.ToString("dddd, d 'de' MMMM 'de' yyyy", PtBr);
        _subtitulo.Text = $"{char.ToUpper(data[0], PtBr)}{data[1..]} · atualizado às {agora:HH:mm}";

        var bens = _contexto.ListarBens().Executar();
        var documentos = _contexto.ListarDocumentos().Executar();
        AtualizarAvisoBackup(bens.Count > 0 || documentos.Count > 0);
        AtualizarPrimeirosPassos(bens);

        var resumoBens = _contexto.CalcularPatrimonio().Executar(hoje);
        _patrimonio.Child = BlocoPatrimonio(_contexto.PatrimonioConsolidado(hoje), resumoBens);
        _mes.Child = BlocoMes(hoje);
        _atencao.Child = BlocoAtencao(hoje, bens);
        _cadastros.Child = BlocoCadastros(hoje, bens);
    }

    // ------------------------------------------------------------------ backup

    /// <summary>Faixa vermelha a 8% com shield-alert, a primeira frase em negrito e "Fazer backup agora". Lembrete que não é
    /// urgente (backup antigo) fica num card neutro com o ícone em âmbar.</summary>
    private void AtualizarAvisoBackup(bool temDados)
    {
        var aviso = Aplicacao.CasoDeUso.LembreteBackup.Avaliar(_contexto.ObterConfiguracaoBackup().Executar(), DateTimeOffset.Now, temDados,
            _contexto.FalhaBackupAutomatico);
        if (aviso is null)
        {
            _avisoBackup.Content = null;
            _avisoBackup.Visibility = Visibility.Collapsed;
            return;
        }

        var critico = aviso.Critico;
        var fim = aviso.Mensagem.IndexOf(". ", StringComparison.Ordinal);
        var texto = new TextBlock { FontSize = 14, Foreground = Pincel("Text1"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        texto.Inlines.Add(new System.Windows.Documents.Run(fim < 0 ? aviso.Mensagem : aviso.Mensagem[..(fim + 1)]) { FontWeight = FontWeights.SemiBold });
        if (fim >= 0)
        {
            texto.Inlines.Add(new System.Windows.Documents.Run(" " + aviso.Mensagem[(fim + 2)..]) { Foreground = Pincel("TextMid") });
        }

        var botao = new Button
        {
            Style = (Style)Recursos["BotaoSecundarioStyle"],
            Height = 32,
            Padding = new Thickness(12, 0, 12, 0),
            Background = Brushes.Transparent,
            BorderBrush = Pincel(critico ? "StatusVencidoLinha" : "LineStrong"),
            Content = new TextBlock { Text = "Fazer backup agora", FontWeight = FontWeights.SemiBold, Foreground = Pincel(critico ? "StatusVencidoText" : "Text1") },
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, "Fazer backup agora");
        botao.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara("Backup"));
        var icone = Icone.Criar("shield-alert", 18, Pincel(critico ? "StatusVencido" : "StatusEmBreve"));
        icone.Margin = new Thickness(0, 0, 12, 0);
        icone.VerticalAlignment = VerticalAlignment.Center;
        var linha = new DockPanel { Children = { icone, botao, texto } };
        DockPanel.SetDock(icone, Dock.Left);
        DockPanel.SetDock(botao, Dock.Right);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(texto, System.Windows.Automation.AutomationLiveSetting.Polite);
        _avisoBackup.Content = new Border
        {
            Background = Pincel(critico ? "StatusVencidoFaixa" : "Ink2"),
            BorderBrush = Pincel(critico ? "StatusVencidoLinha" : "Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)Recursos["RadiusCard"],
            Padding = new Thickness(16, 12, 14, 12),
            Child = linha
        };
        _avisoBackup.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------ (a) quanto valho

    private UIElement BlocoPatrimonio(PatrimonioConsolidado consolidado, Aplicacao.CasoDeUso.ResumoPatrimonio resumoBens)
    {
        var rotulo = Texto("Patrimônio líquido", 13, "Text2");
        var info = Icone.Criar("info", 13, Pincel("Text3"));
        info.Margin = new Thickness(6, 0, 0, 0);
        info.VerticalAlignment = VerticalAlignment.Center;
        var linhaRotulo = new StackPanel { Orientation = Orientation.Horizontal, Children = { rotulo, info } };
        linhaRotulo.ToolTip = "Bens (valor estimado hoje) + contas + investimentos − financiamentos, empréstimos e faturas de cartão.";
        linhaRotulo.Background = Brushes.Transparent;
        var valor = Texto(Inteiro(consolidado.Liquido), 44, "Text1", FontWeights.SemiBold);
        valor.Margin = new Thickness(0, 6, 0, 6);
        var esquerda = new StackPanel { Children = { linhaRotulo, valor, Texto("bens, investimentos e contas, menos dívidas", 13, "Text2") } };

        var topo = new DockPanel { LastChildFill = true };
        if (Sparkline(resumoBens.Evolucao) is { } grafico)
        {
            var legenda = Texto($"valor dos bens · {resumoBens.Evolucao[0].Ano} → {resumoBens.Evolucao[^1].Ano}", 12, "Text3");
            legenda.HorizontalAlignment = HorizontalAlignment.Right;
            legenda.Margin = new Thickness(0, 6, 0, 0);
            var direita = new StackPanel { Children = { grafico, legenda }, Margin = new Thickness(16, 0, 0, 0) };
            DockPanel.SetDock(direita, Dock.Right);
            topo.Children.Add(direita);
        }

        topo.Children.Add(esquerda);

        var partes = new (string Nome, decimal Valor, string Cor)[]
        {
            ("Bens", consolidado.Bens, "Serie1"),
            ("Investimentos", consolidado.Investimentos, "Serie2"),
            ("Contas", consolidado.Contas, "Serie3")
        };
        var positivas = partes.Where(p => p.Valor > 0).ToList();
        var total = positivas.Sum(p => p.Valor);
        var composicao = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
        if (total > 0)
        {
            // Barra empilhada de 10 px com 2 px entre as partes.
            var barra = new Grid { Height = 10 };
            foreach (var parte in positivas)
            {
                barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)(parte.Valor / total), GridUnitType.Star) });
                var segmento = new Rectangle { Fill = Pincel(parte.Cor), Margin = new Thickness(0, 0, barra.Children.Count < positivas.Count - 1 ? 2 : 0, 0) };
                Grid.SetColumn(segmento, barra.Children.Count);
                barra.Children.Add(segmento);
            }

            composicao.Children.Add(UiApoio.RecortarCantos(barra, 5));
        }

        var legendas = new UniformGrid { Columns = 4, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var parte in partes)
        {
            legendas.Children.Add(ItemLegenda(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = Pincel(parte.Cor) }, parte.Nome, Inteiro(parte.Valor)));
        }

        legendas.Children.Add(ItemLegenda(new Border { Width = 8, Height = 2, Background = Pincel("StatusVencido") }, "Dívidas",
            consolidado.TotalDividas == 0 ? Inteiro(0) : "− " + Inteiro(consolidado.TotalDividas)));
        composicao.Children.Add(legendas);

        var endividamento = consolidado.TotalAtivos > 0 ? consolidado.TotalDividas / consolidado.TotalAtivos : 0;
        var liquidez = consolidado.TotalAtivos > 0 ? (consolidado.Contas + consolidado.Investimentos) / consolidado.TotalAtivos : 0;
        var rodape = Rodape(consolidado.TotalDividas == 0
                ? $"Sem dívidas · liquidez de {liquidez.ToString("P1", PtBr)}"
                : $"Dívidas são {endividamento.ToString("P1", PtBr)} do que você tem · liquidez de {liquidez.ToString("P1", PtBr)}",
            "Ver patrimônio", "Patrimônio");
        ((FrameworkElement)rodape).ToolTip = "Liquidez: a parte do patrimônio em contas e investimentos, que vira dinheiro rápido. Imóveis e veículos levam meses para vender.";
        return new StackPanel { Children = { topo, composicao, rodape } };
    }

    /// <summary>Sparkline de 200×56 do valor dos bens ano a ano: linha teal de 2 px, área em degradê e o ponto do ano atual.</summary>
    private static FrameworkElement? Sparkline(IReadOnlyList<Aplicacao.CasoDeUso.PontoEvolucao> pontos)
    {
        if (pontos.Count < 2 || pontos.All(p => p.Valor == 0))
        {
            return null;
        }

        const double largura = 200, altura = 56, topo = 10, base_ = 46;
        var minimo = pontos.Min(p => p.Valor);
        var maximo = pontos.Max(p => p.Valor);
        Point Ponto(int i) => new(4 + i * (largura - 8) / (pontos.Count - 1),
            maximo == minimo ? (topo + base_) / 2 : base_ - (double)((pontos[i].Valor - minimo) / (maximo - minimo)) * (base_ - topo));

        var linha = new PathFigure { StartPoint = Ponto(0) };
        var area = new PathFigure { StartPoint = new Point(Ponto(0).X, altura), IsClosed = true };
        area.Segments.Add(new LineSegment(Ponto(0), false));
        for (var i = 1; i < pontos.Count; i++)
        {
            linha.Segments.Add(new LineSegment(Ponto(i), true));
            area.Segments.Add(new LineSegment(Ponto(i), false));
        }

        area.Segments.Add(new LineSegment(new Point(Ponto(pontos.Count - 1).X, altura), false));
        var teal = (Color)Recursos["TealColor"];
        var tela = new Canvas { Width = largura, Height = altura, ClipToBounds = true };
        tela.Children.Add(new Path
        {
            Data = new PathGeometry([area]),
            Fill = new LinearGradientBrush(Color.FromArgb(0x47, teal.R, teal.G, teal.B), Color.FromArgb(0, teal.R, teal.G, teal.B), 90)
        });
        tela.Children.Add(new Path { Data = new PathGeometry([linha]), Stroke = Pincel("Teal"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
        var ultimo = Ponto(pontos.Count - 1);
        var ponto = new Ellipse { Width = 7, Height = 7, Fill = Pincel("Teal") };
        Canvas.SetLeft(ponto, ultimo.X - 3.5);
        Canvas.SetTop(ponto, ultimo.Y - 3.5);
        tela.Children.Add(ponto);
        System.Windows.Automation.AutomationProperties.SetName(tela,
            $"Valor dos bens de {pontos[0].Ano} a {pontos[^1].Ano}: de {Inteiro(pontos[0].Valor)} para {Inteiro(pontos[^1].Valor)}");
        return tela;
    }

    private static StackPanel ItemLegenda(Border amostra, string nome, string valor)
    {
        amostra.VerticalAlignment = VerticalAlignment.Center;
        amostra.Margin = new Thickness(0, 0, 6, 0);
        var valorTexto = Texto(valor, 15, "Text1", FontWeights.SemiBold);
        valorTexto.Margin = new Thickness(0, 2, 12, 0);
        return new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { amostra, Texto(nome, 12, "Text2") } }, valorTexto } };
    }

    // ------------------------------------------------------------------ (b) como foi o mês

    private UIElement BlocoMes(DateOnly hoje)
    {
        var mes = ResultadoDoMes.Calcular(_contexto.LivroCaixa().Movimentos(), hoje, ApoioFichas.MoedaPadrao);
        var nomeMes = hoje.ToDateTime(TimeOnly.MinValue).ToString("MMMM", PtBr);
        var resultado = Texto((mes.Resultado < 0 ? "− " : mes.Resultado > 0 ? "+ " : string.Empty) + Inteiro(Math.Abs(mes.Resultado)), 34, mes.Resultado < 0 ? "StatusVencido" : "StatusEmDia", FontWeights.SemiBold);
        resultado.Margin = new Thickness(0, 6, 0, 6);
        var cabeca = new StackPanel { Children = { Texto($"Resultado de {nomeMes}", 13, "Text2"), resultado, Texto("contando o que ainda vai vencer no mês", 13, "Text2") } };

        var escala = Math.Max(mes.Entradas, mes.Saidas);
        double Fracao(decimal valor) => escala == 0 ? 0 : (double)(valor / escala);
        var entradas = LinhaBarra("Entradas", Centavos(mes.Entradas),
            (Fracao(mes.Entradas), Pincel("Teal")));
        var saidas = LinhaBarra("Saídas", Centavos(mes.Saidas),
            (Fracao(mes.SaidasPagas), Pincel("Text1")), (Fracao(mes.SaidasAPagar), Hachura(3)));
        var legenda = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        legenda.Children.Add(Amostra(Pincel("Text1"), $"pago {Centavos(mes.SaidasPagas)}"));
        legenda.Children.Add(Amostra(Hachura(2), $"a pagar {Centavos(mes.SaidasAPagar)}"));
        saidas.Children.Add(legenda);
        saidas.Margin = new Thickness(0, 12, 0, 0);
        var barras = new StackPanel { Margin = new Thickness(0, 18, 0, 0), Children = { entradas, saidas } };

        var saldo = _contexto.LivroCaixa().Saldos(hoje)
            .Where(s => !s.Conta.Arquivada && !s.Conta.EhCartao && s.Conta.Moeda == ApoioFichas.MoedaPadrao).Sum(s => s.Atual);
        var rodape = Rodape($"Saldo nas contas {Centavos(saldo)}", "Ver finanças", FinancasApoio.TituloModulo);
        DockPanel.SetDock(cabeca, Dock.Top);
        DockPanel.SetDock(barras, Dock.Top);
        DockPanel.SetDock(rodape, Dock.Bottom);
        return new DockPanel { LastChildFill = false, Children = { cabeca, barras, rodape } };
    }

    /// <summary>Rótulo e valor em cima; embaixo a barra de 8 px no trilho Tinta 5, com uma ou mais partes lado a lado.</summary>
    private static StackPanel LinhaBarra(string rotulo, string valor, params (double Fracao, Brush Cor)[] partes)
    {
        var topo = new DockPanel();
        var valorTexto = Texto(valor, 13, "Text1", FontWeights.SemiBold);
        DockPanel.SetDock(valorTexto, Dock.Right);
        topo.Children.Add(valorTexto);
        topo.Children.Add(Texto(rotulo, 13, "Text2"));

        var barra = new Grid { Height = 8, Background = Pincel("Ink5"), Margin = new Thickness(0, 6, 0, 0) };
        var resto = 1 - partes.Sum(p => p.Fracao);
        foreach (var (fracao, cor) in partes)
        {
            barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fracao, GridUnitType.Star) });
            var parte = new Rectangle { Fill = cor };
            Grid.SetColumn(parte, barra.Children.Count);
            barra.Children.Add(parte);
        }

        barra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, resto), GridUnitType.Star) });
        return new StackPanel { Children = { topo, UiApoio.RecortarCantos(barra, 4) } };
    }

    private static StackPanel Amostra(Brush cor, string texto)
    {
        var quadrado = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = cor, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Children = { quadrado, Texto(texto, 12, "Text2") } };
    }

    /// <summary>Listras a 135° em Texto 3 e na cor de hachura: o que ainda vai sair da conta.</summary>
    private static Brush Hachura(double meiaListra)
    {
        var passo = meiaListra * 2 / Math.Sqrt(2);
        var clara = (Color)Recursos["Text3Color"];
        var escura = (Color)Recursos["HachuraColor"];
        return new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            SpreadMethod = GradientSpreadMethod.Repeat,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(passo, passo),
            GradientStops = { new GradientStop(clara, 0), new GradientStop(clara, 0.5), new GradientStop(escura, 0.5), new GradientStop(escura, 1) }
        };
    }

    // ------------------------------------------------------------------ (c) o que vence

    private sealed record Pendencia(string Icone, string Titulo, string Onde, string Valor, DateOnly Prazo, string Destino);

    private UIElement BlocoAtencao(DateOnly hoje, IReadOnlyList<Bem> bens)
    {
        var pendencias = Pendencias(hoje, bens);
        var vencidas = pendencias.Where(p => GrupoPrazo(p.Prazo, hoje) == 0).OrderBy(p => p.Prazo).ToList();
        var proximas = pendencias.Where(p => GrupoPrazo(p.Prazo, hoje) == 1).OrderBy(p => p.Prazo).ToList();

        var titulo = Texto("Precisa de atenção", 17, "Text1", FontWeights.SemiBold);
        var contagem = Texto(vencidas.Count + proximas.Count == 0 ? "nada vencendo" : $"{Quantos(vencidas.Count, "vencido", "vencidos")} · {proximas.Count} nos próximos 7 dias", 13, "Text2");
        contagem.Margin = new Thickness(10, 0, 12, 1);
        contagem.VerticalAlignment = VerticalAlignment.Bottom;
        contagem.TextTrimming = TextTrimming.CharacterEllipsis;
        titulo.VerticalAlignment = VerticalAlignment.Bottom;
        var abrir = Link("Abrir agenda", ModuloAgenda.TituloModulo);
        DockPanel.SetDock(abrir, Dock.Right);
        DockPanel.SetDock(titulo, Dock.Left);
        var cabeca = new DockPanel { Margin = new Thickness(24, 20, 24, 12), Children = { abrir, titulo, contagem } };

        var lista = new StackPanel { Children = { cabeca } };
        if (vencidas.Count + proximas.Count == 0)
        {
            var vazio = Texto("Nada vencido nem vencendo nos próximos 7 dias. Garantias, contas, manutenções e documentos estão em dia.", 13, "Text2");
            vazio.TextWrapping = TextWrapping.Wrap;
            vazio.Margin = new Thickness(24, 6, 24, 20);
            lista.Children.Add(vazio);
            return lista;
        }

        if (vencidas.Count > 0)
        {
            lista.Children.Add(TituloGrupo("Vencido", "StatusVencido", "StatusVencidoText", false));
            foreach (var pendencia in vencidas.Take(VencidosNoPainel))
            {
                lista.Children.Add(LinhaPendencia(pendencia, hoje, "StatusVencidoText"));
            }
        }

        if (proximas.Count > 0)
        {
            lista.Children.Add(TituloGrupo("Próximos 7 dias", "StatusEmBreve", "StatusEmBreve", vencidas.Count > 0));
            foreach (var pendencia in proximas.Take(ProximosNoPainel))
            {
                lista.Children.Add(LinhaPendencia(pendencia, hoje, "StatusEmBreve"));
            }
        }

        var restantes = Math.Max(0, vencidas.Count - VencidosNoPainel) + Math.Max(0, proximas.Count - ProximosNoPainel);
        var final = proximas.Count > ProximosNoPainel ? $" até {proximas[^1].Prazo:dd/MM}" : " na Agenda";
        var mais = Texto(restantes == 0 ? string.Empty : $"e mais {restantes}{final}", 13, "Text2");
        lista.Children.Add(new Border
        {
            BorderBrush = Pincel("LineSoft"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, restantes == 0 ? 4 : 12, 24, restantes == 0 ? 4 : 18),
            Child = mais
        });
        return lista;
    }

    private static Border TituloGrupo(string texto, string corPonto, string corTexto, bool linhaEmCima) => new()
    {
        BorderBrush = Pincel("LineSoft"),
        BorderThickness = new Thickness(0, linhaEmCima ? 1 : 0, 0, 0),
        Padding = new Thickness(24, linhaEmCima ? 14 : 6, 24, 6),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Ellipse { Width = 7, Height = 7, Fill = Pincel(corPonto), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) },
                Texto(texto, 12, corTexto)
            }
        }
    };

    /// <summary>Tile de ícone, o que é, "Módulo · registro" em cinza, o valor e o tempo relativo na cor do grupo. Leva à tela dona.</summary>
    private Button LinhaPendencia(Pendencia pendencia, DateOnly hoje, string corPrazo)
    {
        var tile = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = (CornerRadius)Recursos["RadiusControl"],
            Background = Pincel("Ink5"),
            Child = Icone.Criar(pendencia.Icone, 16, Pincel("Text2")),
            Margin = new Thickness(0, 0, 12, 0)
        };
        var titulo = Texto(pendencia.Titulo, 14, "Text1", FontWeights.Medium);
        titulo.TextTrimming = TextTrimming.CharacterEllipsis;
        var onde = Texto(pendencia.Onde, 12, "Text2");
        onde.TextTrimming = TextTrimming.CharacterEllipsis;
        onde.Margin = new Thickness(0, 2, 0, 0);
        var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { titulo, onde } };
        var valor = Texto(pendencia.Valor, 14, "Text1");
        valor.VerticalAlignment = VerticalAlignment.Center;
        valor.Margin = new Thickness(16, 0, 16, 0);
        var quando = Texto(Formatador.Prazo(pendencia.Prazo, hoje), 12, corPrazo);
        quando.Width = 96;
        quando.TextAlignment = TextAlignment.Right;
        quando.VerticalAlignment = VerticalAlignment.Center;

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(textos, 1);
        Grid.SetColumn(valor, 2);
        Grid.SetColumn(quando, 3);
        grade.Children.Add(tile);
        grade.Children.Add(textos);
        grade.Children.Add(valor);
        grade.Children.Add(quando);

        var linha = new Button
        {
            Style = (Style)Recursos["LinhaListaStyle"],
            Content = grade,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        System.Windows.Automation.AutomationProperties.SetName(linha, $"{pendencia.Titulo}, {pendencia.Onde}, {quando.Text}");
        linha.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara(pendencia.Destino));
        return linha;
    }

    /// <summary>Alertas abertos e contas do financeiro com prazo, como linhas da lista: título curto (o que vence), onde mora e o valor
    /// quando há (conta de veículo ou imóvel, lançamento).</summary>
    private List<Pendencia> Pendencias(DateOnly hoje, IReadOnlyList<Bem> bens)
    {
        var nomes = bens.ToDictionary(b => b.Id, b => b.Nome.Valor);
        var veiculos = _contexto.ListarVeiculos().Executar().Select(v => v.BemId).ToHashSet();
        var imoveis = _contexto.ListarImoveis().Executar().Select(i => i.BemId).ToHashSet();
        var despesas = _contexto.ListarDespesas().Executar().ToDictionary(d => d.Id.Valor);
        var lista = new List<Pendencia>();
        foreach (var alerta in _contexto.ListarAlertas().Executar().Where(a => a.EstaAcionavel() && a.PrazoEm is not null))
        {
            var destino = ModuloDoAlerta.Titulo(alerta, veiculos, imoveis);
            var (modulo, icone) = ModuloEIcone(destino);
            var valor = alerta.OrigemId is { } origem && despesas.TryGetValue(origem, out var despesa) ? Formatador.Dinheiro(despesa.Valor) : string.Empty;
            lista.Add(new Pendencia(icone, TituloCurto(alerta.Mensagem), $"{modulo} · {nomes.GetValueOrDefault(alerta.BemId, "—")}", valor, alerta.PrazoEm!.Value, destino));
        }

        foreach (var pendencia in _contexto.PlanejamentoFinanceiro().Pendencias(hoje).Where(p => p.Prazo is not null))
        {
            var dois = pendencia.Mensagem.IndexOf(": ", StringComparison.Ordinal);
            var titulo = dois < 0 ? pendencia.Titulo : pendencia.Mensagem[..dois];
            var valor = System.Text.RegularExpressions.Regex.Match(pendencia.Mensagem, @"R\$\s?[\d\.]+,\d{2}").Value;
            lista.Add(new Pendencia("wallet", titulo, $"{FinancasApoio.TituloModulo} · {pendencia.Titulo}", valor, pendencia.Prazo!.Value, FinancasApoio.TituloModulo));
        }

        return lista;
    }

    /// <summary>"Conta vencida em 25/11/2026: IPVA (2/3)." → "IPVA (2/3)"; "Garantia vencida em 30/11/2026." → "Garantia vencida".</summary>
    internal static string TituloCurto(string mensagem)
    {
        var texto = mensagem.TrimEnd('.');
        var dois = texto.IndexOf(": ", StringComparison.Ordinal);
        if (dois >= 0)
        {
            return texto[(dois + 2)..];
        }

        foreach (var corte in new[] { " em ", " desde " })
        {
            var posicao = texto.IndexOf(corte, StringComparison.Ordinal);
            if (posicao > 0)
            {
                return texto[..posicao];
            }
        }

        return texto;
    }

    /// <summary>O módulo (dos 9) e o ícone dele para o nome de destino de um alerta.</summary>
    private static (string Modulo, string Icone) ModuloEIcone(string destino) => destino switch
    {
        "Garantias" => ("Bens", "shield-check"),
        "Manutenções" => ("Bens", "wrench"),
        "Documentos" => ("Bens", "file-text"),
        "Convênios" => ("Saúde", "heart-pulse"),
        ModulosVeiculoImovel.TituloAutomoveis => (ModulosVeiculoImovel.TituloAutomoveis, "car"),
        ModulosVeiculoImovel.TituloImoveis => (ModulosVeiculoImovel.TituloImoveis, "house"),
        _ => ("Bens", "package")
    };

    // ------------------------------------------------------------------ (d) o que falta

    /// <summary>Quanto de cada área está completo: uma célula por item (teal = ok; âmbar ou vermelho escuro = falta) e a nota do
    /// que falta. Só aparecem as áreas com algum cadastro.</summary>
    private UIElement BlocoCadastros(DateOnly hoje, IReadOnlyList<Bem> bens)
    {
        var emUso = bens.Where(b => b.Tipo != TipoBem.Pessoa && b.Status is StatusBem.Ativo or StatusBem.EmManutencao).Select(b => b.Id).ToHashSet();
        var semNota = _contexto.ListarAlertas().Executar().Count(a => a.EstaAcionavel() && a.Tipo == TipoAlerta.DocumentoAusente);
        var areas = new List<(string Nome, int Ok, int Total, string Nota, bool Vencido, string Destino)>();
        if (emUso.Count > 0)
        {
            var falta = Math.Min(semNota, emUso.Count);
            areas.Add(("Notas fiscais", emUso.Count - falta, emUso.Count, falta == 0 ? "todos os bens com nota" : $"{Quantos(falta, "bem", "bens")} sem nota fiscal", false, "Documentos"));
        }

        var garantias = _contexto.ListarGarantias().Executar().Where(g => emUso.Contains(g.BemId) && g.StatusEm(hoje) != StatusGarantia.NaoIniciada).ToList();
        if (garantias.Count > 0)
        {
            var vencidas = garantias.Count(g => g.StatusEm(hoje) == StatusGarantia.Vencida);
            areas.Add(("Garantias em vigor", garantias.Count - vencidas, garantias.Count, vencidas == 0 ? "todas em vigor" : Quantos(vencidas, "vencida", "vencidas"), true, "Garantias"));
        }

        var manutencoes = _contexto.ListarManutencoes().Executar()
            .Where(m => emUso.Contains(m.BemId) && m.StatusEm(hoje) is StatusManutencao.Agendada or StatusManutencao.Atrasada).ToList();
        if (manutencoes.Count > 0)
        {
            var atrasadas = manutencoes.Count(m => m.StatusEm(hoje) == StatusManutencao.Atrasada);
            areas.Add(("Manutenções no prazo", manutencoes.Count - atrasadas, manutencoes.Count, atrasadas == 0 ? "nenhuma atrasada" : Quantos(atrasadas, "atrasada", "atrasadas"), true, "Manutenções"));
        }

        var convenios = _contexto.ListarSaude().Executar().Where(s => s.StatusEm(hoje) is not (StatusSaude.Cancelada or StatusSaude.NaoIniciada)).ToList();
        if (convenios.Count > 0)
        {
            var vencidos = convenios.Count(s => s.StatusEm(hoje) == StatusSaude.Vencida);
            areas.Add(("Convênios vigentes", convenios.Count - vencidos, convenios.Count, vencidos == 0 ? "todos vigentes" : Quantos(vencidos, "vencido", "vencidos"), true, "Convênios"));
        }

        var subtitulo = Texto("quanto de cada área está completo", 13, "Text2");
        subtitulo.Margin = new Thickness(0, 4, 0, 0);
        var cabeca = new StackPanel { Children = { Texto("Cadastros", 17, "Text1", FontWeights.SemiBold), subtitulo } };
        var conteudo = new StackPanel();
        foreach (var area in areas)
        {
            conteudo.Children.Add(LinhaCadastro(area.Nome, area.Ok, area.Total, area.Nota, area.Vencido, area.Destino));
        }

        if (areas.Count == 0)
        {
            var vazio = Texto("Aparece aqui quando houver bens, garantias, manutenções ou convênios cadastrados.", 13, "Text2");
            vazio.TextWrapping = TextWrapping.Wrap;
            vazio.Margin = new Thickness(0, 16, 0, 0);
            conteudo.Children.Add(vazio);
        }

        DockPanel.SetDock(cabeca, Dock.Top);
        DockPanel.SetDock(conteudo, Dock.Top);
        var painel = new DockPanel { LastChildFill = false, Children = { cabeca, conteudo } };
        if (semNota > 0 && emUso.Count > 0)
        {
            var icone = Icone.Criar("scan-line", 15, Pincel("Teal"));
            icone.Margin = new Thickness(0, 0, 8, 0);
            var adicionar = new Button
            {
                Style = (Style)Recursos["BotaoSecundarioStyle"],
                Background = Pincel("Ink4"),
                Height = 36,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 16, 0, 0),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icone, Texto(semNota == 1 ? "Adicionar a nota fiscal que falta" : $"Adicionar as {semNota} notas fiscais", 13, "Text1", FontWeights.Medium) } }
            };
            System.Windows.Automation.AutomationProperties.SetName(adicionar, semNota == 1 ? "Adicionar a nota fiscal que falta" : $"Adicionar as {semNota} notas fiscais");
            adicionar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara("Documentos"));
            DockPanel.SetDock(adicionar, Dock.Bottom);
            painel.Children.Add(adicionar);
        }

        return painel;
    }

    private Button LinhaCadastro(string nome, int ok, int total, string nota, bool vencido, string destino)
    {
        var topo = new DockPanel();
        var razao = Texto($"{ok} de {total}", 14, "Text1", FontWeights.SemiBold);
        DockPanel.SetDock(razao, Dock.Right);
        topo.Children.Add(razao);
        topo.Children.Add(Texto(nome, 14, "Text1"));

        // Uma célula por item; com muitos itens, 24 células na mesma proporção.
        var celulas = Math.Min(total, 24);
        var certas = total <= 24 ? ok : (int)Math.Round(ok * 24.0 / total);
        var barra = new UniformGrid { Rows = 1, Columns = celulas, Margin = new Thickness(0, 6, 0, 6) };
        for (var i = 0; i < celulas; i++)
        {
            barra.Children.Add(new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 0, i < celulas - 1 ? 3 : 0, 0),
                Background = Pincel(i < certas ? "Teal" : vencido ? "CelulaFaltaVencido" : "CelulaFaltaAviso")
            });
        }

        var falta = ok < total;
        var linha = new Button
        {
            Style = (Style)Recursos["LinhaListaStyle"],
            Padding = new Thickness(0, 8, 0, 8),
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Children = { topo, barra, Texto(nota, 12, !falta ? "Text2" : vencido ? "StatusVencidoText" : "StatusEmBreve") } }
        };
        System.Windows.Automation.AutomationProperties.SetName(linha, $"{nome}: {ok} de {total}, {nota}");
        linha.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara(destino));
        return linha;
    }

    // ------------------------------------------------------------------ primeiros passos

    /// <summary>Primeiro uso: enquanto nenhum bem foi cadastrado, o painel mostra os três passos que deixam o Assetly útil e
    /// seguro, com o que já foi feito marcado. Some sozinho depois do primeiro bem.</summary>
    private void AtualizarPrimeirosPassos(IReadOnlyList<Bem> bens)
    {
        if (bens.Any(b => b.Tipo != TipoBem.Pessoa))
        {
            _primeirosPassos.Content = null;
            _primeirosPassos.Visibility = Visibility.Collapsed;
            return;
        }

        var temDestino = _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino is not null;
        var temPessoas = bens.Any(b => b.Tipo == TipoBem.Pessoa);

        UIElement Passo(int numero, bool feito, string texto, string detalhe, string botao, string modulo)
        {
            var marca = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = Pincel(feito ? "StatusEmDiaBg" : "TealSoft"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0),
                Child = feito ? Icone.Criar("check", 14, Pincel("StatusEmDia")) : new TextBlock
                {
                    Text = numero.ToString(PtBr),
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Pincel("Teal"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var titulo = Texto(texto, 14, feito ? "Text2" : "Text1", FontWeights.SemiBold);
            var ajuda = Texto(detalhe, 12, "Text2");
            ajuda.TextWrapping = TextWrapping.Wrap;
            var textos = UiApoio.Coluna(2, titulo, ajuda);
            textos.VerticalAlignment = VerticalAlignment.Center;
            var acao = AcoesApoio.BotaoSecundario(botao, () => _irPara(modulo));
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

        var card = Card(new Thickness(24, 20, 24, 20));
        card.Child = UiApoio.Coluna(14, Texto("Primeiros passos", 17, "Text1", FontWeights.SemiBold),
            Passo(1, temDestino, "Escolha onde guardar os backups",
                "Um pendrive, HD externo ou pasta do OneDrive/Google Drive. Sem isso, um defeito no computador leva todos os dados.", "Ir para Backup", "Backup"),
            Passo(2, temPessoas, "Cadastre quem mora com você (opcional)",
                "Em Configurações › Pessoas da família: cada bem pode ter um responsável, e convênios e gastos de saúde são de uma pessoa.", "Ir para Configurações", "Configurações"),
            Passo(3, false, "Cadastre o primeiro bem",
                "Comece pelos de maior valor ou com garantia. Uma planilha com vários bens também pode ser importada.", "Ir para Bens", "Bens"));
        _primeirosPassos.Content = card;
        _primeirosPassos.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>0 = vencido, 1 = próximos 7 dias, 2 = próximos 30 dias, 3 = depois, 4 = sem prazo.</summary>
    internal static int GrupoPrazo(DateOnly? prazo, DateOnly hoje) => prazo switch
    {
        null => 4,
        { } data when data < hoje => 0,
        { } data when data <= hoje.AddDays(7) => 1,
        { } data when data <= hoje.AddDays(30) => 2,
        _ => 3
    };

    private static ResourceDictionary Recursos => Application.Current.Resources;

    private static Brush Pincel(string chave) => (Brush)Recursos[chave];

    private static TextBlock Texto(string texto, double tamanho, string cor, FontWeight? peso = null) => new()
    {
        Text = texto,
        FontSize = tamanho,
        Foreground = Pincel(cor),
        FontWeight = peso ?? FontWeights.Normal
    };

    private static string Inteiro(decimal valor) => valor < 0 ? "− " + Formatador.Reais(-valor) : Formatador.Reais(valor);

    private static string Centavos(decimal valor) => valor.ToString("C2", PtBr);

    private static string Quantos(int n, string singular, string plural) => $"{n} {(n == 1 ? singular : plural)}";

    /// <summary>Card do Painel: Tinta 2, borda Linha, raio 12.</summary>
    private static Border Card(Thickness espaco) => new()
    {
        Background = Pincel("Ink2"),
        BorderBrush = Pincel("Line"),
        BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Recursos["RadiusCard"],
        Padding = espaco
    };

    /// <summary>"Ver patrimônio →" em teal: leva à tela dona do número.</summary>
    private Button Link(string texto, string destino)
    {
        var seta = Icone.Criar("arrow-right", 14, Pincel("Teal"));
        seta.Margin = new Thickness(4, 0, 0, 0);
        var botao = new Button
        {
            Style = (Style)Recursos["BotaoTextoStyle"],
            Padding = new Thickness(0),
            Height = 24,
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Texto(texto, 13, "Teal", FontWeights.Medium), seta } }
        };
        System.Windows.Automation.AutomationProperties.SetName(botao, texto);
        botao.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() => _irPara(destino));
        return botao;
    }

    /// <summary>Rodapé do bloco: a leitura à esquerda e o link à direita, com uma linha em cima.</summary>
    private UIElement Rodape(string leitura, string link, string destino)
    {
        var acao = Link(link, destino);
        DockPanel.SetDock(acao, Dock.Right);
        var texto = Texto(leitura, 13, "Text2");
        texto.VerticalAlignment = VerticalAlignment.Center;
        texto.TextTrimming = TextTrimming.CharacterEllipsis;
        return new Border
        {
            BorderBrush = Pincel("Line"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 14, 0, 0),
            Margin = new Thickness(0, 20, 0, 0),
            Background = Brushes.Transparent,
            Child = new DockPanel { Children = { acao, texto } }
        };
    }
}
