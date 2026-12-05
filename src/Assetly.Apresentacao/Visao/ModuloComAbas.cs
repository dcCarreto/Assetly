using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Assetly.Apresentacao.Visao;

/// <summary>Uma página dentro de um <see cref="ModuloComAbas"/> — mesma ideia de <see cref="IModulo"/>,
/// mas sem entrada própria na barra lateral.</summary>
internal interface IPagina
{
    string Titulo { get; }

    UIElement Conteudo { get; }

    void Atualizar();

    bool Localizar(object chave) => false;
}

/// <summary>
/// Módulo da barra lateral que agrupa várias páginas em abas (ex.: Bens = Bens, Garantias, Manutenções e Documentos).
/// Evita encher a barra lateral com uma entrada por tabela, mantendo tudo de um assunto junto. Cabeçalho único: o título
/// de todas as abas é o nome do módulo; o subtítulo é o da aba ativa.
/// </summary>
internal sealed class ModuloComAbas : IModulo
{
    private readonly IReadOnlyList<IPagina> _paginas;
    private readonly List<ToggleButton> _abas = [];
    private readonly List<TextBlock> _selos = [];
    private readonly ContentControl _area = new();
    private readonly Func<int> _contador;
    private int _selecionada;
    private readonly Border _faixa;
    private readonly Border _faixaNoTopo = new() { Margin = new Thickness(18, 8, 20, 0) };

    public string Titulo { get; }
    public string Descricao { get; }
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador();

    internal IReadOnlyList<IPagina> Paginas => _paginas;

    internal ModuloComAbas(string titulo, string descricao, Func<int> contador, params IPagina[] paginas)
    {
        Titulo = titulo;
        Descricao = descricao;
        _contador = contador;
        _paginas = paginas;

        // Quebra em duas linhas quando as abas não cabem (janela estreita, módulo com muitas abas).
        var barra = new WrapPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < paginas.Length; i++)
        {
            var indice = i;
            var recursos = Application.Current.Resources;
            var selo = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)recursos["StatusVencidoText"],
                Padding = new Thickness(5, 1, 5, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var fundoSelo = new Border
            {
                Background = (Brush)recursos["StatusVencidoTab"],
                CornerRadius = (CornerRadius)recursos["RadiusBadge"],
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = selo
            };
            _selos.Add(selo);
            var aba = new ToggleButton
            {
                Style = (Style)recursos["AbaStyle"],
                Content = UiApoio.Linha(6, new TextBlock { Text = paginas[i].Titulo, VerticalAlignment = VerticalAlignment.Center }, fundoSelo),
                IsChecked = i == 0
            };
            AutomationProperties.SetName(aba, $"Aba {paginas[i].Titulo}");
            aba.Click += (_, _) => Selecionar(indice);
            _abas.Add(aba);
            barra.Children.Add(aba);
        }

        _faixa = new Border
        {
            BorderBrush = (Brush)Application.Current.Resources["Line"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = barra
        };
        foreach (var pagina in paginas)
        {
            if (LayoutApoio.TituloDaTela(pagina.Conteudo) is { } tituloTela)
            {
                tituloTela.Text = titulo;
            }
        }

        _faixaNoTopo.Child = null;
        DockPanel.SetDock(_faixaNoTopo, Dock.Top);

        var raiz = new DockPanel { Focusable = true, FocusVisualStyle = null };
        raiz.Children.Add(_faixaNoTopo);
        raiz.Children.Add(_area);
        // A tela principal foca o conteúdo do módulo ao trocar de módulo; repassa o foco para a página
        // visível para que os atalhos dela (Ctrl+N, F2, Delete...) funcionem de imediato.
        raiz.GotKeyboardFocus += (_, e) =>
        {
            if (ReferenceEquals(e.NewFocus, raiz))
            {
                FocarPagina();
            }
        };
        Conteudo = raiz;
        MostrarAbasNaPagina(paginas[0]);
        _area.Content = paginas[0].Conteudo;
    }

    public void Atualizar()
    {
        foreach (var pagina in _paginas)
        {
            pagina.Atualizar();
        }
    }

    /// <summary>Número vermelho ao lado do nome da aba: quantos vencidos a página tem (0 esconde).</summary>
    internal void MostrarVencidos(Func<IPagina, int> vencidos)
    {
        for (var i = 0; i < _paginas.Count; i++)
        {
            var quantidade = vencidos(_paginas[i]);
            _selos[i].Text = quantidade.ToString(System.Globalization.CultureInfo.CurrentCulture);
            ((FrameworkElement)_selos[i].Parent).Visibility = quantidade > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public bool Localizar(object chave)
    {
        for (var i = 0; i < _paginas.Count; i++)
        {
            if (_paginas[i].Localizar(chave))
            {
                Selecionar(i);
                return true;
            }
        }

        return false;
    }

    internal void MostrarPagina(IPagina pagina)
    {
        var indice = _paginas.ToList().IndexOf(pagina);
        if (indice >= 0)
        {
            Selecionar(indice);
        }
    }

    internal int QuantidadeAbas => _paginas.Count;

    internal void Selecionar(int indice)
    {
        _selecionada = indice;
        for (var i = 0; i < _abas.Count; i++)
        {
            _abas[i].IsChecked = i == indice;
        }

        MostrarAbasNaPagina(_paginas[indice]);
        _area.Content = _paginas[indice].Conteudo;
        FocarPagina();
    }

    /// <summary>As abas vão para logo abaixo do cabeçalho da página (como nas outras telas, o título não desce); uma página que
    /// não tem esse lugar as recebe no topo, como antes.</summary>
    private void MostrarAbasNaPagina(IPagina pagina)
    {
        if (_faixa.Parent is ContentControl anterior)
        {
            anterior.Content = null;
        }
        else if (_faixa.Parent is Border borda)
        {
            borda.Child = null;
        }

        if (LayoutApoio.LugarDasAbas(pagina.Conteudo) is { } lugar)
        {
            _faixa.Margin = new Thickness(0, 0, 0, 12);
            lugar.Content = _faixa;
        }
        else
        {
            _faixa.Margin = new Thickness(0);
            _faixaNoTopo.Child = _faixa;
        }
    }

    private void FocarPagina()
    {
        var conteudo = _paginas[_selecionada].Conteudo;
        if (conteudo.Focusable)
        {
            conteudo.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => conteudo.Focus());
        }
    }
}
