using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Montagem do módulo "Finanças" a partir das suas páginas.</summary>
internal static class ModuloFinancas
{
    internal static ModuloComAbas Criar(ContextoAplicacao contexto)
    {
        var lancamentos = new PaginaLancamentos(contexto);
        var contas = new PaginaContas(contexto);
        return new ModuloComAbas(TituloModulo, "Contas e lançamentos", () => contas.Quantidade,
            new PaginaVisaoFinanceira(contexto, lancamentos), lancamentos, contas, new PaginaFaturas(contexto), new PaginaOrcamento(contexto), new PaginaMetas(contexto), new PaginaEmprestimos(contexto), new PaginaRelatoriosFinanceiros(contexto), new PaginaCategorias(contexto));
    }
}

/// <summary>Resumo do mês: saldo das contas, receitas e despesas, faturas, o que vence nos próximos dias e onde o dinheiro foi.</summary>
internal sealed class PaginaVisaoFinanceira : IPagina
{
    private const int DiasProximos = 15;
    private const int MaximoLinhas = 12;

    private readonly ContextoAplicacao _contexto;
    // 5 cards lado a lado; na janela estreita, 3 por linha (senão os valores são cortados).
    private readonly System.Windows.Controls.Primitives.UniformGrid _cards = new() { Columns = 5, Margin = new Thickness(0, 0, -12, 2) };
    private readonly StackPanel _proximos = new() { Margin = new Thickness(18, 6, 18, 14) };
    private readonly StackPanel _categorias = new() { Margin = new Thickness(18, 6, 18, 14) };
    private readonly TextBlock _contadorProximos = new();
    private readonly TextBlock _contadorCategorias = new();

    public string Titulo => "Visão geral";
    public UIElement Conteudo { get; }

    internal PaginaVisaoFinanceira(ContextoAplicacao contexto, PaginaLancamentos lancamentos)
    {
        _contexto = contexto;
        var novo = AcoesApoio.BotaoPrimarioCriacao("Novo lançamento", () => lancamentos.AbrirFormulario(null));
        var cabecalho = CabecalhoTela(Titulo, "Como está o dinheiro neste mês, somando contas, cartões e os gastos dos outros módulos.", novo);
        cabecalho.Margin = new Thickness(0, 0, 0, 14);
        _cards.SizeChanged += (_, e) => _cards.Columns = e.NewSize.Width >= 1350 ? 5 : e.NewSize.Width >= 900 ? 3 : 2;

        var listas = new Grid();
        listas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        listas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var proximos = PainelListaCard($"A pagar e a receber ({DiasProximos} dias)", _contadorProximos, new TextBlock(), _proximos);
        proximos.Margin = new Thickness(0, 0, 12, 0);
        var categorias = PainelListaCard("Gastos do mês por categoria", _contadorCategorias, new TextBlock(), _categorias);
        Grid.SetColumn(categorias, 1);
        listas.Children.Add(proximos);
        listas.Children.Add(categorias);

        // Lugar das abas logo abaixo do cabeçalho, como nas telas de tabela (ver ModuloComAbas).
        var abas = new ContentControl { Focusable = false };
        var raiz = new Grid { Margin = new Thickness(18, 16, 20, 18), Tag = abas };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(abas, 1);
        Grid.SetRow(_cards, 2);
        Grid.SetRow(listas, 3);
        raiz.Children.Add(cabecalho);
        raiz.Children.Add(abas);
        raiz.Children.Add(_cards);
        raiz.Children.Add(listas);
        Conteudo = raiz;
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var livro = _contexto.LivroCaixa();
        var movimentos = livro.Movimentos();
        var saldos = livro.Saldos(hoje).Where(s => !s.Conta.Arquivada).ToList();
        var doMes = movimentos.Where(m => m.Data >= InicioMes(hoje) && m.Data <= FimMes(hoje) && m.Moeda == ApoioFichas.MoedaPadrao).ToList();
        var receitas = doMes.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor);
        var despesas = doMes.Where(m => m.Tipo == TipoLancamento.Despesa).Sum(m => m.Valor);
        var contas = saldos.Where(s => !s.Conta.EhCartao).ToList();
        var faturas = saldos.Where(s => s.Conta.EhCartao)
            .SelectMany(s => LivroCaixa.Faturas(s.Conta, movimentos, hoje).Where(f => f.Status is StatusFatura.Fechada or StatusFatura.Vencida).Select(f => (f, s.Conta.Moeda)))
            .ToList();
        var vencidas = faturas.Count(f => f.f.Status == StatusFatura.Vencida);

