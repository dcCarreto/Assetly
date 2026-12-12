using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Montagem do módulo "Investimentos" a partir das suas páginas.</summary>
internal static class ModuloInvestimentos
{
    internal const string Titulo = "Investimentos";

    internal static ModuloComAbas Criar(ContextoAplicacao contexto)
    {
        var operacoes = new PaginaOperacoes(contexto);
        var carteira = new PaginaCarteira(contexto, operacoes);
        return new ModuloComAbas(Titulo, "Carteira, operações e IR", () => carteira.Quantidade, carteira, operacoes, new PaginaImpostoRenda(contexto));
    }

    internal static string Quantidade(decimal quantidade) => quantidade.ToString("#,##0.########", CultureInfo.GetCultureInfo("pt-BR"));

    internal static string Percentual(decimal? valor) => valor is { } v ? v.ToString("+0.00%;-0.00%;0.00%", CultureInfo.GetCultureInfo("pt-BR")) : "—";
}

internal sealed record PosicaoLinha(
    AtivoId Id, string Nome, string Classe, string Quantidade, string PrecoMedio, string Investido, string Atual, string Resultado, string Rentabilidade,
    string Proventos, string Fonte, string LinhaClasse, PosicaoAtivo Origem)
{
    public string Detalhe { get; init; } = string.Empty;
    public Brush? Cor { get; init; }
    public Brush? CorResultado { get; init; }
    public decimal Peso { get; init; }
    public string PesoTexto { get; init; } = string.Empty;
    public GridLength PesoCheio => new((double)Peso, GridUnitType.Star);
    public GridLength PesoResto => new(1 - (double)Peso, GridUnitType.Star);
    public decimal InvestidoOrdenacao => Origem.Investido;
    public decimal AtualOrdenacao => Origem.ValorAtual;
    public decimal ResultadoOrdenacao => Origem.ResultadoAberto;
    public decimal RentabilidadeOrdenacao => Origem.Rentabilidade ?? 0;
}

