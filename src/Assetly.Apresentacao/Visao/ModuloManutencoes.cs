using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Manutencao;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed class ModuloManutencoes : IModulo, IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<ManutencaoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Manutenções";
    public string Descricao => "Agenda e custos";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloManutencoes(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por bem, tipo ou descrição", "Nova manutenção", () => AbrirDialogoManutencao(null));

        _filtro = new FiltroTabela<ManutencaoLinha>(_tabela, l => l.Id, l => $"{l.Bem} {l.Tipo} {l.Descricao}",
        [
            new("Todas", _ => true),
            new("Atrasadas", l => l.StatusClasse == "etiqueta-atrasada", Alerta: true),
            new("Agendadas", l => l.StatusClasse == "etiqueta-agendada"),
            new("Concluídas", l => l.StatusClasse == "etiqueta-concluida"),
            new("Canceladas", l => l.StatusClasse == "etiqueta-cancelada")
        ]) { TextoSemRegistros = "Nenhuma manutenção. Agende revisões, limpezas e inspeções para ser avisado antes do prazo." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Manutenções", "Clique numa manutenção para concluir, anexar o comprovante ou editar.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);

        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogoManutencao(null),
            () => AbrirDialogoManutencao(SelecionadaAtual().Origem), () => ExcluirManutencao(SelecionadaAtual()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var manutencoes = _contexto.ListarManutencoes().Executar();
        _contador = manutencoes.Count;
        _filtro.AtualizarDados(ConstruirLinhas(manutencoes));
    }

    private ManutencaoLinha SelecionadaAtual() => Selecionado<ManutencaoLinha>(_tabela, "Selecione uma manutenção.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Bem", Estrela(1), comIcone: false, nome: nameof(ManutencaoLinha.Bem)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(ManutencaoLinha.Status), nameof(ManutencaoLinha.StatusClasse), new DataGridLength(130)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Custo", nameof(ManutencaoLinha.Custo), new DataGridLength(120), nameof(ManutencaoLinha.CustoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Agendada", nameof(ManutencaoLinha.Agendada), new DataGridLength(110), nameof(ManutencaoLinha.AgendadaOrdenacao)));
        TabelaApoio.ConfigurarLinhas<ManutencaoLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<ManutencaoLinha> ConstruirLinhas(IReadOnlyList<Manutencao> manutencoes)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var atrasadas = manutencoes.Count(m => m.StatusEm(hoje) == StatusManutencao.Atrasada);
        var agendadas = manutencoes.Count(m => m.StatusEm(hoje) == StatusManutencao.Agendada);
        var concluidasNoAno = manutencoes.Where(m => m.ConcluidaEm?.Year == hoje.Year).ToList();
        _indicadores.Mostrar(
            new Indicador("Agendadas", agendadas.ToString(), agendadas == 0 ? "nenhuma pela frente" : "dentro do prazo"),
            new Indicador("Atrasadas", atrasadas.ToString(), atrasadas == 0 ? "nenhuma" : "manutenção atrasada encurta a vida do bem", atrasadas > 0 ? "StatusPerigo" : null),
            new Indicador($"Gasto em {hoje.Year}", Formatador.Total(concluidasNoAno.Select(m => m.Custo)), $"{concluidasNoAno.Count} concluída{(concluidasNoAno.Count == 1 ? "" : "s")} no ano"),
            new Indicador("Custo acumulado", Formatador.Total(manutencoes.Select(m => m.Custo)), "todas as manutenções registradas"));

        var comComprovante = ComprovanteApoio.ComComprovante(_contexto, TipoVinculoDocumento.Manutencao);
        return manutencoes.Select(m =>
        {
            var status = m.StatusEm(hoje);
            return new ManutencaoLinha(
                m.Id,
                nomeBem(m.BemId),
                Formatador.TextoEnum(m.Tipo),
                comComprovante.Contains(m.Id.Valor) ? m.Descricao + ComprovanteApoio.Marca : m.Descricao,
                Formatador.Data(m.AgendadaPara),
                Formatador.Data(m.ConcluidaEm),
                Formatador.Dinheiro(m.Custo),
                Formatador.TextoEnum(status),
                Formatador.ClasseEtiqueta(status),
                ClasseLinha(status),
                m);
        }).ToList();
    }

    private static string ClasseLinha(StatusManutencao status) => status switch
    {
        StatusManutencao.Concluida => "linha-ok",
        StatusManutencao.Agendada => "linha-informativa",
        StatusManutencao.Atrasada => "linha-perigo",
        StatusManutencao.Cancelada => "linha-arquivada",
        _ => "linha-neutra"
    };

    private static bool EstaAberta(Manutencao manutencao) =>
        manutencao.Status is not (StatusManutencao.Concluida or StatusManutencao.Cancelada);

    private void AbrirFicha(ManutencaoLinha linha)
    {
        var manutencao = linha.Origem;
        var aberta = EstaAberta(manutencao);
        var editar = new AcaoFicha("Editar", () => AbrirDialogoManutencao(manutencao));
        FichaDialogo.Mostrar(new Ficha(linha.Bem, linha.Status, linha.StatusClasse,
            manutencao.Custo is not null ? Formatador.Dinheiro(manutencao.Custo) : aberta ? (manutencao.AgendadaPara < Hoje() ? "atrasada " : "agendada ") + Formatador.Prazo(manutencao.AgendadaPara, Hoje()) : null,
            $"{manutencao.Descricao} · {linha.Tipo.ToLowerInvariant()}",
            [
                new SecaoFicha("Agenda",
                [
                    new CampoFicha("Agendada para", linha.Agendada),
                    new CampoFicha("Concluída em", linha.Concluida),
                    new CampoFicha("Repete", manutencao.RepetirACadaMeses is { } meses ? $"a cada {meses} {(meses == 1 ? "mês" : "meses")}" : null),
                    new CampoFicha("Custo", linha.Custo)
                ])
            ]),
            aberta ? new AcaoFicha("Concluir", () => ConcluirManutencao(manutencao)) : editar, aberta ? [editar] : [],
            [
                new AcaoFicha("Anexar comprovante…", () => AnexarComprovante(manutencao)),
                new AcaoFicha("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, Vinculo(manutencao))),
                new AcaoFicha("", null),
                new AcaoFicha("Cancelar manutenção", () => CancelarManutencao(manutencao), aberta)
            ], new AcaoFicha("Excluir…", () => ExcluirManutencao(linha)));
    }

    private ContextMenu MenuContexto(ManutencaoLinha linha)
    {
        var aberta = EstaAberta(linha.Origem);
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogoManutencao(linha.Origem)));
        menu.Items.Add(ItemMenu("Abrir ficha", () => AbrirFicha(linha)));
        menu.Items.Add(ItemMenu("Concluir", () => ConcluirManutencao(linha.Origem), aberta));
        menu.Items.Add(ItemMenu("Anexar comprovante…", () => AnexarComprovante(linha.Origem)));
        menu.Items.Add(ItemMenu("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, Vinculo(linha.Origem))));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Cancelar", () => CancelarManutencao(linha.Origem), aberta));
        menu.Items.Add(ItemMenu("Excluir…", () => ExcluirManutencao(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirDialogoManutencao(Manutencao? manutencao)
    {
        var bemSelecionado = manutencao is null ? null : _contexto.BuscarBem().Executar(manutencao.BemId);
        var bem = ComboBens(_contexto, bemSelecionado);
        bem.IsEnabled = manutencao is null;
        var tipo = Combo(manutencao?.Tipo ?? TipoManutencao.Preventiva);
        var descricao = CampoTexto("Descrição", manutencao?.Descricao ?? string.Empty);
        var data = DataPicker(manutencao?.AgendadaPara ?? Hoje());
        // Manutenção encerrada (concluída/cancelada): descrição e tipo podem ser corrigidos, a data não.
        data.IsEnabled = manutencao is null || EstaAberta(manutencao);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Bem *", bem);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Descrição *", descricao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Agendada para *", data);
        var repetir = CampoTexto("Vazio = não repete", TextoInteiro(manutencao?.RepetirACadaMeses), Entrada.Inteiro);
        repetir.ToolTip = "Troca de óleo, filtro, dedetização, limpeza do ar-condicionado: ao concluir, a próxima é agendada sozinha.";
        AdicionarCampo(grade, 2, 1, "Repetir a cada (meses)", repetir);

        var salvou = MostrarFormulario(manutencao is null ? "Nova manutenção" : "Editar manutenção", grade, () =>
        {
            var agendadaPara = DataObrigatoria(data, "agendamento");
            var meses = InteiroOpcional(repetir.Text, "repetir a cada");
            if (meses is < 1 or > Manutencao.MaximoMesesRecorrencia)
            {
                // Antes de gravar: senão a manutenção nova fica salva e salvar de novo cria outra.
                throw new ArgumentException($"a repetição deve ser de 1 a {Manutencao.MaximoMesesRecorrencia} meses.");
            }

            if (manutencao is null)
            {
                var nova = _contexto.AgendarManutencao().Executar(new AgendarManutencaoComando(ExigirBemSelecionado(bem).Id, ValorEnum<TipoManutencao>(tipo), descricao.Text, agendadaPara));
                _contexto.DefinirRecorrenciaManutencao().Executar(nova.Id, meses);
            }
            else
            {
                _contexto.EditarManutencao().Executar(new EditarManutencaoComando(manutencao.Id, ValorEnum<TipoManutencao>(tipo), descricao.Text, agendadaPara));
                _contexto.DefinirRecorrenciaManutencao().Executar(manutencao.Id, meses);
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void ConcluirManutencao(Manutencao manutencao)
    {
        if (!EstaAberta(manutencao))
        {
            throw new InvalidOperationException("esta manutenção já está encerrada (concluída ou cancelada).");
        }

        var concluidaEm = DataPicker(Hoje());
        var custo = CampoTexto("Custo (ex.: 150,00)", string.Empty, Entrada.Dinheiro);
        var moeda = ComboMoeda("BRL");
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Concluída em *", concluidaEm);
        AdicionarCampo(grade, 0, 1, "Custo", custo);
        AdicionarCampo(grade, 1, 0, "Moeda", moeda);

        if (MostrarFormulario("Concluir manutenção", grade, () => _contexto.ConcluirManutencao().Executar(new ConcluirManutencaoComando(
                manutencao.Id, DataObrigatoria(concluidaEm, "conclusão"), DecimalOpcional(custo.Text), MoedaEscolhida(moeda)))))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void CancelarManutencao(Manutencao manutencao)
    {
        if (!EstaAberta(manutencao))
        {
            throw new InvalidOperationException("esta manutenção já está encerrada (concluída ou cancelada).");
        }

        if (!MostrarConfirmacao("Cancelar manutenção", "A manutenção selecionada será marcada como cancelada (o registro é mantido no histórico). Deseja continuar?", "Cancelar manutenção"))
        {
            return;
        }

        _contexto.CancelarManutencao().Executar(manutencao.Id);
        _contexto.NotificarAlteracao();
    }

    private static VinculoDocumento Vinculo(Manutencao manutencao) => new(TipoVinculoDocumento.Manutencao, manutencao.Id.Valor);

    private void AnexarComprovante(Manutencao manutencao) =>
        ComprovanteApoio.Anexar(_contexto, manutencao.BemId, Vinculo(manutencao), manutencao.Descricao);

    private void ExcluirManutencao(ManutencaoLinha linha)
    {
        if (!MostrarConfirmacao("Excluir manutenção",
                $"A manutenção \"{linha.Descricao}\" de \"{linha.Bem}\" será excluída ({ExclusaoApoio.Aviso}). Para manter o histórico, prefira Cancelar. Deseja continuar?",
                "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Manutenção: {linha.Descricao} ({linha.Bem})", () => _contexto.ExcluirManutencao().Executar(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
