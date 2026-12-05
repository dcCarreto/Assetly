using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Garantia;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed class ModuloGarantias : IModulo, IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<GarantiaLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Garantias";
    public string Descricao => "Cobertura e vencimentos";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloGarantias(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por bem, fornecedor ou suporte", "Nova garantia", () => AbrirDialogoGarantia(null));

        _filtro = new FiltroTabela<GarantiaLinha>(_tabela, l => l.Id, l => $"{l.Bem} {l.Fornecedor} {l.Tipo} {l.Suporte}",
        [
            new("Todas", _ => true),
            new("Vencidas", l => l.StatusClasse == "etiqueta-vencida", Alerta: true),
            new("Próximas", l => l.StatusClasse == "etiqueta-perto-do-vencimento"),
            new("Ativas", l => l.StatusClasse == "etiqueta-ativa")
        ]) { TextoSemRegistros = "Nenhuma garantia. Cadastre a primeira com os dados da nota fiscal ou do certificado — o Assetly avisa antes de vencer." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Garantias", "Clique numa garantia para ver a cobertura, o suporte e as ações.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);

        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogoGarantia(null),
            () => AbrirDialogoGarantia(SelecionadaAtual().Origem), () => ExcluirGarantia(SelecionadaAtual()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var garantias = _contexto.ListarGarantias().Executar();
        _contador = garantias.Count;
        _filtro.AtualizarDados(ConstruirLinhas(garantias));
    }

    private GarantiaLinha SelecionadaAtual() => Selecionado<GarantiaLinha>(_tabela, "Selecione uma garantia.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Bem", nameof(GarantiaLinha.Bem), Estrela(1.7), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(GarantiaLinha.Status), nameof(GarantiaLinha.StatusClasse), new DataGridLength(170)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Fornecedor", nameof(GarantiaLinha.Fornecedor), Estrela(1.3), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vence em", nameof(GarantiaLinha.Fim), new DataGridLength(120), nameof(GarantiaLinha.FimOrdenacao)));
        TabelaApoio.ConfigurarLinhas<GarantiaLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<GarantiaLinha> ConstruirLinhas(IReadOnlyList<Garantia> garantias)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var vencidas = garantias.Count(g => g.StatusEm(hoje) == StatusGarantia.Vencida);
        var proximas = garantias.Count(g => g.StatusEm(hoje) == StatusGarantia.PertoDoVencimento);
        var vigentes = garantias.Count(g => g.StatusEm(hoje) is StatusGarantia.Ativa or StatusGarantia.PertoDoVencimento);
        var proxima = garantias.Where(g => g.StatusEm(hoje) is StatusGarantia.Ativa or StatusGarantia.PertoDoVencimento).MinBy(g => g.Periodo.TerminaEm);
        _indicadores.Mostrar(
            new Indicador("Em vigor", vigentes.ToString(), $"de {garantias.Count} cadastrada{(garantias.Count == 1 ? "" : "s")}"),
            new Indicador("Vencem em 30 dias", proximas.ToString(), proximas == 0 ? "nenhuma" : "acione antes de vencer se algo falhar", proximas > 0 ? "StatusAviso" : null),
            new Indicador("Vencidas", vencidas.ToString(), vencidas == 0 ? "nenhuma" : "considere uma garantia estendida", vencidas > 0 ? "StatusAviso" : null),
            new Indicador("Próximo vencimento", proxima is null ? "—" : Formatador.Prazo(proxima.Periodo.TerminaEm, hoje), proxima is null ? null : nomeBem(proxima.BemId)));

        return garantias.Select(g =>
        {
            var status = g.StatusEm(hoje);
            return new GarantiaLinha(
                g.Id,
                nomeBem(g.BemId),
                Formatador.TextoEnum(g.Tipo),
                g.Fornecedor,
                Formatador.Data(g.Periodo.IniciaEm),
                Formatador.Data(g.Periodo.TerminaEm),
                Formatador.TextoEnum(status),
                Formatador.ClasseEtiqueta(status),
                ClasseLinha(status),
                Formatador.TextoOuTraco(g.ContatoSuporte),
                g);
        }).ToList();
    }

    private static string ClasseLinha(StatusGarantia status) => status switch
    {
        StatusGarantia.Ativa => "linha-ok",
        StatusGarantia.PertoDoVencimento or StatusGarantia.NaoIniciada => "linha-aviso",
        StatusGarantia.Vencida => "linha-perigo",
        _ => "linha-neutra"
    };

    private void AbrirFicha(GarantiaLinha linha)
    {
        var garantia = linha.Origem;
        FichaDialogo.Mostrar(new Ficha(linha.Bem, linha.Status, linha.StatusClasse,
            (garantia.Periodo.TerminaEm < Hoje() ? "venceu " : "vence ") + Formatador.Prazo(garantia.Periodo.TerminaEm, Hoje()),
            $"Garantia {linha.Tipo.ToLowerInvariant()}" + (garantia.Fornecedor.Length > 0 ? $" · {garantia.Fornecedor}" : string.Empty),
            [
                new SecaoFicha("Cobertura",
                [
                    new CampoFicha("Começa em", linha.Inicio),
                    new CampoFicha("Termina em", linha.Fim),
                    new CampoFicha("Tipo", linha.Tipo),
                    new CampoFicha("Fornecedor", garantia.Fornecedor)
                ]),
                new SecaoFicha("Como acionar", [new CampoFicha("Contato do suporte", garantia.ContatoSuporte)])
            ]),
            new AcaoFicha("Editar", () => AbrirDialogoGarantia(garantia)), [], [], new AcaoFicha("Excluir…", () => ExcluirGarantia(linha)));
    }

    private ContextMenu MenuContexto(GarantiaLinha linha)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogoGarantia(linha.Origem)));
        menu.Items.Add(ItemMenu("Abrir ficha", () => AbrirFicha(linha)));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => ExcluirGarantia(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao)
    {
        var item = new MenuItem { Header = texto };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirDialogoGarantia(Garantia? garantia)
    {
        var bemSelecionado = garantia is null ? null : _contexto.BuscarBem().Executar(garantia.BemId);
        var bem = ComboBens(_contexto, bemSelecionado);
        bem.IsEnabled = garantia is null;
        var tipo = Combo(garantia?.Tipo ?? TipoGarantia.Fabricante);
        var fornecedor = CampoTexto("Fornecedor", garantia?.Fornecedor ?? string.Empty);
        var iniciaEm = DataPicker(garantia?.Periodo.IniciaEm ?? Hoje());
        var terminaEm = DataPicker(garantia?.Periodo.TerminaEm ?? Hoje().AddYears(1));
        var suporte = CampoTexto("Telefone, e-mail ou site do suporte", garantia?.ContatoSuporte ?? string.Empty);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Bem *", bem);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Fornecedor", fornecedor);
        AdicionarCampo(grade, 1, 1, "Contato de suporte", suporte);
        AdicionarCampo(grade, 2, 0, "Início *", iniciaEm);
        AdicionarCampo(grade, 2, 1, "Fim *", terminaEm);

        var salvou = MostrarFormulario(garantia is null ? "Nova garantia" : "Editar garantia", grade, () =>
        {
            var inicio = DataObrigatoria(iniciaEm, "início");
            var fim = DataObrigatoria(terminaEm, "fim");
            if (garantia is null)
            {
                _contexto.RegistrarGarantia().Executar(new RegistrarGarantiaComando(
                    ExigirBemSelecionado(bem).Id, ValorEnum<TipoGarantia>(tipo), fornecedor.Text, inicio, fim, suporte.Text));
            }
            else
            {
                _contexto.EditarGarantia().Executar(new EditarGarantiaComando(garantia.Id, ValorEnum<TipoGarantia>(tipo), fornecedor.Text, inicio, fim, suporte.Text));
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void ExcluirGarantia(GarantiaLinha linha)
    {
        if (!MostrarConfirmacao("Excluir garantia",
                $"A garantia de \"{linha.Bem}\" ({linha.Tipo}, até {linha.Fim}) será excluída. {ExclusaoApoio.Aviso} Deseja continuar?",
                "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Garantia: {linha.Bem} ({linha.Tipo})", () => _contexto.ExcluirGarantia().Executar(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
