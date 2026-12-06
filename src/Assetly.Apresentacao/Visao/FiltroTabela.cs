using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>Uma opção de chip da barra de filtros — rótulo e o predicado que decide quais linhas ela inclui.
/// Alerta: a contagem fica vermelha quando há registros (ex.: "Vencidas").</summary>
internal sealed record OpcaoFiltro<T>(string Rotulo, Func<T, bool> Incluir, bool Alerta = false);

/// <summary>
/// Barra de filtros por chip + busca em memória + contagem "N de M registros", reaproveitada pelas
/// telas de tabela. Mantém a lista mestre (todos os registros já formatados em linha) e recalcula a
/// lista filtrada da tabela sempre que o filtro, a busca ou os dados mudam. O primeiro item de
/// <paramref name="opcoes"/> é sempre o selecionado por padrão.
/// </summary>
internal sealed class FiltroTabela<T> where T : class
{
    private readonly DataGrid _tabela;
    private readonly Func<T, object> _chave;
    private readonly Func<T, string> _textoBusca;
    private readonly IReadOnlyList<OpcaoFiltro<T>> _opcoes;
    private readonly List<ToggleButton> _chips = [];
    private readonly List<TextBlock> _contagens = [];
    private readonly TextBlock _contagem;
    private IReadOnlyList<T> _mestre = [];
    private int _filtroSelecionado;
    private string _busca = string.Empty;
    private TextBox? _caixaBusca;

    internal FrameworkElement Barra { get; }

    /// <summary>Índice do chip selecionado (a ordem de <c>opcoes</c>).</summary>
    internal int Selecionado => _filtroSelecionado;

    /// <summary>Todas as linhas carregadas, sem filtro nem busca.</summary>
    internal IReadOnlyList<T> Todos => _mestre;

    /// <summary>O que a tabela mostra quando ainda não há nenhum registro: o que vai ali e como começar.</summary>
    internal string TextoSemRegistros { get; init; } = "Nenhum registro ainda. Use o botão de criar, no topo da tela.";

    /// <summary>O que se conta em "12 de 12 …" (ex.: "bens").</summary>
    internal string Contados { get; init; } = "registros";

    /// <summary>Depois de cada filtragem, com as linhas que ficaram visíveis.</summary>
    internal event Action<IReadOnlyList<T>>? Aplicado;

    internal FiltroTabela(DataGrid tabela, Func<T, object> chave, Func<T, string> textoBusca, IReadOnlyList<OpcaoFiltro<T>> opcoes)
    {
        _tabela = tabela;
        _chave = chave;
        _textoBusca = textoBusca;
        _opcoes = opcoes;

        var recursos = Application.Current.Resources;
        var chipsPainel = new WrapPanel();
        for (var i = 0; i < opcoes.Count; i++)
        {
            var indice = i;
            var contagem = new TextBlock { Margin = new Thickness(6, 0, 0, 0) };
            var rotulo = new StackPanel { Orientation = Orientation.Horizontal };
            rotulo.Children.Add(new TextBlock { Text = opcoes[i].Rotulo });
            rotulo.Children.Add(contagem);
            var chip = new ToggleButton
            {
                Style = (Style)recursos["ChipFilterStyle"],
                Content = rotulo,
                Margin = new Thickness(0, 0, 6, 0),
                IsChecked = i == 0
            };
            chip.Checked += (_, _) => PintarContagem(indice);
            chip.Unchecked += (_, _) => PintarContagem(indice);
            System.Windows.Automation.AutomationProperties.SetName(chip, opcoes[i].Rotulo);
            _contagens.Add(contagem);
            chip.Click += (_, _) =>
            {
                if (chip.IsChecked != true)
                {
                    chip.IsChecked = true;
                    return;
                }

                for (var j = 0; j < _chips.Count; j++)
                {
                    if (j != indice)
                    {
                        _chips[j].IsChecked = false;
                    }
                }

                _filtroSelecionado = indice;
                Aplicar();
            };
            _chips.Add(chip);
            chipsPainel.Children.Add(chip);
        }

        _contagem = new TextBlock
        {
            Style = (Style)recursos["CelulaNumeroStyle"],
            FontSize = (double)recursos["FontSizeLabel"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)recursos["Text3"]
        };

        var grade = new Grid { MinHeight = (double)recursos["ChipHeight"] };
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(chipsPainel, 0);
        Grid.SetColumn(_contagem, 1);
        grade.Children.Add(chipsPainel);
        grade.Children.Add(_contagem);
        Barra = grade;
    }

