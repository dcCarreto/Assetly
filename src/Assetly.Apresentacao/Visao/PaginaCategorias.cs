using System.Windows;
using System.Windows.Controls;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Linha da lista: a principal em negrito com as subcategorias recuadas logo abaixo; <paramref name="Grupo"/> diz a relação
/// ("3 subcategorias" na principal, "em Alimentação" na subcategoria) para a linha se explicar mesmo fora da ordem (busca, filtros).</summary>
internal sealed record CategoriaLinha(
    CategoriaId Id, string Nome, string Grupo, string Tipo, string Principal, string Criada, string Status, string StatusClasse,
    string Usos, int UsosOrdenacao, string NoAno, decimal NoAnoOrdenacao, FontWeight Peso, Thickness Recuo, string TextoBusca,
    IReadOnlyList<Categoria> Subcategorias, Categoria Origem);

/// <summary>Categorias de receita e despesa: as do sistema (já ligadas às contas de veículos, imóveis, saúde...) e as do usuário.</summary>
internal sealed class PaginaCategorias : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<CategoriaLinha> _filtro;

    public string Titulo => "Categorias";
    public UIElement Conteudo { get; }

    internal PaginaCategorias(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar categoria ou subcategoria", "Nova categoria", () => Criar());

        _filtro = new FiltroTabela<CategoriaLinha>(_tabela, l => l.Id, l => l.TextoBusca,
        [
            new("Despesas", l => l.Origem.Tipo == TipoCategoria.Despesa && !l.Origem.Oculta),
            new("Receitas", l => l.Origem.Tipo == TipoCategoria.Receita && !l.Origem.Oculta),
            new("Sem uso no ano", l => l.UsosOrdenacao == 0 && !l.Origem.Oculta),
            new("Ocultas", l => l.Origem.Oculta),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma categoria. Crie uma com \"Nova categoria\"." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo,
            $"Principais em negrito, subcategorias recuadas. O total da principal já soma as subcategorias (valores de {Hoje().Year}).", direita,
            _filtro.Barra, _tabela, null, null, null, [("Regras de importação de extrato…", () => ImportacaoExtratoDialogo.Regras(_contexto), true)]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => Criar(), () => Renomear(Selecionada().Origem), () => Excluir(Selecionada().Origem));
    }

    public void Atualizar()
    {
        var ano = Hoje().Year;
        var todas = _contexto.RepositorioCategoria.Listar();
        var porId = todas.ToDictionary(c => c.Id);
        // Total e quantidade de lançamentos do ano, somando a subcategoria também na principal. Os usos contam qualquer moeda.
        var totais = new Dictionary<CategoriaId, decimal>();
        var usos = new Dictionary<CategoriaId, int>();
        foreach (var m in _contexto.LivroCaixa().Movimentos().Where(m => m.Data.Year == ano && m.Categoria is not null))
        {
            var id = m.Categoria!.Value;
            var pai = porId.TryGetValue(id, out var categoria) ? categoria.PaiId : null;
            foreach (var alvo in pai is { } p ? [id, p] : new[] { id })
            {
                usos[alvo] = usos.GetValueOrDefault(alvo) + 1;
                if (m.Moeda == ApoioFichas.MoedaPadrao)
                {
                    totais[alvo] = totais.GetValueOrDefault(alvo) + m.Valor;
                }
            }
        }

        var filhas = todas.Where(c => c.PaiId is not null).ToLookup(c => c.PaiId!.Value);
        _filtro.AtualizarDados(todas.Select(c =>
        {
            var total = totais.GetValueOrDefault(c.Id);
            var quantidade = usos.GetValueOrDefault(c.Id);
            var subcategorias = filhas[c.Id].OrderBy(f => f.Nome, StringComparer.CurrentCulture).ToList();
            var principal = c.PaiId is { } pai && porId.TryGetValue(pai, out var p) ? p : null;
            var grupo = (c.Oculta ? "oculta · " : string.Empty) + (principal is not null ? $"em {principal.Nome}"
                : subcategorias.Count switch { 0 => "sem subcategorias", 1 => "1 subcategoria", var n => $"{n} subcategorias" });
            // A principal também é achada pelo nome das subcategorias, e a subcategoria pelo da principal.
            var busca = string.Join(' ', subcategorias.Select(f => f.Nome).Prepend(principal?.Nome ?? string.Empty).Prepend(c.Nome));
            return new CategoriaLinha(c.Id, c.Nome, grupo, Formatador.TextoEnum(c.Tipo), principal?.Nome ?? Formatador.TextoOuTraco(null),
                c.Sistema ? "Assetly" : "Você", c.Oculta ? "Oculta" : string.Empty, "etiqueta-arquivado",
                quantidade == 0 ? "—" : quantidade.ToString(System.Globalization.CultureInfo.CurrentCulture), quantidade,
                total == 0 ? "—" : Formatador.Valor(total, ApoioFichas.MoedaPadrao), total,
                principal is null ? FontWeights.SemiBold : FontWeights.Normal, new Thickness(principal is null ? 0 : 22, 0, 0, 0), busca, subcategorias, c);
        })
        // Principal seguida das suas subcategorias.
        .OrderBy(l => l.Origem.Tipo).ThenBy(l => l.Origem.PaiId is { } pai && porId.TryGetValue(pai, out var p) ? p.Nome : l.Origem.Nome, StringComparer.CurrentCulture)
        .ThenBy(l => l.Origem.PaiId is null ? 0 : 1).ThenBy(l => l.Origem.Nome, StringComparer.CurrentCulture).ToList());
    }

    private CategoriaLinha Selecionada() => Selecionado<CategoriaLinha>(_tabela, "Selecione uma categoria.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        var nome = TabelaApoio.ColunaTexto("Categoria", nameof(CategoriaLinha.Nome), Estrela(1.4), estiloBase: "CelulaDestaqueStyle");
        nome.ElementStyle.Setters.Add(new Setter(TextBlock.FontWeightProperty, new System.Windows.Data.Binding(nameof(CategoriaLinha.Peso))));
        nome.ElementStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new System.Windows.Data.Binding(nameof(CategoriaLinha.Recuo))));
        nome.CanUserSort = false; // ordenar por nome desfaria o agrupamento principal → subcategorias
        _tabela.Columns.Add(nome);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Grupo", nameof(CategoriaLinha.Grupo), Estrela(1), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Lançamentos no ano", nameof(CategoriaLinha.Usos), new DataGridLength(150), nameof(CategoriaLinha.UsosOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Total no ano", nameof(CategoriaLinha.NoAno), new DataGridLength(140), nameof(CategoriaLinha.NoAnoOrdenacao)));
        TabelaApoio.ConfigurarLinhas<CategoriaLinha>(_tabela, _ => "linha-informativa", aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private void Criar(Categoria? dentroDe = null)
    {
        var principal = dentroDe is { PaiId: { } pai } ? _contexto.RepositorioCategoria.Listar().FirstOrDefault(c => c.Id == pai) : dentroDe;
        // Quem está vendo as receitas quer criar uma receita.
        var tipo = Combo(principal?.Tipo ?? (_filtro.Selecionado == 1 ? TipoCategoria.Receita : TipoCategoria.Despesa));
        tipo.IsEnabled = principal is null;
        var nome = CampoTexto("Nome", null);
        var pais = new ComboBox { Style = (Style)Application.Current.Resources["ComboDialogoStyle"], HorizontalAlignment = HorizontalAlignment.Stretch };

        void PreencherPais()
        {
            var itens = _contexto.RepositorioCategoria.Listar()
                .Where(c => c.PaiId is null && c.Tipo == ValorEnum<TipoCategoria>(tipo) && !c.Oculta)
                .OrderBy(c => c.Nome, StringComparer.CurrentCulture)
                .Select(c => new ItemValor<CategoriaId?>(c.Id, c.Nome))
                .Prepend(new ItemValor<CategoriaId?>(null, "Nenhuma: é uma categoria principal"))
                .ToList();
            pais.ItemsSource = itens;
            pais.SelectedItem = itens.FirstOrDefault(i => i.Valor == principal?.Id) ?? itens[0];
        }

        tipo.SelectionChanged += (_, _) => PreencherPais();
        PreencherPais();

        var grade = GradeFormulario();
        nome.Tag = principal is null ? "Ex.: Pets" : $"Ex.: uma parte de {principal.Nome}";
        pais.ToolTip = "Escolha uma categoria para criar uma subcategoria dela (ex.: Pets › Veterinário). Subcategorias somam no total da principal, no orçamento e nos relatórios.";
        AdicionarCampo(grade, 0, 0, "Nome *", nome);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Fica dentro de", pais, ocupaLinhaToda: true);
        if (MostrarFormulario(principal is null ? "Nova categoria" : $"Nova subcategoria de {principal.Nome}", grade,
                () => _contexto.GerenciarCategorias().Criar(nome.Text, ValorEnum<TipoCategoria>(tipo), (pais.SelectedItem as ItemValor<CategoriaId?>)?.Valor), 560))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AbrirFicha(CategoriaLinha linha)
    {
        var categoria = linha.Origem;
        var principal = categoria.PaiId is null;
        var subcategorias = _filtro.Todos.Where(l => l.Origem.PaiId == categoria.Id).ToList();
        var usos = linha.UsosOrdenacao switch { 0 => "nenhum lançamento no ano", 1 => "1 lançamento no ano", var n => $"{n} lançamentos no ano" };
        var subtitulo = $"{usos} · {(principal ? "categoria principal" : $"subcategoria de {linha.Principal}")} de {linha.Tipo.ToLowerInvariant()}" +
            (principal && subcategorias.Count > 0 ? ", já somando as subcategorias" : string.Empty);
        FichaDialogo.Mostrar(new Ficha(categoria.Nome, linha.Status, linha.StatusClasse, Formatador.Valor(linha.NoAnoOrdenacao, ApoioFichas.MoedaPadrao), subtitulo,
            [
                new SecaoFicha("Categoria",
                [
                    new CampoFicha("Tipo", linha.Tipo),
                    new CampoFicha("Dentro de", linha.Principal),
                    new CampoFicha("Criada por", linha.Criada)
                ]),
                new SecaoFicha("Subcategorias (total no ano)", subcategorias.Select(s => new CampoFicha(s.Nome + (s.Origem.Oculta ? " (oculta)" : string.Empty),
                    Formatador.Valor(s.NoAnoOrdenacao, ApoioFichas.MoedaPadrao))).ToList(),
                    principal && subcategorias.Count == 0 ? "Nenhuma ainda. Use \"Nova subcategoria\" para separar os gastos desta categoria (ex.: Alimentação › Delivery)." : null)
            ]),
            new AcaoFicha("Renomear", () => Renomear(categoria)), [new AcaoFicha(principal ? "Nova subcategoria" : $"Nova subcategoria de {linha.Principal}", () => Criar(categoria))],
            [new AcaoFicha(categoria.Oculta ? "Mostrar de novo" : "Ocultar", () => Ocultar(categoria))], new AcaoFicha("Excluir…", () => Excluir(categoria)));
    }

    private void Renomear(Categoria categoria)
    {
        var nome = CampoTexto("Nome", categoria.Nome);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Nome *", nome, ocupaLinhaToda: true);
        if (MostrarFormulario($"Renomear: {categoria.Nome}", grade, () => _contexto.GerenciarCategorias().Renomear(categoria.Id, nome.Text), 480))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Ocultar(Categoria categoria)
    {
        _contexto.GerenciarCategorias().Ocultar(categoria.Id, !categoria.Oculta);
        _contexto.NotificarAlteracao();
    }

    private void Excluir(Categoria categoria)
    {
        if (!MostrarConfirmacao("Excluir categoria", $"A categoria \"{categoria.Nome}\" (e as subcategorias dela) será excluída. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Categoria: {categoria.Nome}", () => _contexto.GerenciarCategorias().Excluir(categoria.Id));
        _contexto.NotificarAlteracao();
    }
}
