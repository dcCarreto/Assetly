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

    /// <summary>Quantos registros vencidos a página tem: aparece em vermelho ao lado do nome da aba (0 = nada).</summary>
    int Vencidos => 0;
}

/// <summary>
/// Módulo da barra lateral que agrupa várias páginas em abas (ex.: Automóveis = Veículos, Abastecimentos
/// e Despesas). Evita encher a barra lateral com uma entrada por tabela, mantendo tudo de um assunto junto.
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
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = selo
            };
            _selos.Add(selo);
            var aba = new ToggleButton
            {
                Style = (Style)recursos["AbaStyle"],
                Content = UiApoio.Linha(0, new TextBlock { Text = paginas[i].Titulo, VerticalAlignment = VerticalAlignment.Center }, fundoSelo),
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
        for (var i = 0; i < _paginas.Count; i++)
        {
            _paginas[i].Atualizar();
            var vencidos = _paginas[i].Vencidos;
            _selos[i].Text = vencidos.ToString(System.Globalization.CultureInfo.CurrentCulture);
            ((FrameworkElement)_selos[i].Parent).Visibility = vencidos > 0 ? Visibility.Visible : Visibility.Collapsed;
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
