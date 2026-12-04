using System.Windows;
using System.Windows.Controls;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record CategoriaLinha(
    CategoriaId Id, string Nome, string Tipo, string Principal, string Criada, string Status, string StatusClasse, string NoAno, decimal NoAnoOrdenacao,
    Categoria Origem);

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
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar categoria", "Nova categoria", () => Criar());

        _filtro = new FiltroTabela<CategoriaLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Principal}",
        [
            new("Despesas", l => l.Origem.Tipo == TipoCategoria.Despesa && !l.Origem.Oculta),
            new("Receitas", l => l.Origem.Tipo == TipoCategoria.Receita && !l.Origem.Oculta),
            new("Usadas este ano", l => l.NoAnoOrdenacao != 0),
            new("Ocultas", l => l.Origem.Oculta),
            new("Todas", _ => true)
        ]);
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Como receitas e despesas são agrupadas nos totais, no orçamento e nos relatórios (totais do ano, em reais).", direita,
            _filtro.Barra, _tabela, null, null, null, [("Regras de importação de extrato…", () => ImportacaoExtratoDialogo.Regras(_contexto), true)]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => Criar(), () => Renomear(Selecionada().Origem), () => Excluir(Selecionada().Origem));
    }

    public void Atualizar()
    {
        var ano = Hoje().Year;
        var todas = _contexto.RepositorioCategoria.Listar();
        var porId = todas.ToDictionary(c => c.Id);
        // Total do ano em reais, somando a subcategoria também na principal.
        var totais = new Dictionary<CategoriaId, decimal>();
        foreach (var m in _contexto.LivroCaixa().Movimentos().Where(m => m.Data.Year == ano && m.Moeda == ApoioFichas.MoedaPadrao && m.Categoria is not null))
        {
            var id = m.Categoria!.Value;
            totais[id] = totais.GetValueOrDefault(id) + m.Valor;
            if (porId.TryGetValue(id, out var categoria) && categoria.PaiId is { } pai)
            {
                totais[pai] = totais.GetValueOrDefault(pai) + m.Valor;
            }
        }

        _filtro.AtualizarDados(todas.Select(c =>
        {
            var total = totais.GetValueOrDefault(c.Id);
            return new CategoriaLinha(c.Id, c.PaiId is null ? c.Nome : $"   {c.Nome}", Formatador.TextoEnum(c.Tipo),
                c.PaiId is { } pai && porId.TryGetValue(pai, out var principal) ? principal.Nome : Formatador.TextoOuTraco(null),
                c.Sistema ? "Assetly" : "Você", c.Oculta ? "Oculta" : "Em uso", c.Oculta ? "etiqueta-arquivado" : "etiqueta-ativa",
                Formatador.Valor(total, ApoioFichas.MoedaPadrao), total, c);
        })
        // Principal seguida das suas subcategorias.
        .OrderBy(l => l.Origem.Tipo).ThenBy(l => l.Origem.PaiId is { } pai && porId.TryGetValue(pai, out var p) ? p.Nome : l.Origem.Nome, StringComparer.CurrentCulture)
        .ThenBy(l => l.Origem.PaiId is null ? 0 : 1).ThenBy(l => l.Origem.Nome, StringComparer.CurrentCulture).ToList());
    }

    private CategoriaLinha Selecionada() => Selecionado<CategoriaLinha>(_tabela, "Selecione uma categoria.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Categoria", nameof(CategoriaLinha.Nome), Estrela(1.6), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Tipo", nameof(CategoriaLinha.Tipo), new DataGridLength(100), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(CategoriaLinha.Status), nameof(CategoriaLinha.StatusClasse), new DataGridLength(96)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("No ano", nameof(CategoriaLinha.NoAno), new DataGridLength(130), nameof(CategoriaLinha.NoAnoOrdenacao)));
        TabelaApoio.ConfigurarLinhas<CategoriaLinha>(_tabela, _ => "linha-informativa", aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private void Criar(Categoria? dentroDe = null)
    {
        var principal = dentroDe is { PaiId: { } pai } ? _contexto.RepositorioCategoria.Listar().FirstOrDefault(c => c.Id == pai) : dentroDe;
        var tipo = Combo(principal?.Tipo ?? TipoCategoria.Despesa);
        tipo.IsEnabled = principal is null;
        var nome = CampoTexto("Nome", null);
        var pais = new ComboBox { Style = (Style)Application.Current.Resources["ComboDialogoStyle"], HorizontalAlignment = HorizontalAlignment.Stretch };

        void PreencherPais()
        {
            var itens = _contexto.RepositorioCategoria.Listar()
                .Where(c => c.PaiId is null && c.Tipo == ValorEnum<TipoCategoria>(tipo) && !c.Oculta)
                .OrderBy(c => c.Nome, StringComparer.CurrentCulture)
                .Select(c => new ItemValor<CategoriaId?>(c.Id, c.Nome))
                .Prepend(new ItemValor<CategoriaId?>(null, "(nenhuma — é uma categoria principal)"))
                .ToList();
            pais.ItemsSource = itens;
            pais.SelectedItem = itens.FirstOrDefault(i => i.Valor == principal?.Id) ?? itens[0];
        }

        tipo.SelectionChanged += (_, _) => PreencherPais();
        PreencherPais();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Nome *", nome);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Dentro de", pais, ocupaLinhaToda: true);
        if (MostrarFormulario("Nova categoria", grade,
                () => _contexto.GerenciarCategorias().Criar(nome.Text, ValorEnum<TipoCategoria>(tipo), (pais.SelectedItem as ItemValor<CategoriaId?>)?.Valor), 560))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AbrirFicha(CategoriaLinha linha)
    {
        var categoria = linha.Origem;
        FichaDialogo.Mostrar(new Ficha(categoria.Nome, linha.Status, linha.StatusClasse, linha.NoAno, $"no ano · categoria de {linha.Tipo.ToLowerInvariant()}",
            [
                new SecaoFicha("Categoria",
                [
                    new CampoFicha("Tipo", linha.Tipo),
                    new CampoFicha("Dentro de", linha.Principal),
                    new CampoFicha("Criada por", linha.Criada)
                ])
            ]),
            new AcaoFicha("Renomear", () => Renomear(categoria)), [new AcaoFicha("Nova subcategoria", () => Criar(categoria))],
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