        _cards.Children.Clear();
        Card(0, "Saldo nas contas", Formatador.TotalComSinal(contas.Select(s => (s.Atual, s.Conta.Moeda))),
            $"fim do mês {Formatador.TotalComSinal(contas.Select(s => (s.PrevistoFimDoMes, s.Conta.Moeda)))}", contas.Sum(s => s.Atual) < 0 ? "StatusPerigo" : "StatusOk");
        Card(1, "Receitas do mês", Formatador.Valor(receitas, ApoioFichas.MoedaPadrao), $"{doMes.Count(m => m.Tipo == TipoLancamento.Receita)} lançamento(s)", "StatusInfo");
        Card(2, "Despesas do mês", Formatador.Valor(despesas, ApoioFichas.MoedaPadrao),
            receitas - despesas >= 0 ? $"sobra {Formatador.Valor(receitas - despesas, ApoioFichas.MoedaPadrao)}" : $"falta {Formatador.Valor(despesas - receitas, ApoioFichas.MoedaPadrao)}",
            receitas - despesas >= 0 ? "StatusOk" : "StatusAviso");
        Card(3, "Faturas a pagar", Formatador.TotalComSinal(faturas.Select(f => (f.f.Restante, f.Moeda))),
            vencidas > 0 ? $"{vencidas} vencida(s)" : $"{faturas.Count} fechada(s)", vencidas > 0 ? "StatusPerigo" : "StatusNeutro");
        var patrimonio = _contexto.PatrimonioConsolidado(hoje);
        Card(4, "Patrimônio líquido", Formatador.Valor(patrimonio.Liquido, ApoioFichas.MoedaPadrao),
            patrimonio.TotalDividas > 0 ? $"dívidas {Formatador.Valor(patrimonio.TotalDividas, ApoioFichas.MoedaPadrao)}" : "sem dívidas",
            patrimonio.Liquido < 0 ? "StatusPerigo" : "StatusOk");

        var categoria = NomesCategorias(_contexto.RepositorioCategoria.Listar());
        var proximos = movimentos.Where(m => m.PagoEm is null && m.Data <= hoje.AddDays(DiasProximos)).OrderBy(m => m.Data).ToList();
        _contadorProximos.Text = proximos.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Preencher(_proximos, proximos.Take(MaximoLinhas).Select(m => (
            $"{Formatador.Data(m.Data)}  {m.Descricao}",
            Formatador.Valor(ValorComSinal(m), m.Moeda),
            m.Data < hoje ? "StatusPerigoText" : "TextBody")), proximos.Count, "Nada em aberto nos próximos dias.");

        var porCategoria = doMes.Where(m => m.Tipo == TipoLancamento.Despesa)
            .GroupBy(m => categoria(m.Categoria))
            .Select(g => (Nome: g.Key, Total: g.Sum(m => m.Valor)))
            .OrderByDescending(g => g.Total).ToList();
        _contadorCategorias.Text = porCategoria.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Preencher(_categorias, porCategoria.Take(MaximoLinhas).Select(g => (
            g.Nome,
            $"{Formatador.Valor(g.Total, ApoioFichas.MoedaPadrao)}  {(despesas > 0 ? g.Total / despesas : 0):P0}",
            "TextBody")), porCategoria.Count, "Nenhuma despesa neste mês.");
    }

    private void Card(int coluna, string titulo, string valor, string detalhe, string prefixo)
    {
        var card = ResumoOperacao(titulo, valor, detalhe, prefixo);
        card.Margin = new Thickness(0, 0, 12, 12);
        _cards.Children.Insert(Math.Min(coluna, _cards.Children.Count), card);
    }

    private static void Preencher(StackPanel painel, IEnumerable<(string Texto, string Valor, string Cor)> linhas, int total, string vazio)
    {
        var recursos = Application.Current.Resources;
        painel.Children.Clear();
        foreach (var (texto, valor, cor) in linhas)
        {
            var esquerda = UiApoio.Texto(texto, 12.5, FontWeights.Normal, (Brush)recursos[cor]);
            esquerda.TextTrimming = TextTrimming.CharacterEllipsis;
            esquerda.TextWrapping = TextWrapping.NoWrap;
            var direita = UiApoio.Texto(valor, 12.5, FontWeights.SemiBold, (Brush)recursos[cor]);
            direita.FontFamily = (FontFamily)recursos["FontMono"];
            direita.Margin = new Thickness(12, 0, 0, 0);
            var linha = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(direita, 1);
            linha.Children.Add(esquerda);
            linha.Children.Add(direita);
            painel.Children.Add(linha);
        }

        if (painel.Children.Count == 0)
        {
            painel.Children.Add(UiApoio.Texto(vazio, 12.5, FontWeights.Normal, (Brush)recursos["TextMuted"]));
        }
        else if (total > painel.Children.Count)
        {
            painel.Children.Add(UiApoio.Texto($"e mais {total - painel.Children.Count} — veja em Lançamentos.", 11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]));
        }
    }
}