/// <summary>A carteira: cada investimento com quantidade, preço médio, quanto foi investido, quanto vale e o resultado.</summary>
internal sealed class PaginaCarteira : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly PaginaOperacoes _operacoes;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<PosicaoLinha> _filtro;
    private readonly Border _resumo = Card(new Thickness(24, 20, 24, 20));
    private readonly Border _faixa;
    private readonly TextBlock _textoFaixa = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _nota = new() { FontSize = 12, Foreground = Pincel("Text3"), Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };

    public string Titulo => "Carteira";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaCarteira(ContextoAplicacao contexto, PaginaOperacoes operacoes)
    {
        _contexto = contexto;
        _operacoes = operacoes;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar investimento", "Novo investimento", () => AbrirFormulario(_contexto, null));

        _filtro = new FiltroTabela<PosicaoLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Classe}",
        [
            new("Em carteira", l => !l.Origem.Encerrada && !l.Origem.Ativo.Arquivado),
            new("Renda variável", l => !l.Origem.Encerrada && l.Origem.Ativo.EhRendaVariavel),
            new("Renda fixa e Tesouro", l => !l.Origem.Encerrada && l.Origem.Ativo.UsaIndexador),
            new("Encerrados", l => l.Origem.Encerrada)
        ]) { TextoSemRegistros = "Nenhum investimento. Cadastre ações, FIIs, CDBs, Tesouro, fundos, cripto ou previdência e registre as compras — preço médio, resultado e proventos são calculados." };
        _filtro.ConectarBusca(busca);

        var raiz = (Grid)TelaComTabela(Titulo, "Quanto vale hoje e o resultado. Clique num investimento para ver a posição e registrar operações.", direita,
            _filtro.Barra, _tabela, null, null, null,
            [("Obter cotações agora (Yahoo Finance e Banco Central)…", () => CotacoesApoio.ObterAgora(_contexto), true)]);

        // Desenho do protótipo: faixa das cotações no lugar dos indicadores; embaixo, o resumo em 340 px e, ao lado, chips, tabela e nota.
        var filtros = raiz.Children.OfType<FrameworkElement>().Single(e => Grid.GetRow(e) == 3);
        var moldura = raiz.Children.OfType<FrameworkElement>().Single(e => Grid.GetRow(e) == 4);
        raiz.Children.Remove(filtros);
        raiz.Children.Remove(moldura);
        var lista = new Grid();
        lista.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        lista.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        lista.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(filtros, 0);
        lista.Children.Add(filtros);
        Grid.SetRow(moldura, 1);
        lista.Children.Add(moldura);
        Grid.SetRow(_nota, 2);
        lista.Children.Add(_nota);

        var corpo = new Grid();
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        corpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _resumo.VerticalAlignment = VerticalAlignment.Top;
        corpo.Children.Add(new ScrollViewer { Content = _resumo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Grid.SetColumn(lista, 2);
        corpo.Children.Add(lista);
        Grid.SetRow(corpo, 4);
        raiz.Children.Add(corpo);
        // Na janela mínima o nome não caberia: o peso sai da tabela (a rosca ao lado já mostra a composição).
        corpo.SizeChanged += (_, e) => _tabela.Columns[1].Visibility = e.NewSize.Width < 960 ? Visibility.Collapsed : Visibility.Visible;

        _faixa = FaixaCotacoes();
        Grid.SetRow(_faixa, 2);
        raiz.Children.Add(_faixa);
        Conteudo = raiz;
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(_contexto, null), () => AbrirFormulario(_contexto, Selecionada().Origem.Ativo),
            () => Excluir(Selecionada().Origem.Ativo));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var hoje = Hoje();
        var moeda = ApoioFichas.MoedaPadrao;
        var posicoes = _contexto.Investimentos().Carteira(hoje);
        Quantidade = posicoes.Count(p => !p.Encerrada);
        var composicao = Carteira.Composicao(posicoes, moeda);
        var pesos = Carteira.Pesos(posicoes, moeda);
        // A cor de cada classe segue a ordem da rosca (maior primeiro), para o traço da tabela bater com a fatia.
        var cores = composicao.Select((f, i) => (f.Classe, Cor: i < 5 ? $"Serie{i + 1}" : "SerieDespesa")).ToDictionary(c => c.Classe, c => c.Cor);
        var configuracao = _contexto.RepositorioConfiguracaoFinanceira.Obter();

        _resumo.Child = Resumo(posicoes, composicao, cores, hoje);
        var codigos = posicoes.Where(p => !p.Encerrada && p.Ativo.EhRendaVariavel && p.Ativo.Codigo.Length > 0).Select(p => p.Ativo.Codigo).ToList();
        _faixa.Visibility = configuracao.CotacoesAtualizadasEm is null && codigos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _textoFaixa.Inlines.Clear();
        _textoFaixa.Inlines.Add(new System.Windows.Documents.Run("Cotações não buscadas. ") { Foreground = Pincel("Text1"), FontWeight = FontWeights.SemiBold });
        _textoFaixa.Inlines.Add(new System.Windows.Documents.Run(
            $"{Lista(codigos)} {(codigos.Count == 1 ? "usa" : "usam")} o último preço informado. Buscar envia só os códigos dos ativos ao serviço de cotações.")
            { Foreground = Pincel("TextMid") });
        _nota.Text = "Renda fixa rende pelo CDI informado em Configurações · " + (configuracao.CotacoesAutomaticas
            ? "cotações e CDI são atualizados sozinhos"
            : "cotações e CDI são buscados só quando você pede")
            + (configuracao.CotacoesAtualizadasEm is { } em ? $" · última busca {Formatador.DataHora(em.LocalDateTime)}." : ".");

        _filtro.AtualizarDados(posicoes.Select(p =>
        {
            var moedaAtivo = p.Ativo.Moeda;
            string Valor(decimal valor) => moedaAtivo == moeda ? Centavos(valor) : Formatador.Valor(valor, moedaAtivo);
            var linha = p.Encerrada ? "linha-neutra" : p.ResultadoAberto < 0 ? "linha-aviso" : "linha-ok";
            var peso = pesos.GetValueOrDefault(p.Ativo.Id);
            var (um, _) = NomeDaClasse(p.Ativo.Classe);
            return new PosicaoLinha(p.Ativo.Id, p.Ativo.Codigo.Length > 0 ? $"{p.Ativo.Codigo} · {p.Ativo.Nome}" : p.Ativo.Nome, Formatador.TextoEnum(p.Ativo.Classe),
                ModuloInvestimentos.Quantidade(p.Quantidade), Valor(p.PrecoMedio), Valor(p.Investido), Valor(p.ValorAtual),
                FinancasApoio.ValorComSinalTexto(p.ResultadoAberto, moedaAtivo), (p.Rentabilidade ?? 0).ToString("+0.00%;−0.00%;0.00%", PtBr),
                Valor(p.Proventos), p.OrigemValor, linha, p)
            {
                Detalhe = um + (p.Encerrada ? " · encerrado" : p.Ativo.Arquivado ? " · arquivado" : string.Empty),
                Cor = Pincel(cores.GetValueOrDefault(p.Ativo.Classe, "SerieDespesa")),
                CorResultado = Pincel(p.ResultadoAberto > 0 ? "StatusEmDia" : p.ResultadoAberto < 0 ? "StatusVencidoText" : "Text2"),
                Peso = peso,
                PesoTexto = pesos.ContainsKey(p.Ativo.Id) ? peso.ToString("0%", PtBr) : "—"
            };
        }).OrderBy(l => l.Origem.Encerrada).ThenByDescending(l => l.Peso).ThenByDescending(l => l.Origem.ValorAtual).ToList());
    }

    /// <summary>Nome da classe na tabela (singular) e na legenda da rosca (plural).</summary>
    internal static (string Um, string Varios) NomeDaClasse(ClasseAtivo classe) => classe switch
    {
        ClasseAtivo.Acao => ("Ação", "Ações"),
        ClasseAtivo.Fii => ("Fundo imobiliário", "Fundos imobiliários"),
        ClasseAtivo.Etf => ("ETF", "ETFs"),
        ClasseAtivo.Bdr => ("BDR", "BDRs"),
        ClasseAtivo.RendaFixa => ("Renda fixa", "Renda fixa"),
        ClasseAtivo.TesouroDireto => ("Tesouro Direto", "Tesouro Direto"),
        ClasseAtivo.Fundo => ("Fundo", "Fundos"),
        ClasseAtivo.Cripto => ("Cripto", "Cripto"),
        ClasseAtivo.Previdencia => ("Previdência", "Previdência"),
        _ => ("Outro", "Outros")
    };

    private static string Lista(IReadOnlyList<string> codigos) => codigos.Count switch
    {
        0 => string.Empty,
        1 => codigos[0],
        <= 3 => $"{string.Join(", ", codigos.Take(codigos.Count - 1))} e {codigos[^1]}",
        _ => $"{string.Join(", ", codigos.Take(2))} e mais {codigos.Count - 2}"
    };

    /// <summary>Faixa azul: as cotações nunca foram buscadas e a renda variável usa o último preço informado.</summary>
    private Border FaixaCotacoes()
    {
        var buscar = new Button
        {
            Style = (Style)Recursos["BotaoSecundarioStyle"],
            Height = 30,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(12, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderBrush = Pincel("StatusInfoBotaoLine"),
            Content = UiApoio.Linha(6, Icone.Criar("refresh-cw", 13, Pincel("StatusInfoBotao")), Texto("Buscar cotações", 13, "StatusInfoBotao", FontWeights.SemiBold))
        };
        System.Windows.Automation.AutomationProperties.SetName(buscar, "Buscar cotações");
        buscar.Click += (_, _) => ExecutarComTratamento(() => CotacoesApoio.ObterAgora(_contexto));
        var icone = Margem(Icone.Criar("wifi-off", 16, Pincel("StatusInfo")), new Thickness(0, 0, 12, 0));
        DockPanel.SetDock(icone, Dock.Left);
        DockPanel.SetDock(buscar, Dock.Right);
        return new Border
        {
            Background = Pincel("StatusInfoFaixa"),
            BorderBrush = Pincel("StatusInfoFaixaLine"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 18),
            Child = new DockPanel { Children = { icone, buscar, _textoFaixa } }
        };
    }

    /// <summary>Coluna de 340 px: quanto vale, o resultado sobre o investido, a rosca por classe, proventos do ano e o IR.</summary>
    private StackPanel Resumo(IReadOnlyList<PosicaoAtivo> posicoes, IReadOnlyList<FatiaCarteira> composicao, IReadOnlyDictionary<ClasseAtivo, string> cores, DateOnly hoje)
    {
        var moeda = ApoioFichas.MoedaPadrao;
        var abertas = posicoes.Where(p => !p.Encerrada).ToList();
        var emReais = abertas.Where(p => p.Ativo.Moeda == moeda).ToList();
        var valor = emReais.Sum(p => p.ValorAtual);
        var investido = emReais.Sum(p => p.Investido);
        var resultado = valor - investido;

        var topo = new StackPanel();
        topo.Children.Add(Texto("Vale hoje", 13, "Text2"));
        topo.Children.Add(Margem(Encolher(Texto(Centavos(valor), 32, "Text1", FontWeights.SemiBold)), new Thickness(0, 4, 0, 0)));
        if (investido > 0)
        {
            var linha = Texto($"{FinancasApoio.ValorComSinalTexto(resultado, moeda)} ({(resultado / investido).ToString("+0.00%;−0.00%;0.00%", PtBr)}) sobre {Centavos(investido)} investidos",
                13, resultado > 0 ? "StatusEmDia" : resultado < 0 ? "StatusVencidoText" : "Text2");
            linha.TextWrapping = TextWrapping.Wrap;
            topo.Children.Add(Margem(linha, new Thickness(0, 4, 0, 0)));
        }

        var fora = abertas.Where(p => p.Ativo.Moeda != moeda).ToList();
        if (fora.Count > 0)
        {
            var outras = Texto($"fora isso, {Formatador.TotalComSinal(fora.Select(p => (p.ValorAtual, p.Ativo.Moeda)))} em outras moedas", 12, "Text3");
            outras.TextWrapping = TextWrapping.Wrap;
            topo.Children.Add(Margem(outras, new Thickness(0, 4, 0, 0)));
        }

        var legenda = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var fatia in composicao)
        {
            var marca = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = Pincel(cores[fatia.Classe]), Margin = new Thickness(0, 0, 6, 0) };
            var nome = UiApoio.Linha(0, marca, Texto(NomeDaClasse(fatia.Classe).Varios, 13, "Text2"));
            var item = new StackPanel { Margin = new Thickness(0, legenda.Children.Count == 0 ? 0 : 10, 0, 0), Children = { nome, Texto($"{Inteiro(fatia.Valor)} · {fatia.Peso.ToString("0%", PtBr)}", 13, "Text1", FontWeights.SemiBold) } };
            legenda.Children.Add(item);
        }

        var rosca = new Grid();
        rosca.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rosca.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rosca.Children.Add(Margem(Rosca(composicao, cores, emReais.Count(p => p.ValorAtual > 0)), new Thickness(0, 0, 20, 0)));
        Grid.SetColumn(legenda, 1);
        rosca.Children.Add(legenda);

        var ano = hoje.Year;
        var ativosEmReais = _contexto.RepositorioAtivo.Listar().Where(a => a.Moeda == moeda).Select(a => a.Id).ToHashSet();
        var proventos = _contexto.RepositorioOperacaoInvestimento.Listar()
            .Where(o => o.Data.Year == ano && ativosEmReais.Contains(o.AtivoId) && !o.MexeNaQuantidade && o.Tipo != TipoOperacao.Amortizacao)
            .Sum(o => o.Valor - o.ImpostoRetido);
        var (imposto, corImposto) = SituacaoImposto(ano, hoje);

        var proventosLinha = Par($"Proventos em {ano}", Texto(Centavos(proventos), 13, "Text1", FontWeights.SemiBold));
        var separador = new Border { BorderBrush = Pincel("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 0), Child = proventosLinha };
        var pilha = new StackPanel();
        foreach (var parte in new FrameworkElement[] { topo, rosca, separador, Par("Imposto de renda", Texto(imposto, 13, corImposto)) })
        {
            parte.Margin = new Thickness(0, pilha.Children.Count == 0 ? 0 : 18, 0, 0);
            pilha.Children.Add(parte);
        }

        return pilha;
    }

    private static DockPanel Par(string rotulo, TextBlock valor)
    {
        DockPanel.SetDock(valor, Dock.Right);
        valor.Margin = new Thickness(12, 0, 0, 0);
        return new DockPanel { Children = { valor, Texto(rotulo, 13, "Text2") } };
    }

    /// <summary>O IR da renda variável em uma linha: o próximo DARF, ou como fechou o último mês com vendas.</summary>
    private (string Texto, string Cor) SituacaoImposto(int ano, DateOnly hoje)
    {
        var meses = _contexto.Investimentos().ResumoIr(ano).Meses;
        if (meses.Where(m => m.Darf6015 + m.Darf4600 > 0 && m.Vencimento >= hoje).MinBy(m => m.Vencimento) is { } darf)
        {
            return ($"DARF de {Centavos(darf.Darf6015 + darf.Darf4600)} vence {Formatador.Data(darf.Vencimento)}", "StatusEmBreve");
        }

        if (meses.Where(m => m.TemMovimento).MaxBy(m => m.Mes) is not { } ultimo)
        {
            return ("sem vendas · sem DARF", "Text2");
        }

        var mes = ultimo.Mes.ToString("MMM", PtBr).TrimEnd('.');
        var isento = ultimo.GanhoIsentoAcoes > 0 || ultimo.GanhoIsentoCripto > 0;
        return ($"{char.ToUpperInvariant(mes[0])}{mes[1..]} {(isento ? "isento" : "sem imposto")} · sem DARF", "StatusEmDia");
    }

    /// <summary>Rosca de 132 px (raio 52, traço 16) com uma fatia por classe e 2 px entre elas; no meio, quantos ativos e classes.</summary>
    internal static Grid Rosca(IReadOnlyList<FatiaCarteira> fatias, IReadOnlyDictionary<ClasseAtivo, string> cores, int ativos)
    {
        const double centro = 66, raio = 52, espessura = 16;
        var tela = new Canvas { Width = 132, Height = 132 };
        Point Ponto(double fracao) => new(centro + raio * Math.Sin(fracao * 2 * Math.PI), centro - raio * Math.Cos(fracao * 2 * Math.PI));
        if (fatias.Count <= 1)
        {
            var anel = new Ellipse { Width = 2 * raio + espessura, Height = 2 * raio + espessura, StrokeThickness = espessura,
                Stroke = Pincel(fatias.Count == 1 ? cores[fatias[0].Classe] : "Ink5") };
            Canvas.SetLeft(anel, centro - raio - espessura / 2);
            Canvas.SetTop(anel, centro - raio - espessura / 2);
            tela.Children.Add(anel);
        }
        else
        {
            var folga = 2 / (2 * Math.PI * raio);
            var inicio = 0.0;
            foreach (var fatia in fatias)
            {
                var fim = inicio + (double)fatia.Peso;
                var ate = Math.Max(inicio + 0.002, fim - folga);
                var figura = new PathFigure { StartPoint = Ponto(inicio) };
                figura.Segments.Add(new ArcSegment(Ponto(ate), new Size(raio, raio), 0, ate - inicio > 0.5, SweepDirection.Clockwise, true));
                tela.Children.Add(new Path { Data = new PathGeometry([figura]), Stroke = Pincel(cores[fatia.Classe]), StrokeThickness = espessura });
                inicio = fim;
            }
        }

        var meio = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var texto in new[] { Texto(Quantos(ativos, "ativo", "ativos"), 11, "Text2"), Texto(Quantos(fatias.Count, "classe", "classes"), 14, "Text1", FontWeights.SemiBold) })
        {
            texto.HorizontalAlignment = HorizontalAlignment.Center;
            meio.Children.Add(texto);
        }

        return new Grid { Width = 132, Height = 132, VerticalAlignment = VerticalAlignment.Center, Children = { tela, meio } };
    }

    private PosicaoLinha Selecionada() => Selecionado<PosicaoLinha>(_tabela, "Selecione um investimento.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Investimento", nameof(PosicaoLinha.Nome), Estrela(1), """
            <DockPanel VerticalAlignment="Center">
              <Border DockPanel.Dock="Left" Width="4" Height="28" CornerRadius="2" Background="{Binding Cor}" Margin="0,0,12,0"/>
              <StackPanel VerticalAlignment="Center">
                <TextBlock Text="{Binding Nome}" FontSize="14" FontWeight="Medium" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
                <TextBlock Text="{Binding Detalhe}" FontSize="12" Foreground="{DynamicResource Text2}" TextTrimming="CharacterEllipsis" Margin="0,1,0,0"/>
              </StackPanel>
            </DockPanel>
            """, 150));
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Peso na carteira", nameof(PosicaoLinha.Peso), new DataGridLength(150), """
            <DockPanel VerticalAlignment="Center">
              <TextBlock DockPanel.Dock="Right" Text="{Binding PesoTexto}" Width="34" Margin="8,0,0,0" TextAlignment="Right" FontSize="12" Foreground="{DynamicResource Text2}"/>
              <Grid Height="4" VerticalAlignment="Center">
                <Grid.ColumnDefinitions><ColumnDefinition Width="{Binding PesoCheio}"/><ColumnDefinition Width="{Binding PesoResto}"/></Grid.ColumnDefinitions>
                <Border Grid.ColumnSpan="2" CornerRadius="2" Background="{DynamicResource Ink5}"/>
                <Border CornerRadius="2" Background="{DynamicResource Text3}"/>
              </Grid>
            </DockPanel>
            """, 100));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vale hoje", nameof(PosicaoLinha.Atual), new DataGridLength(130), nameof(PosicaoLinha.AtualOrdenacao)));
        var resultado = TabelaApoio.ColunaModelo("Resultado", nameof(PosicaoLinha.ResultadoOrdenacao), new DataGridLength(140), """
            <StackPanel HorizontalAlignment="Right" VerticalAlignment="Center">
              <TextBlock Text="{Binding Resultado}" FontSize="14" Foreground="{Binding CorResultado}" HorizontalAlignment="Right"/>
              <TextBlock Text="{Binding Rentabilidade}" FontSize="12" Foreground="{Binding CorResultado}" HorizontalAlignment="Right"/>
            </StackPanel>
            """, 110);
        TabelaApoio.ColunasNumericas.AddOrUpdate(resultado, resultado);
        _tabela.Columns.Add(resultado);
        TabelaApoio.ConfigurarLinhas<PosicaoLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    internal static void AbrirFormulario(ContextoAplicacao contexto, Ativo? ativo)
    {
        var classe = Combo(ativo?.Classe ?? ClasseAtivo.Acao);
        var nome = CampoTexto("Ex.: Petrobras PN, CDB Banco X 110% CDI", ativo?.Nome);
        var codigo = CampoTexto("PETR4, HGLG11, IVVB11, BTC — vazio na renda fixa", ativo?.Codigo, Entrada.Codigo);
        var moeda = ComboMoeda(ativo?.Moeda);
        var conta = ComboContas(contexto, ativo?.ContaId, "(nenhuma — não mexe em conta)", c => !c.EhCartao);
        var titular = ComboTitulares(contexto, ativo?.TitularId);
        var indexador = ComboItens(Enum.GetValues<Indexador>().Select(i => new ItemValor<Indexador?>(i, Formatador.TextoEnum(i)))
            .Prepend(new ItemValor<Indexador?>(null, "(sem cálculo — cotação informada)")).ToList(), ativo?.Indexador);
        var taxa = CampoTexto("% a.a. ou % do índice (110)", TextoValor(ativo?.Taxa), Entrada.Numero);
        var vencimento = DataPicker(ativo?.Vencimento);
        var isento = CaixaMarcacao("Isento de IR (LCI, LCA, CRI, CRA, poupança, debênture incentivada)", ativo?.IsentoIr ?? false);
        var cnpj = CampoTexto("Do emissor, fundo ou corretora (vai para o IRPF)", ativo?.Cnpj, Entrada.CpfCnpj);

        void AjustarClasse()
        {
            var rendaFixa = ValorEnum<ClasseAtivo>(classe) is ClasseAtivo.RendaFixa or ClasseAtivo.TesouroDireto;
            indexador.IsEnabled = taxa.IsEnabled = rendaFixa;
        }

        classe.SelectionChanged += (_, _) => AjustarClasse();
        AjustarClasse();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Tipo *", classe);
        AdicionarCampo(grade, 0, 1, "Código (para a cotação online)", codigo);
        AdicionarCampo(grade, 1, 0, "Nome *", nome, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Corretora ou banco (conta)", conta);
        AdicionarCampo(grade, 2, 1, "Pessoa (titular)", titular);
        AdicionarCampo(grade, 3, 0, "Moeda *", moeda);
        AdicionarCampo(grade, 3, 1, "CNPJ", ServicosOnlineApoio.CampoCnpj(contexto, cnpj, nome));
        AdicionarSecao(grade, 4, "Renda fixa e Tesouro");
        AdicionarCampo(grade, 5, 0, "Rende por", indexador);
        AdicionarCampo(grade, 5, 1, "Taxa", taxa);
        AdicionarCampo(grade, 6, 0, "Vencimento", vencimento);
        AdicionarCampo(grade, 7, 0, "Imposto de renda", isento, ocupaLinhaToda: true);

        var salvou = MostrarFormulario(ativo is null ? "Novo investimento" : $"Editar: {ativo.Nome}", grade, () =>
        {
            var comando = new AtivoComando(nome.Text, codigo.Text, ValorEnum<ClasseAtivo>(classe), MoedaEscolhida(moeda), ContaEscolhida(conta),
                TitularEscolhido(titular), (indexador.SelectedItem as ItemValor<Indexador?>)?.Valor, DecimalOpcional(taxa.Text), ValorData(vencimento),
                isento.IsChecked == true, cnpj.Text);
            if (ativo is null)
            {
                contexto.Investimentos().CriarAtivo(comando);
            }
            else
            {
                contexto.Investimentos().EditarAtivo(ativo.Id, comando);
            }
        }, 660);

        if (salvou)
        {
            contexto.NotificarAlteracao();
        }
    }

    private static ComboBox ComboItens<T>(IReadOnlyList<ItemValor<T>> itens, T selecionado) =>
        ApoioFichas.ComboItens(itens, v => EqualityComparer<T>.Default.Equals(v, selecionado));

    private void AbrirFicha(PosicaoLinha linha)
    {
        var p = linha.Origem;
        var ativo = p.Ativo;
        FichaDialogo.Mostrar(new Ficha(linha.Nome, p.Encerrada ? "Encerrada" : ativo.Arquivado ? "Arquivado" : null, "etiqueta-arquivado", linha.Atual,
                $"{linha.Classe} · resultado {linha.Resultado} ({linha.Rentabilidade})",
            [
                new SecaoFicha("Posição",
                [
                    new CampoFicha("Quantidade", linha.Quantidade),
                    new CampoFicha("Preço médio", linha.PrecoMedio),
                    new CampoFicha("Investido", linha.Investido),
                    new CampoFicha("Vale hoje", linha.Atual),
                    new CampoFicha("Resultado", $"{linha.Resultado} ({linha.Rentabilidade})"),
                    new CampoFicha("Proventos recebidos", linha.Proventos),
                    new CampoFicha("Valor calculado por", linha.Fonte)
                ]),
                new SecaoFicha("Renda fixa e Tesouro",
                [
                    new CampoFicha("Rende por", ativo.Indexador is { } indexador ? $"{Formatador.TextoEnum(indexador)}{(ativo.Taxa is { } taxa ? $" · {TextoValor(taxa)}" : string.Empty)}" : null),
                    new CampoFicha("Vencimento", ativo.Vencimento is null ? null : Formatador.Data(ativo.Vencimento)),
                    new CampoFicha("Imposto de renda", ativo.UsaIndexador ? (ativo.IsentoIr ? "isento" : "tabela regressiva") : null)
                ])
            ]),
            new AcaoFicha("Nova operação", () => _operacoes.AbrirFormulario(null, ativo.Id)), [new AcaoFicha("Editar", () => AbrirFormulario(_contexto, ativo))],
            [
                new AcaoFicha("Informar cotação…", () => InformarCotacao(ativo)),
                new AcaoFicha(ativo.Arquivado ? "Reativar" : "Arquivar", () => Arquivar(ativo))
            ], new AcaoFicha("Excluir…", () => Excluir(ativo)));
    }

    private void InformarCotacao(Ativo ativo)
    {
        var preco = CampoTexto("Vazio = voltar ao cálculo automático", TextoValor(ativo.Cotacao), Entrada.Numero);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, ativo.UsaIndexador ? "Valor de cada unidade hoje (como no extrato)" : "Preço de cada cota/ação hoje", preco, ocupaLinhaToda: true);
        if (MostrarFormulario($"Cotação: {ativo.Nome}", grade,
                () => _contexto.Investimentos().InformarCotacao(ativo.Id, DecimalOpcional(preco.Text), DateTimeOffset.Now), 520))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Arquivar(Ativo ativo)
    {
        _contexto.Investimentos().Arquivar(ativo.Id, !ativo.Arquivado);
        _contexto.NotificarAlteracao();
    }

    private void Excluir(Ativo ativo)
    {
        if (!MostrarConfirmacao("Excluir investimento", $"\"{ativo.Nome}\" será excluído. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Investimento: {ativo.Nome}", () => _contexto.Investimentos().ExcluirAtivo(ativo.Id));
        _contexto.NotificarAlteracao();
    }
}

internal sealed record OperacaoLinha(
    OperacaoInvestimentoId Id, string Data, string Ativo, string Tipo, string TipoClasse, string Quantidade, string Preco, string Valor, string Custos,
    string Imposto, string Resultado, string LinhaClasse, OperacaoInvestimento Origem)
{
    public string Detalhe => DetalheLinha.Juntar(Quantidade == "—" ? null : $"{Quantidade} × {Preco}", Resultado is "—" or "" ? null : $"resultado {Resultado}");
    public DateOnly DataOrdenacao => Origem.Data;
    public decimal ValorOrdenacao => Origem.Valor;
}

/// <summary>Compras, vendas, proventos e amortizações. O dinheiro entra e sai da conta da corretora sozinho (no livro-caixa).</summary>
internal sealed class PaginaOperacoes : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<OperacaoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Operações";
    public UIElement Conteudo { get; }

    internal PaginaOperacoes(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por investimento ou tipo", "Nova operação", () => AbrirFormulario(null, null));
        _filtro = new FiltroTabela<OperacaoLinha>(_tabela, l => l.Id, l => $"{l.Ativo} {l.Tipo}",
        [
            new("Este ano", l => l.Origem.Data.Year == Hoje().Year),
            new("Compras", l => l.Origem.Tipo == TipoOperacao.Compra),
            new("Vendas", l => l.Origem.Tipo == TipoOperacao.Venda),
            new("Proventos", l => l.Origem.Tipo is TipoOperacao.Dividendo or TipoOperacao.Jcp or TipoOperacao.Rendimento),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma operação. Registre as compras (com a posição que já tinha, numa compra com a data e o preço médio), vendas e proventos." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Compras, vendas, dividendos, JCP, rendimentos e amortizações. Clique numa operação para ver os detalhes.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores,
            [("Importar da B3 (planilhas Negociação e Movimentação, .xlsx)…", ImportarB3, true)]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null, null), () => AbrirFormulario(Selecionada().Origem, null), () => Excluir(Selecionada()));
    }

    public void Atualizar()
    {
        var ano = Hoje().Year;
        var ativos = _contexto.RepositorioAtivo.Listar().ToDictionary(a => a.Id);
        var operacoes = _contexto.RepositorioOperacaoInvestimento.Listar();
        var vendas = _contexto.Investimentos().Carteira(Hoje()).SelectMany(p => p.Vendas).ToDictionary(v => v.Operacao.Id);
        var doAno = operacoes.Where(o => o.Data.Year == ano && ativos.ContainsKey(o.AtivoId)).ToList();
        _indicadores.Mostrar(
            new Indicador($"Proventos em {ano}", Formatador.TotalComSinal(doAno.Where(o => !o.MexeNaQuantidade && o.Tipo != TipoOperacao.Amortizacao).Select(o => (o.Valor - o.ImpostoRetido, ativos[o.AtivoId].Moeda))), "líquidos de IR retido"),
            new Indicador($"Resultado das vendas em {ano}", Formatador.TotalComSinal(vendas.Values.Where(v => v.Operacao.Data.Year == ano).Select(v => (v.Ganho, v.Ativo.Moeda))), "ganho sobre o preço médio"),
            new Indicador($"Operações em {ano}", doAno.Count.ToString(), $"{operacoes.Count} no total"));

        _filtro.AtualizarDados(operacoes.Where(o => ativos.ContainsKey(o.AtivoId)).Select(o =>
        {
            var ativo = ativos[o.AtivoId];
            var moeda = ativo.Moeda;
            var resultado = vendas.TryGetValue(o.Id, out var venda) ? Formatador.Valor(venda.Ganho, moeda) : Formatador.TextoOuTraco(null);
            var classe = o.Tipo switch
            {
                TipoOperacao.Compra => "etiqueta-informativo",
                TipoOperacao.Venda => "etiqueta-aviso",
                _ => "etiqueta-paga"
            };
            return new OperacaoLinha(o.Id, Formatador.Data(o.Data), ativo.Codigo.Length > 0 ? ativo.Codigo : ativo.Nome,
                Formatador.TextoEnum(o.Tipo) + (o.DayTrade ? " · day trade" : string.Empty), classe,
                o.MexeNaQuantidade ? ModuloInvestimentos.Quantidade(o.Quantidade) : Formatador.TextoOuTraco(null),
                o.MexeNaQuantidade ? Formatador.Valor(o.PrecoUnitario, moeda) : Formatador.TextoOuTraco(null), Formatador.Valor(o.Valor, moeda),
                o.Custos > 0 ? Formatador.Valor(o.Custos, moeda) : Formatador.TextoOuTraco(null),
                o.ImpostoRetido > 0 ? Formatador.Valor(o.ImpostoRetido, moeda) : Formatador.TextoOuTraco(null), resultado, "linha-informativa", o);
        }).OrderByDescending(l => l.Origem.Data).ToList());
    }

    private OperacaoLinha Selecionada() => Selecionado<OperacaoLinha>(_tabela, "Selecione uma operação.");

    /// <summary>Lê a planilha da B3, mostra o que é novo (sem repetir o que já foi lançado) e registra na conta da corretora.</summary>
    private void ImportarB3()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Planilha da Área do Investidor da B3",
            Filter = "Planilha do Excel (*.xlsx)|*.xlsx",
            InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var importacao = _contexto.ImportacaoB3();
        IReadOnlyList<string[]> linhas;
        using (var arquivo = System.IO.File.OpenRead(dialogo.FileName))
        {
            linhas = Aplicacao.Financeiro.ImportacaoB3.LerXlsx(arquivo);
        }

        var (operacoes, ignoradas) = Aplicacao.Financeiro.ImportacaoB3.Interpretar(linhas);
        var plano = importacao.Planejar(operacoes, ignoradas);
        if (plano.Novas.Count == 0)
        {
            MostrarInformacao("Nada novo", $"{plano.JaRegistradas} operação(ões) já estavam lançadas; {plano.Ignoradas} linha(s) não são compras, vendas nem proventos.");
            return;
        }

        importacao.Validar(plano); // antes do formulário: uma venda sem a compra não se corrige ali

        var novosAtivos = plano.Novas.Where(n => n.Ativo is null).Select(n => $"{n.Operacao.Codigo} ({Formatador.TextoEnum(n.Classe)})").Distinct().ToList();
        var resumo = UiApoio.Texto($"{plano.Novas.Count} operação(ões) nova(s) · {plano.JaRegistradas} já lançada(s) · {plano.Ignoradas} linha(s) ignorada(s)." +
            (novosAtivos.Count > 0 ? $"\nInvestimentos a cadastrar: {string.Join(", ", novosAtivos)} — confira a classe depois em Carteira." : string.Empty),
            12, FontWeights.Normal, (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"]);
        resumo.TextWrapping = TextWrapping.Wrap;
        var conta = FinancasApoio.ComboContas(_contexto, null, filtro: c => !c.EhCartao);
        var titular = FinancasApoio.ComboTitulares(_contexto, null);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "O que entra", resumo, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Conta da corretora *", conta);
        AdicionarCampo(grade, 1, 1, "Titular", titular);
        var registradas = 0;
        if (MostrarFormulario("Importar da B3", grade, () =>
                registradas = importacao.Executar(plano, FinancasApoio.ContaObrigatoria(conta, "escolha a conta da corretora."), FinancasApoio.TitularEscolhido(titular)), 620))
        {
            _contexto.NotificarAlteracao();
            MostrarInformacao("Importação concluída", $"{registradas} operação(ões) registrada(s).");
        }
    }

    private static Dominio.Documento.VinculoDocumento VinculoOperacao(OperacaoInvestimento operacao) =>
        new(Dominio.Documento.TipoVinculoDocumento.OperacaoInvestimento, operacao.Id.Valor);

    /// <summary>A nota de corretagem (ou o informe) da operação, guardada com o titular do investimento.</summary>
    private void AbrirFicha(OperacaoLinha linha) =>
        FichaDialogo.Mostrar(new Ficha($"{linha.Tipo}: {linha.Ativo}", null, null, linha.Valor, linha.Data,
            [
                new SecaoFicha("Operação",
                [
                    new CampoFicha("Data", linha.Data),
                    new CampoFicha("Quantidade", linha.Quantidade),
                    new CampoFicha("Preço unitário", linha.Preco),
                    new CampoFicha("Valor", linha.Valor),
                    new CampoFicha("Custos", linha.Custos),
                    new CampoFicha("IR retido", linha.Imposto),
                    new CampoFicha("Resultado da venda", linha.Resultado)
                ])
            ]),
            new AcaoFicha("Editar", () => AbrirFormulario(linha.Origem, null)), [],
            [
                new AcaoFicha("Anexar nota de corretagem…", () => AnexarNota(linha.Origem)),
                new AcaoFicha("Ver nota", () => ComprovanteApoio.Abrir(_contexto, VinculoOperacao(linha.Origem)))
            ], new AcaoFicha("Excluir…", () => Excluir(linha)));

    private void AnexarNota(OperacaoInvestimento operacao)
    {
        var ativo = _contexto.RepositorioAtivo.Listar().FirstOrDefault(a => a.Id == operacao.AtivoId);
        ComprovanteApoio.Anexar(_contexto, ativo?.TitularId, VinculoOperacao(operacao),
            $"{Formatador.TextoEnum(operacao.Tipo)} {ativo?.Codigo ?? ativo?.Nome} {Formatador.Data(operacao.Data)}");
    }

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Investimento", Estrela(1), comIcone: false, nome: nameof(OperacaoLinha.Ativo)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Tipo", nameof(OperacaoLinha.Tipo), nameof(OperacaoLinha.TipoClasse), new DataGridLength(150)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Valor", nameof(OperacaoLinha.Valor), new DataGridLength(130), nameof(OperacaoLinha.ValorOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Data", nameof(OperacaoLinha.Data), new DataGridLength(110), nameof(OperacaoLinha.DataOrdenacao)));
        TabelaApoio.ConfigurarLinhas<OperacaoLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    internal void AbrirFormulario(OperacaoInvestimento? operacao, AtivoId? ativoInicial)
    {
        var ativos = _contexto.RepositorioAtivo.Listar().Where(a => !a.Arquivado || a.Id == operacao?.AtivoId)
            .Select(a => new ItemValor<AtivoId>(a.Id, a.Codigo.Length > 0 ? $"{a.Codigo} · {a.Nome}" : a.Nome)).ToList();
        if (ativos.Count == 0)
        {
            throw new InvalidOperationException("cadastre primeiro o investimento na aba Carteira.");
        }

        var alvo = operacao?.AtivoId ?? ativoInicial;
        var ativo = ApoioFichas.ComboItens(ativos, id => id == alvo);
        var tipo = Combo(operacao?.Tipo ?? TipoOperacao.Compra);
        var data = DataPicker(operacao?.Data ?? Hoje());
        var quantidade = CampoTexto("Ex.: 100 ou 0,005", operacao is { MexeNaQuantidade: true } ? ModuloInvestimentos.Quantidade(operacao.Quantidade) : null, Entrada.Numero);
        var valor = CampoTexto("Total (quantidade × preço) ou valor recebido", TextoValor(operacao?.Valor), Entrada.Dinheiro);
        var custos = CampoTexto("Corretagem, emolumentos, taxas", TextoValor(operacao?.Custos ?? 0), Entrada.Dinheiro);
        var imposto = CampoTexto("JCP 15%, IR da renda fixa, dedo-duro", TextoValor(operacao?.ImpostoRetido ?? 0), Entrada.Dinheiro);
        var dayTrade = CaixaMarcacao("Day trade (comprou e vendeu no mesmo dia)", operacao?.DayTrade ?? false);
        var observacao = CampoTexto("Opcional", operacao?.Observacao);

        void AjustarTipo()
        {
            var escolhido = ValorEnum<TipoOperacao>(tipo);
            quantidade.IsEnabled = escolhido is TipoOperacao.Compra or TipoOperacao.Venda;
            dayTrade.IsEnabled = quantidade.IsEnabled;
            imposto.IsEnabled = escolhido != TipoOperacao.Compra;
        }

        tipo.SelectionChanged += (_, _) => AjustarTipo();
        AjustarTipo();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Investimento *", ativo, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Operação *", tipo);
        AdicionarCampo(grade, 1, 1, "Data *", data);
        AdicionarCampo(grade, 2, 0, "Quantidade *", quantidade);
        AdicionarCampo(grade, 2, 1, "Valor total *", valor);
        AdicionarCampo(grade, 3, 0, "Custos", custos);
        AdicionarCampo(grade, 3, 1, "Imposto retido na fonte", imposto);
        AdicionarCampo(grade, 4, 0, "Tipo de operação", dayTrade, ocupaLinhaToda: true);
        AdicionarCampo(grade, 5, 0, "Observação", observacao, ocupaLinhaToda: true);

        // Operação nova começa pela planilha da B3: fecha o formulário e abre a importação, que traz tudo de uma vez.
        FrameworkElement formulario = grade;
        var importarB3 = false;
        if (operacao is null)
        {
            Button? importar = null;
            importar = BotaoSecundario("Importar planilha…", () =>
            {
                importarB3 = true;
                Window.GetWindow(importar!)?.Close();
            });
            formulario = ComFaixaImportacao(FaixaImportacao("upload", "Tem a planilha da B3? Importe tudo de uma vez.",
                ExplicacaoImportacao("Movimentação da Área do Investidor (.xlsx): compras, vendas e proventos entram juntos."), importar), grade);
        }

        var salvou = MostrarFormulario(operacao is null ? "Nova operação" : "Editar operação", formulario, () =>
        {
            var escolhido = ValorEnum<TipoOperacao>(tipo);
            var comando = new OperacaoComando(ApoioFichas.ValorItem<AtivoId>(ativo, "escolha o investimento"), escolhido, DataObrigatoria(data, "data"),
                escolhido is TipoOperacao.Compra or TipoOperacao.Venda ? DecimalOpcional(quantidade.Text) ?? throw new ArgumentException("informe a quantidade.") : 0,
                DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor."), DecimalOpcional(custos.Text) ?? 0,
                DecimalOpcional(imposto.Text) ?? 0, dayTrade.IsChecked == true, observacao.Text);
            if (operacao is null)
            {
                _contexto.Investimentos().RegistrarOperacao(comando);
            }
            else
            {
                _contexto.Investimentos().EditarOperacao(operacao.Id, comando);
            }
        }, 620);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
        else if (importarB3)
        {
            ImportarB3();
        }
    }

    private void Excluir(OperacaoLinha linha)
    {
        if (!MostrarConfirmacao("Excluir operação", $"A operação {linha.Tipo} de {linha.Ativo} ({linha.Valor}, {linha.Data}) será excluída. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Operação: {linha.Tipo} de {linha.Ativo} ({linha.Data})", () => _contexto.Investimentos().ExcluirOperacao(linha.Id));
        _contexto.NotificarAlteracao();
    }
}

internal sealed record ApuracaoLinha(
    DateOnly Id, string Mes, string VendasAcoes, string Comum, string DayTrade, string Fii, string Cripto, string Imposto, string IrRetido, string Darf,
    string Vencimento, string Status, string StatusClasse, string LinhaClasse, ApuracaoMes Origem)
{
    public decimal DarfOrdenacao => Origem.Darf6015 + Origem.Darf4600;
}

/// <summary>Imposto de renda dos investimentos: apuração mês a mês (DARF 6015 e 4600), prejuízos a compensar e o relatório
/// para a declaração.</summary>
internal sealed class PaginaImpostoRenda : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<ApuracaoLinha> _filtro;
    private readonly ComboBox _ano;
    private readonly FaixaResumo _indicadores = new();
    private readonly Border _grafico = Card(new Thickness(20, 16, 20, 14));

    public string Titulo => "Imposto de renda";
    public UIElement Conteudo { get; }

    internal PaginaImpostoRenda(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var anos = Enumerable.Range(0, 6).Select(i => Hoje().Year - i).Select(a => new ItemValor<int>(a, a.ToString(CultureInfo.InvariantCulture))).ToList();
        _ano = ApoioFichas.ComboItens(anos, a => a == Hoje().Year);
        System.Windows.Automation.AutomationProperties.SetName(_ano, "Ano");
        _ano.Width = 90;
        _ano.ToolTip = "Ano-calendário";
        _ano.SelectionChanged += (_, _) => Atualizar();
        var relatorio = BotaoPrimarioCriacao("Relatório para o IRPF", () => RelatorioIrpfApoio.Gerar(_contexto), comSinalMais: false);
        var direita = UiApoio.Linha(10, _ano, relatorio);

        _filtro = new FiltroTabela<ApuracaoLinha>(_tabela, l => l.Id, l => l.Mes,
        [
            new("Todos os meses", _ => true),
            new("Com vendas", l => l.Origem.TemMovimento),
            new("Com DARF", l => l.DarfOrdenacao > 0)
        ]) { TextoSemRegistros = "Nenhuma venda de ações, ETFs, BDRs, FIIs ou cripto neste ano — nada a apurar mês a mês. Proventos e renda fixa vão para o relatório do IRPF." };

        Conteudo = TelaComTabela(Titulo, "Apuração mensal da renda variável. Clique num mês para ver o resultado por tipo e o DARF.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, grafico: _grafico);
    }

    public void Atualizar()
    {
        var ano = _ano.SelectedItem is ItemValor<int> item ? item.Valor : Hoje().Year;
        var resumo = _contexto.Investimentos().ResumoIr(ano);
        var hoje = Hoje();
        string R(decimal valor) => Formatador.Valor(valor, ApoioFichas.MoedaPadrao);
        string Resultado(ApuracaoMes mes, GrupoIr grupo) =>
            mes.Grupos.FirstOrDefault(g => g.Grupo == grupo) is { } g && (g.Vendas > 0 || g.Resultado != 0) ? R(g.Resultado) : Formatador.TextoOuTraco(null);

        var proximoDarf = resumo.Meses.Where(m => m.Darf6015 + m.Darf4600 > 0 && m.Vencimento >= hoje).MinBy(m => m.Vencimento);
        _indicadores.Mostrar(
            new Indicador("DARF no ano", R(resumo.Meses.Sum(m => m.Darf6015 + m.Darf4600)),
                proximoDarf is null ? "nada a pagar pela frente" : $"próximo vence {Formatador.Prazo(proximoDarf.Vencimento, hoje)}", proximoDarf is null ? null : "StatusAviso"),
            new Indicador("Ganhos isentos", R(resumo.GanhoIsentoAcoes), "vendas de ações até R$ 20 mil no mês",
                Dica: "Ganho em ações (fora day trade) é isento de IR quando o total vendido no mês não passa de R$ 20 mil. Vai na declaração como rendimento isento."),
            new Indicador("Prejuízo a compensar", R(resumo.PrejuizoComum + resumo.PrejuizoDayTrade + resumo.PrejuizoFii),
                $"comum {R(resumo.PrejuizoComum)} · DT {R(resumo.PrejuizoDayTrade)} · FII {R(resumo.PrejuizoFii)}",
                Dica: "Prejuízos abatem lucros futuros do mesmo tipo (comum, day trade ou FII), sem prazo para acabar."),
            new Indicador("Proventos no ano", R(resumo.Dividendos + resumo.RendimentosFii + resumo.Jcp), "dividendos, FII e JCP · vão no relatório do IRPF"));
        _grafico.Child = GraficoResultado(resumo.Meses.Select(m => (m.Mes, m.Grupos.Sum(g => g.Resultado) + m.GanhoIsentoAcoes + m.GanhoIsentoCripto)).ToList());
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        _filtro.AtualizarDados(resumo.Meses.Select(m =>
        {
            var darf = m.Darf6015 + m.Darf4600;
            var (status, classe, linha) = darf > 0 ? (m.Vencimento < hoje ? ("Venceu", "etiqueta-vencida", "linha-perigo") : ("A pagar", "etiqueta-a-vencer", "linha-aviso"))
                : m.AcumuladoParaProximo > 0 ? ("Abaixo de R$ 10", "etiqueta-informativo", "linha-informativa")
                : m.GanhoIsentoAcoes > 0 || m.GanhoIsentoCripto > 0 ? ("Isento", "etiqueta-em-dia", "linha-ok")
                : m.TemMovimento ? ("Sem imposto", "etiqueta-em-dia", "linha-ok")
                : ("Sem vendas", "etiqueta-arquivado", "linha-neutra");
            var nomeMes = m.Mes.ToString("MMMM", cultura);
            return new ApuracaoLinha(m.Mes, char.ToUpperInvariant(nomeMes[0]) + nomeMes[1..], m.VendasAcoes > 0 ? R(m.VendasAcoes) : Formatador.TextoOuTraco(null),
                Resultado(m, GrupoIr.Comum), Resultado(m, GrupoIr.DayTrade), Resultado(m, GrupoIr.Fii), Resultado(m, GrupoIr.Cripto),
                R(m.ImpostoRendaVariavel + m.Darf4600), m.IrRetido > 0 ? R(m.IrRetido) : Formatador.TextoOuTraco(null), darf > 0 ? R(darf) : Formatador.TextoOuTraco(null),
                darf > 0 ? Formatador.Data(m.Vencimento) : Formatador.TextoOuTraco(null), status, classe, linha, m);
        }).ToList());
    }

    /// <summary>Resultado das vendas mês a mês: barra teal para cima no ganho e vermelha abaixo do zero no prejuízo, com o valor
    /// escrito na ponta (só nos meses com venda) e a inicial do mês embaixo. Sem grade além da linha do zero.</summary>
    private static UIElement GraficoResultado(IReadOnlyList<(DateOnly Mes, decimal Resultado)> meses)
    {
        const double Altura = 150, Rotulo = 16, Eixo = 18;
        var titulo = Texto("Resultado das vendas por mês", 14, "Text1", FontWeights.SemiBold);
        var tela = new Canvas { Height = Altura };
        var ganho = (double)meses.Select(m => m.Resultado).DefaultIfEmpty().Max();
        var perda = -(double)meses.Select(m => m.Resultado).DefaultIfEmpty().Min();
        ganho = Math.Max(0, ganho);
        perda = Math.Max(0, perda);
        void Desenhar()
        {
            tela.Children.Clear();
            var largura = tela.ActualWidth;
            if (largura <= 0 || meses.Count == 0)
            {
                return;
            }

            // Faixa útil entre o rótulo de cima, o de baixo (só com prejuízo) e as iniciais dos meses; o zero divide pelo tamanho.
            var util = Altura - Rotulo - Eixo - (perda > 0 ? Rotulo : 0);
            var escala = util / Math.Max(1, ganho + perda);
            var zero = ganho + perda == 0 ? Altura - Eixo : Rotulo + ganho * escala;
            var passo = largura / meses.Count;
            tela.Children.Add(new Line { X1 = 0, X2 = largura, Y1 = zero, Y2 = zero, Stroke = Pincel("Line"), StrokeThickness = 1 });
            for (var i = 0; i < meses.Count; i++)
            {
                var (mes, resultado) = meses[i];
                var centro = passo * i + passo / 2;
                if (resultado != 0)
                {
                    var negativo = resultado < 0;
                    var barra = new Rectangle
                    {
                        Width = Math.Min(28, passo * 0.5),
                        Height = Math.Max(2, Math.Abs((double)resultado) * escala),
                        RadiusX = 3,
                        RadiusY = 3,
                        Fill = Pincel(negativo ? "StatusVencido" : "Teal")
                    };
                    Colocar(barra, centro, negativo ? zero : zero - barra.Height, barra.Width);
                    var rotulo = Texto((negativo ? "− " : string.Empty) + Formatador.Compacto(Math.Abs(resultado)), 11, negativo ? "StatusVencidoText" : "Text1");
                    Colocar(rotulo, centro, negativo ? zero + barra.Height + 1 : zero - barra.Height - Rotulo);
                }

                Colocar(Texto(mes.ToString("MMM", PtBr).TrimEnd('.'), 11, "Text3"), centro, Altura - Eixo + 3);
            }

            if (ganho + perda == 0)
            {
                Colocar(Texto("Nenhuma venda neste ano. O resultado aparece aqui quando você registrar uma venda em Operações.", 13, "Text2"), largura / 2, (Altura - Eixo) / 2 - 10);
            }

            void Colocar(FrameworkElement elemento, double centro, double topo, double? larguraFixa = null)
            {
                elemento.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(elemento, centro - (larguraFixa ?? elemento.DesiredSize.Width) / 2);
                Canvas.SetTop(elemento, topo);
                tela.Children.Add(elemento);
            }
        }

        tela.SizeChanged += (_, _) => Desenhar();
        return UiApoio.Coluna(12, titulo, tela);
    }

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Mês", nameof(ApuracaoLinha.Mes), Estrela(1), 90, estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(ApuracaoLinha.Status), nameof(ApuracaoLinha.StatusClasse), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Imposto", nameof(ApuracaoLinha.Imposto), new DataGridLength(110)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("DARF", nameof(ApuracaoLinha.Darf), new DataGridLength(110), nameof(ApuracaoLinha.DarfOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vence", nameof(ApuracaoLinha.Vencimento), new DataGridLength(110)));
        TabelaApoio.ConfigurarLinhas<ApuracaoLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private static void AbrirFicha(ApuracaoLinha linha) =>
        FichaDialogo.Mostrar(new Ficha($"{linha.Mes} de {linha.Id.Year}", linha.Status, linha.StatusClasse,
                linha.DarfOrdenacao > 0 ? linha.Darf : null, linha.DarfOrdenacao > 0 ? $"DARF · vence {linha.Vencimento}" : "sem DARF neste mês",
            [
                new SecaoFicha("Resultado das vendas por tipo",
                [
                    new CampoFicha("Vendas de ações", linha.VendasAcoes),
                    new CampoFicha("Operações comuns", linha.Comum),
                    new CampoFicha("Day trade", linha.DayTrade),
                    new CampoFicha("Fundos imobiliários", linha.Fii),
                    new CampoFicha("Cripto", linha.Cripto)
                ]),
                new SecaoFicha("Imposto",
                [
                    new CampoFicha("Imposto do mês", linha.Imposto),
                    new CampoFicha("IR retido (dedo-duro)", linha.IrRetido),
                    new CampoFicha("DARF a pagar", linha.Darf),
                    new CampoFicha("Vencimento", linha.Vencimento)
                ])
            ]),
            new AcaoFicha("Fechar", () => { }), [], [], null);
}
