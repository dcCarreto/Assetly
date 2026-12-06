using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Saude;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed class ModuloSaude : IModulo, IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<SaudeLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Convênios";
    public string Descricao => "Planos de saúde";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloSaude(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por titular, fornecedor ou contato", "Novo convênio", () => AbrirDialogoSaude(null));

        _filtro = new FiltroTabela<SaudeLinha>(_tabela, l => l.Id, l => $"{l.Bem} {l.Fornecedor} {l.Tipo} {l.Contato}",
        [
            new("Todos", _ => true),
            new("Vencidos", l => l.StatusClasse == "etiqueta-vencida", Alerta: true),
            new("Próximos", l => l.StatusClasse == "etiqueta-perto-do-vencimento"),
            new("Ativos", l => l.StatusClasse == "etiqueta-ativa"),
            new("Cancelados", l => l.StatusClasse == "etiqueta-cancelada")
        ]) { TextoSemRegistros = "Nenhum convênio. Cadastre planos de saúde e odontológicos para ser avisado do vencimento." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Convênios", "Planos de saúde e odontológicos. Clique num convênio para ver cobertura e contato.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);

        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogoSaude(null),
            () => AbrirDialogoSaude(SelecionadoAtual().Origem), () => ExcluirSaude(SelecionadoAtual()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var registros = _contexto.ListarSaude().Executar();
        _contador = registros.Count;
        _filtro.AtualizarDados(ConstruirLinhas(registros));
    }

    private SaudeLinha SelecionadoAtual() => Selecionado<SaudeLinha>(_tabela, "Selecione um convênio.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Convênio", Estrela(1), comIcone: false, nome: nameof(SaudeLinha.Fornecedor)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(SaudeLinha.Status), nameof(SaudeLinha.StatusClasse), new DataGridLength(170)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Mensalidade", nameof(SaudeLinha.Mensalidade), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vence em", nameof(SaudeLinha.Fim), new DataGridLength(110), nameof(SaudeLinha.FimOrdenacao)));
        TabelaApoio.ConfigurarLinhas<SaudeLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<SaudeLinha> ConstruirLinhas(IReadOnlyList<Saude> registros)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var vencidos = registros.Count(s => s.StatusEm(hoje) == StatusSaude.Vencida);
        var proximos = registros.Count(s => s.StatusEm(hoje) == StatusSaude.PertoDoVencimento);
        var vigentes = registros.Count(s => s.StatusEm(hoje) is StatusSaude.Ativa or StatusSaude.PertoDoVencimento);
        var mensalidades = registros.Where(s => s.StatusEm(hoje) is StatusSaude.Ativa or StatusSaude.PertoDoVencimento).Select(s => s.Plano.Mensalidade).ToList();
        _indicadores.Mostrar(
            new Indicador("Vigentes", vigentes.ToString(), $"de {registros.Count} cadastrado(s)"),
            new Indicador("Vencem em 30 dias", proximos.ToString(), proximos == 0 ? "nenhum" : "renove para não ficar sem cobertura", proximos > 0 ? "StatusAviso" : null),
            new Indicador("Vencidos", vencidos.ToString(), vencidos == 0 ? "nenhum" : "sem cobertura", vencidos > 0 ? "StatusPerigo" : null),
            new Indicador("Mensalidades", mensalidades.Any(m => m is not null) ? Formatador.Total(mensalidades) : "—",
                mensalidades.Any(m => m is not null) ? "por mês, dos vigentes" : "nenhuma cadastrada nos planos", Dica: "Mensalidade de plano de saúde é dedutível no IRPF (declaração completa)."));

        return registros.Select(s =>
        {
            var status = s.StatusEm(hoje);
            return new SaudeLinha(
                s.Id,
                nomeBem(s.BemId),
                Formatador.TextoEnum(s.Tipo),
                s.Fornecedor,
                Formatador.Data(s.Periodo.IniciaEm),
                Formatador.Data(s.Periodo.TerminaEm),
                Formatador.TextoEnum(status),
                Formatador.ClasseEtiqueta(status),
                ClasseLinha(status),
                Formatador.TextoOuTraco(s.Contato),
                s);
        }).ToList();
    }

    private static string ClasseLinha(StatusSaude status) => status switch
    {
        StatusSaude.Ativa => "linha-ok",
        StatusSaude.PertoDoVencimento or StatusSaude.NaoIniciada => "linha-aviso",
        StatusSaude.Vencida => "linha-perigo",
        StatusSaude.Cancelada => "linha-arquivada",
        _ => "linha-neutra"
    };

    private static bool Cancelado(Saude saude) => saude.DataCancelamento.HasValue;

    private void AbrirFicha(SaudeLinha linha)
    {
        var saude = linha.Origem;
        var cancelado = Cancelado(saude);
        var hoje = ContextoApoio.Hoje();
        // Como Veículos: a ficha abre com a seção Prazos (o fim da cobertura, com Renovar quando já venceu).
        var fim = saude.Periodo.TerminaEm;
        var prazos = cancelado ? [] : new[]
        {
            new PrazoFicha("Fim da cobertura", fim < hoje ? $"venceu em {fim:dd/MM} · {Formatador.Prazo(fim, hoje)}" : $"{Formatador.Data(fim)} · {Formatador.Prazo(fim, hoje)}",
                fim < hoje ? "StatusVencido" : fim.DayNumber - hoje.DayNumber <= Dominio.Compartilhado.Antecedencias.Atual.Convenios ? "StatusEmBreve" : "StatusInfo",
                null, fim < hoje ? new AcaoFicha("Renovar…", () => AbrirDialogoSaude(saude)) : null)
        };
        FichaDialogo.Mostrar(new Ficha(saude.Fornecedor.Length > 0 ? saude.Fornecedor : linha.Tipo, linha.Status, linha.StatusClasse,
                linha.Mensalidade == "—" ? null : $"{linha.Mensalidade}/mês", $"{linha.Tipo} · {linha.Bem}",
            [
                new SecaoFicha("Cobertura",
                [
                    new CampoFicha("Começa em", linha.Inicio),
                    new CampoFicha("Termina em", linha.Fim),
                    new CampoFicha("Mensalidade", linha.Mensalidade),
                    new CampoFicha("Cancelado em", cancelado ? Formatador.Data(saude.DataCancelamento) : null)
                ]),
                new SecaoFicha("Contato", [new CampoFicha("Telefone, site ou e-mail", saude.Contato)])
            ])
            {
                Icone = "heart-pulse",
                Prazos = prazos
            },
            cancelado ? null : new AcaoFicha("Editar", () => AbrirDialogoSaude(saude)), [],
            [new AcaoFicha("Cancelar convênio", () => CancelarSaude(saude), !cancelado)], new AcaoFicha("Excluir…", () => ExcluirSaude(linha)));
    }

    private ContextMenu MenuContexto(SaudeLinha linha)
    {
        var cancelado = Cancelado(linha.Origem);
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogoSaude(linha.Origem), !cancelado));
        menu.Items.Add(ItemMenu("Abrir ficha", () => AbrirFicha(linha)));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Cancelar", () => CancelarSaude(linha.Origem), !cancelado));
        menu.Items.Add(ItemMenu("Excluir…", () => ExcluirSaude(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirDialogoSaude(Saude? saude)
    {
        if (saude is not null && Cancelado(saude))
        {
            throw new InvalidOperationException("convênio cancelado não pode ser editado. Cadastre um novo convênio se a cobertura foi retomada.");
        }

        var bemSelecionado = saude is null ? null : _contexto.BuscarBem().Executar(saude.BemId);
        var bem = ComboBens(_contexto, bemSelecionado);
        bem.IsEnabled = saude is null;
        var tipo = Combo(saude?.Tipo ?? TipoSaude.Convenio);
        var fornecedor = CampoTexto("Operadora ou fornecedor", saude?.Fornecedor ?? string.Empty);
        var contato = CampoTexto("Telefones de atendimento e emergência", saude?.Contato ?? string.Empty);
        var iniciaEm = DataPicker(saude?.Periodo.IniciaEm ?? Hoje());
        var terminaEm = DataPicker(saude?.Periodo.TerminaEm ?? Hoje().AddYears(1));
        var plano = saude?.Plano ?? Dominio.Saude.PlanoConvenio.Vazio;
        var mensalidade = CampoTexto("Vazio = não lançar mensalidades", TextoValor(plano.Mensalidade?.Valor), Entrada.Dinheiro);
        mensalidade.ToolTip = "Cada mensalidade vencida vira um gasto de saúde do tipo plano de saúde (dedutível no IR) e entra nas Finanças.";
        var dia = CampoTexto("1 a 31", TextoInteiro(plano.Mensalidade is null ? null : plano.DiaVencimento), Entrada.Dia);
        var desde = DataPicker(plano.Desde ?? new DateOnly(Hoje().Year, Hoje().Month, 1));
        desde.ToolTip = "Primeiro mês a lançar (pode ser no passado, para o IR do ano). Depois do primeiro lançamento, mudar aqui não refaz os meses.";
        var cnpj = CampoTexto("CNPJ da operadora (a Receita pede)", plano.CnpjOperadora.Length == 0 ? string.Empty : Dominio.Compartilhado.CpfCnpj.Formatar(plano.CnpjOperadora), Entrada.CpfCnpj);
        var beneficiarios = CampoTexto("Quem está coberto (titular e dependentes)", plano.Beneficiarios);
        var carencias = CampoTexto("Ex.: parto até 03/2027; cirurgias até 09/2026", plano.Carencias);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Titular *", bem);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Fornecedor", fornecedor);
        AdicionarCampo(grade, 1, 1, "Contato", contato);
        AdicionarCampo(grade, 2, 0, "Início da vigência *", iniciaEm);
        AdicionarCampo(grade, 2, 1, "Fim da vigência *", terminaEm);
        AdicionarSecao(grade, 3, "Mensalidade e cobertura");
        AdicionarCampo(grade, 4, 0, "Mensalidade (R$)", mensalidade);
        AdicionarCampo(grade, 4, 1, "Dia do vencimento", dia);
        AdicionarCampo(grade, 5, 0, "Lançar a partir de", desde);
        AdicionarCampo(grade, 5, 1, "CNPJ da operadora", ServicosOnlineApoio.CampoCnpj(_contexto, cnpj, fornecedor));
        AdicionarCampo(grade, 6, 0, "Beneficiários", beneficiarios, ocupaLinhaToda: true);
        AdicionarCampo(grade, 7, 0, "Carências", carencias, ocupaLinhaToda: true);

        var salvou = MostrarFormulario(saude is null ? "Novo convênio" : "Editar convênio", grade, () =>
        {
            var inicio = DataObrigatoria(iniciaEm, "início");
            var fim = DataObrigatoria(terminaEm, "fim");
            var valorMensal = DecimalOpcional(mensalidade.Text);
            var novoPlano = new Dominio.Saude.PlanoConvenio(valorMensal is null ? null : Dominio.Compartilhado.Dinheiro.De(valorMensal.Value, "BRL"),
                InteiroOpcional(dia.Text, "dia do vencimento") ?? 10, ValorData(desde), beneficiarios.Text, carencias.Text, cnpj.Text);
            var salvo = saude is null
                ? _contexto.RegistrarSaude().Executar(new RegistrarSaudeComando(
                    ExigirBemSelecionado(bem).Id, ValorEnum<TipoSaude>(tipo), fornecedor.Text, inicio, fim, contato.Text))
                : _contexto.EditarSaude().Executar(new EditarSaudeComando(saude.Id, ValorEnum<TipoSaude>(tipo), fornecedor.Text, inicio, fim, contato.Text));
            if (novoPlano != salvo.Plano)
            {
                _contexto.DefinirPlanoConvenio().Executar(salvo.Id, novoPlano);
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void CancelarSaude(Saude saude)
    {
        if (Cancelado(saude))
        {
            throw new InvalidOperationException("este convênio já está cancelado.");
        }

        if (!MostrarConfirmacao("Cancelar convênio", "O convênio será marcado como cancelado hoje. Cancelamento é definitivo (o registro fica no histórico). Deseja continuar?", "Cancelar convênio"))
        {
            return;
        }

        _contexto.CancelarSaude().Executar(saude.Id, Hoje());
        _contexto.NotificarAlteracao();
    }

    private void ExcluirSaude(SaudeLinha linha)
    {
        if (!MostrarConfirmacao("Excluir convênio",
                $"O convênio \"{Formatador.TextoOuTraco(linha.Fornecedor)}\" de \"{linha.Bem}\" será excluído. {ExclusaoApoio.Aviso} Deseja continuar?",
                "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Convênio: {Formatador.TextoOuTraco(linha.Fornecedor)} ({linha.Bem})", () => _contexto.ExcluirSaude().Executar(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