    /// <summary>Liga a caixa de busca da tela ao filtro (e permite que <see cref="Localizar"/> a limpe).</summary>
    internal void ConectarBusca(TextBox busca)
    {
        _caixaBusca = busca;
        busca.TextChanged += (_, _) => DefinirBusca(busca.Text);
    }

    /// <summary>Mostra e seleciona o registro com esta chave (vindo da busca geral): escolhe um filtro que o mostre e limpa a busca,
    /// para ele não ficar escondido. Falso se o registro não está nesta tabela.</summary>
    internal bool Localizar(object chave)
    {
        var item = _mestre.FirstOrDefault(linha => Equals(_chave(linha), chave));
        if (item is null)
        {
            return false;
        }

        // O primeiro filtro que mostra o registro (normalmente "Todos"; em Alertas, o primeiro pode esconder os resolvidos).
        var filtro = Math.Max(0, _opcoes.ToList().FindIndex(opcao => opcao.Incluir(item)));
        for (var i = 0; i < _chips.Count; i++)
        {
            _chips[i].IsChecked = i == filtro;
        }

        _filtroSelecionado = filtro;
        if (_caixaBusca is not null)
        {
            _caixaBusca.Text = string.Empty;
        }

        _busca = string.Empty;
        Aplicar();
        var visivel = _tabela.Items.Cast<object>().FirstOrDefault(linha => linha is T t && Equals(_chave(t), chave));
        _tabela.SelectedItem = visivel;
        if (visivel is not null)
        {
            _tabela.ScrollIntoView(visivel);
        }

        return true;
    }

    internal void DefinirBusca(string texto)
    {
        _busca = texto.Trim();
        Aplicar();
    }

    internal void AtualizarDados(IReadOnlyList<T> itens)
    {
        _mestre = itens;
        for (var i = 0; i < _opcoes.Count; i++)
        {
            _contagens[i].Text = _mestre.Count(_opcoes[i].Incluir).ToString(System.Globalization.CultureInfo.CurrentCulture);
            PintarContagem(i);
        }

        Aplicar();
    }

    /// <summary>Contagem em Texto 3; teal no chip ativo; vermelha num chip de alerta com registros.</summary>
    private void PintarContagem(int indice)
    {
        if (indice >= _contagens.Count)
        {
            return;
        }

        var chave = _chips[indice].IsChecked == true ? "AccentPrimary"
            : _opcoes[indice].Alerta && _contagens[indice].Text is not ("" or "0") ? "StatusVencidoText"
            : "Text3";
        _contagens[indice].SetResourceReference(TextBlock.ForegroundProperty, chave);
    }

    private void Aplicar()
    {
        IEnumerable<T> filtrados = _mestre.Where(_opcoes[_filtroSelecionado].Incluir);
        if (!string.IsNullOrEmpty(_busca))
        {
            filtrados = filtrados.Where(item => _textoBusca(item).Contains(_busca, StringComparison.OrdinalIgnoreCase));
        }

        var lista = filtrados.ToList();
        TabelaApoio.RecarregarTabela(_tabela, lista, _chave);
        _contagem.Text = $"{lista.Count} de {_mestre.Count} {Contados}";
        TabelaApoio.MostrarAvisoVazio(_tabela, _mestre.Count == 0 ? TextoSemRegistros
            : lista.Count == 0 ? "Nada encontrado com este filtro ou busca. Volte ao primeiro filtro ou limpe a busca." : null, _mestre.Count == 0);
        Aplicado?.Invoke(lista);
    }
}
