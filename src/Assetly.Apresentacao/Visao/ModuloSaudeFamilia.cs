using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record CompromissoLinha(Guid Id, string Pessoa, string Tipo, string Descricao, string Data, string Validade, string Local, string Situacao,
    string SituacaoClasse, string LinhaClasse, CompromissoSaude Origem)
{
    public DateOnly DataOrdenacao => Origem.Data;
}

/// <summary>Consultas e exames marcados, vacinas e receitas com validade de cada pessoa da família — tudo aparece na Agenda e no
/// calendário exportado.</summary>
internal sealed class ModuloSaudeFamilia : IModulo, IPagina
{
    internal const string TituloModulo = "Saúde da família";
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<CompromissoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Compromissos";
    public string Descricao => "Consultas e vacinas";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloSaudeFamilia(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Pessoa", nameof(CompromissoLinha.Pessoa), Estrela(1.1), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(CompromissoLinha.Situacao), nameof(CompromissoLinha.SituacaoClasse), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Tipo", nameof(CompromissoLinha.Tipo), new DataGridLength(100), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Descrição", nameof(CompromissoLinha.Descricao), Estrela(2)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Data", nameof(CompromissoLinha.Data), new DataGridLength(110), nameof(CompromissoLinha.DataOrdenacao)));
        TabelaApoio.ConfigurarLinhas<CompromissoLinha>(_tabela, l => l.LinhaClasse, l => Menu(l.Origem), aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por pessoa, descrição ou local", "Novo compromisso", () => AbrirFormulario(null));
        _filtro = new FiltroTabela<CompromissoLinha>(_tabela, l => l.Id, l => $"{l.Pessoa} {l.Tipo} {l.Descricao} {l.Local}",
        [
            new("Próximos", l => !l.Origem.Concluido),
            new("Vacinas", l => l.Origem.Tipo == TipoCompromissoSaude.Vacina),
            new("Receitas", l => l.Origem.Tipo == TipoCompromissoSaude.Receita),
            new("Feitos", l => l.Origem.Concluido),
            new("Todos", _ => true)
        ]) { TextoSemRegistros = "Nada marcado. Registre consultas e exames marcados, vacinas (com a data do reforço) e receitas com validade — tudo entra na Agenda." };
        _filtro.ConectarBusca(busca);
        Conteudo = TelaComTabela(TituloModulo, "Consultas, exames, vacinas e receitas da família. Clique num item para ver e marcar como feito.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null), () => AbrirFormulario(Selecionado().Origem), () => Excluir(Selecionado().Origem));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var hoje = Hoje();
        var nome = NomesBens(_contexto);
        var compromissos = _contexto.Familia().Compromissos();
        var pendentes = compromissos.Where(c => !c.Concluido).ToList();
        _contador = pendentes.Count(c => c.Data <= hoje.AddDays(7));
        var atrasados = pendentes.Count(c => c.ValidoAte is { } v ? v < hoje : c.Data < hoje);
        var vacinas = pendentes.Count(c => c.Tipo == TipoCompromissoSaude.Vacina);
        var proximo = pendentes.Where(c => c.Data >= hoje).MinBy(c => c.Data);
        _indicadores.Mostrar(
            new Indicador("Pendentes", pendentes.Count.ToString(), $"{_contador} nos próximos 7 dias ou atrasado(s)", _contador > 0 ? "StatusAviso" : null),
            new Indicador("Atrasados ou vencidos", atrasados.ToString(), atrasados == 0 ? "nada atrasado" : "consultas, vacinas ou receitas fora do prazo", atrasados > 0 ? "StatusPerigo" : null),
            new Indicador("Vacinas a tomar", vacinas.ToString(), "no calendário da família"),
            new Indicador("Próximo", proximo is null ? "—" : Formatador.Prazo(proximo.Data, hoje), proximo is null ? null : $"{proximo.Descricao} · {nome(proximo.Pessoa)}"));
        _filtro.AtualizarDados(compromissos.OrderBy(c => c.Data).Select(c =>
        {
            var vencido = !c.Concluido && (c.ValidoAte is { } v ? v < hoje : c.Data < hoje);
            var (situacao, classe, linha) = c.Concluido ? ("Feito", "etiqueta-paga", "linha-neutra")
                : vencido ? (c.Tipo == TipoCompromissoSaude.Receita ? "Vencida" : "Atrasado", "etiqueta-vencida", "linha-perigo")
                : c.Data <= hoje.AddDays(7) ? ("Em breve", "etiqueta-aviso", "linha-aviso")
                : ("Marcado", "etiqueta-informativo", "linha-ok");
            return new CompromissoLinha(c.Id, nome(c.Pessoa), Rotulo(c.Tipo), c.Descricao, Formatador.Data(c.Data), Formatador.Data(c.ValidoAte),
                Formatador.TextoOuTraco(c.Local), situacao, classe, linha, c);
        }).ToList());
    }

    private static string Rotulo(TipoCompromissoSaude tipo) => tipo switch
    {
        TipoCompromissoSaude.Consulta => "Consulta",
        TipoCompromissoSaude.Exame => "Exame",
        TipoCompromissoSaude.Vacina => "Vacina",
        TipoCompromissoSaude.Receita => "Receita",
        TipoCompromissoSaude.Retorno => "Retorno",
        _ => "Outro"
    };

    private CompromissoLinha Selecionado() => Selecionado<CompromissoLinha>(_tabela, "Selecione um compromisso.");

    private void AbrirFicha(CompromissoLinha linha)
    {
        var c = linha.Origem;
        var editar = new AcaoFicha("Editar", () => AbrirFormulario(c));
        var hoje = Hoje();
        var prazo = c.Concluido ? null
            : c.ValidoAte is { } validade ? (validade < hoje ? "venceu " : "vence ") + Formatador.Prazo(validade, hoje)
            : (c.Data < hoje ? "atrasado " : string.Empty) + Formatador.Prazo(c.Data, hoje);
        FichaDialogo.Mostrar(new Ficha(c.Descricao, linha.Situacao, linha.SituacaoClasse, prazo,
                $"{linha.Tipo} · {linha.Pessoa} · {linha.Data}",
            [
                new SecaoFicha(linha.Tipo,
                [
                    new CampoFicha("Pessoa", linha.Pessoa),
                    new CampoFicha("Data", linha.Data),
                    new CampoFicha("Válido até", linha.Validade),
                    new CampoFicha("Local ou profissional", linha.Local)
                ])
            ]),
            c.Concluido ? editar : new AcaoFicha("Marcar como feito", () => MarcarFeito(c)), c.Concluido ? [] : [editar], [],
            new AcaoFicha("Excluir…", () => Excluir(c)));
    }

    private ContextMenu Menu(CompromissoSaude c)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Editar", () => AbrirFormulario(c)));
        menu.Items.Add(ItemMenu("Marcar como feito", () => MarcarFeito(c), !c.Concluido));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => Excluir(c)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirFormulario(CompromissoSaude? atual)
    {
        var pessoas = _contexto.ListarBens().Executar().Where(b => b.Tipo == TipoBem.Pessoa).OrderBy(b => b.Nome.Valor, StringComparer.CurrentCulture)
            .Select(b => new ItemValor<BemId>(b.Id, b.Nome.Valor)).ToList();
        if (pessoas.Count == 0)
        {
            throw new InvalidOperationException("cadastre as pessoas da família primeiro (Bens › Novo bem, tipo Pessoa).");
        }

        var pessoa = ApoioFichas.ComboItens(pessoas, id => atual is not null && id == atual.Pessoa);
        var tipo = ApoioFichas.ComboItens(Enum.GetValues<TipoCompromissoSaude>().Select(t => new ItemValor<TipoCompromissoSaude>(t, Rotulo(t))).ToList(),
            t => t == (atual?.Tipo ?? TipoCompromissoSaude.Consulta));
        var descricao = CampoTexto("Ex.: dermatologista; reforço da antitetânica; receita do remédio X", atual?.Descricao);
        var data = DataPicker(atual?.Data ?? Hoje());
        var validade = DataPicker(atual?.ValidoAte);
        validade.ToolTip = "Receitas: a de remédio controlado vale 30 dias; a comum, em geral, 6 meses. Vacinas: a data do próximo reforço.";
        var local = CampoTexto("Clínica, médico, posto de saúde", atual?.Local);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Pessoa *", pessoa);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Descrição *", descricao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Data *", data);
        AdicionarCampo(grade, 2, 1, "Válido até / próximo reforço", validade);
        AdicionarCampo(grade, 3, 0, "Local ou profissional", local, ocupaLinhaToda: true);
        if (MostrarFormulario(atual is null ? "Novo compromisso de saúde" : "Editar compromisso", grade, () =>
                _contexto.Familia().SalvarCompromisso(new CompromissoSaude(atual?.Id ?? Guid.Empty, ApoioFichas.ValorItem<BemId>(pessoa, "escolha a pessoa"),
                    ApoioFichas.ValorItem<TipoCompromissoSaude>(tipo, "escolha o tipo"), descricao.Text, DataObrigatoria(data, "data"), ValorData(validade), local.Text,
                    atual?.Concluido ?? false)), 600))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void MarcarFeito(CompromissoSaude c)
    {
        _contexto.Familia().SalvarCompromisso(c with { Concluido = true });
        _contexto.NotificarAlteracao();
    }

    private void Excluir(CompromissoSaude c)
    {
        if (MostrarConfirmacao("Excluir compromisso", $"\"{c.Descricao}\" será excluído. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            ExclusaoApoio.Excluir(_contexto, $"Saúde: {c.Descricao}", () => _contexto.Familia().ExcluirCompromisso(c.Id));
            _contexto.NotificarAlteracao();
        }
    }
}
