using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Saude;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed class ModuloGastosSaude : IModulo, IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<GastoSaudeLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Gastos";
    public string Descricao => "Farmácia e despesas";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloGastosSaude(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();

        var (criacao, busca) = CabecalhoBuscaCriacao("Buscar por titular, tipo, descrição ou prestador", "Novo gasto", () => AbrirDialogoGastoSaude(null));
        var direita = UiApoio.Linha(10, BotaoSecundario("Relatório para o IR…", () => RelatorioIrpfApoio.Gerar(_contexto)), criacao);

        _filtro = new FiltroTabela<GastoSaudeLinha>(_tabela, l => l.Id, l => $"{l.Bem} {l.Tipo} {l.Descricao} {l.Origem.Prestador} {l.Origem.DocumentoPrestador}",
        [
            new("Todos", _ => true),
            new("Este ano", l => l.Origem.Data.Year == Hoje().Year),
            new("Farmácia", l => l.Origem.Tipo == TipoGastoSaude.Farmacia),
            new("Consultas", l => l.Origem.Tipo == TipoGastoSaude.Consulta),
            new("Exames", l => l.Origem.Tipo == TipoGastoSaude.Exame),
            new("Procedimentos", l => l.Origem.Tipo == TipoGastoSaude.Procedimento),
            new("Plano de saúde", l => l.Origem.Tipo == TipoGastoSaude.PlanoDeSaude),
            new("Reembolso aguardando", l => l.Origem.Reembolso == SituacaoReembolso.Aguardando)
        ]) { TextoSemRegistros = "Nenhum gasto de saúde. Registre consultas e exames com o CPF/CNPJ do prestador — eles entram no relatório para o Imposto de Renda." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Gastos de saúde", "Farmácia, consultas, exames e plano. Clique num gasto para ver prestador, reembolso e recibo.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);

        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogoGastoSaude(null),
            () => AbrirDialogoGastoSaude(SelecionadoAtual().Origem), () => ExcluirGasto(SelecionadoAtual()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var gastos = _contexto.ListarGastosSaude().Executar();
        _contador = gastos.Count;
        _filtro.AtualizarDados(ConstruirLinhas(gastos));
    }

    private GastoSaudeLinha SelecionadoAtual() => Selecionado<GastoSaudeLinha>(_tabela, "Selecione um gasto.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Gasto", Estrela(1), comIcone: false, nome: nameof(GastoSaudeLinha.Descricao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Valor", nameof(GastoSaudeLinha.Valor), new DataGridLength(132), nameof(GastoSaudeLinha.ValorOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Data", nameof(GastoSaudeLinha.Data), new DataGridLength(110), nameof(GastoSaudeLinha.DataOrdenacao)));
        TabelaApoio.ConfigurarLinhas<GastoSaudeLinha>(_tabela, _ => "linha-neutra", MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<GastoSaudeLinha> ConstruirLinhas(IReadOnlyList<GastoSaude> gastos)
    {
        var nomeBem = NomesBens(_contexto);
        var comRecibo = ComprovanteApoio.ComComprovante(_contexto, Dominio.Documento.TipoVinculoDocumento.GastoSaude);
        var anoAtual = Hoje().Year;
        var doAno = gastos.Where(g => g.Data.Year == anoAtual).ToList();
        var emReais = doAno.Where(g => g.Valor.CodigoMoeda == "BRL").ToList();
        var dedutivel = emReais.Sum(g => g.ValorDedutivel);
        var reembolsado = emReais.Sum(g => g.ValorReembolsado ?? 0);
        var meses = Math.Max(1, Hoje().Month);
        _indicadores.Mostrar(
            new Indicador($"Gasto em {anoAtual}", Formatador.Total(doAno.Select(g => (Dominio.Compartilhado.Dinheiro?)g.Valor)), $"{doAno.Count} gasto(s) · média {Formatador.Reais(emReais.Sum(g => g.Valor.Valor) / meses)}/mês"),
            new Indicador("Dedutível no IRPF", Formatador.Valor(dedutivel, "BRL"), "consultas, exames, procedimentos e plano",
                Dica: "Despesas médicas não têm limite de dedução na declaração completa; guarde o recibo com CPF/CNPJ do prestador. Remédios de farmácia não entram. O reembolso é descontado."),
            new Indicador("Reembolsado", Formatador.Valor(reembolsado, "BRL"), "devolvido pelo convênio"));

        return gastos.Select(g => new GastoSaudeLinha(
            g.Id,
            nomeBem(g.BemId),
            Formatador.TextoEnum(g.Tipo),
            g.Descricao + (comRecibo.Contains(g.Id.Valor) ? ComprovanteApoio.Marca : string.Empty),
            Formatador.Data(g.Data),
            Formatador.Dinheiro(g.Valor),
            g)).ToList();
    }

    private void AbrirFicha(GastoSaudeLinha linha)
    {
        var gasto = linha.Origem;
        FichaDialogo.Mostrar(new Ficha(gasto.Descricao, null, null, linha.Valor, $"{linha.Tipo} · {linha.Bem} · {linha.Data}",
            [
                new SecaoFicha("Gasto",
                [
                    new CampoFicha("Pessoa", linha.Bem),
                    new CampoFicha("Tipo", linha.Tipo),
                    new CampoFicha("Data", linha.Data),
                    new CampoFicha("Prestador", gasto.Prestador),
                    new CampoFicha("CPF ou CNPJ do prestador", gasto.DocumentoPrestador)
                ]),
                new SecaoFicha("Reembolso",
                [
                    new CampoFicha("Situação", linha.Reembolso),
                    new CampoFicha("Pedido em", gasto.ReembolsoPedidoEm is null ? null : Formatador.Data(gasto.ReembolsoPedidoEm)),
                    new CampoFicha("Valor reembolsado", gasto.ValorReembolsado is { } valor ? Formatador.Valor(valor, gasto.Valor.CodigoMoeda) : null)
                ])
            ]),
            new AcaoFicha("Editar", () => AbrirDialogoGastoSaude(gasto)), [],
            [
                new AcaoFicha("Anexar recibo…", () => AnexarRecibo(gasto)),
                new AcaoFicha("Ver recibo", () => ComprovanteApoio.Abrir(_contexto, Vinculo(gasto)))
            ], new AcaoFicha("Excluir…", () => ExcluirGasto(linha)));
    }

    private ContextMenu MenuContexto(GastoSaudeLinha linha)
    {
        var menu = new ContextMenu();
        var anexar = new MenuItem { Header = "Anexar recibo…" };
        anexar.Click += (_, _) => ExecutarComTratamento(() => AnexarRecibo(linha.Origem));
        var editar = new MenuItem { Header = "Editar" };
        editar.Click += (_, _) => ExecutarComTratamento(() => AbrirDialogoGastoSaude(linha.Origem));
        var excluir = new MenuItem { Header = "Excluir…" };
        excluir.Click += (_, _) => ExecutarComTratamento(() => ExcluirGasto(linha));
        menu.Items.Add(editar);
        menu.Items.Add(anexar);
        menu.Items.Add(new Separator());
        menu.Items.Add(excluir);
        return menu;
    }

    private void AbrirDialogoGastoSaude(GastoSaude? gasto)
    {
        var bemSelecionado = gasto is null ? null : _contexto.BuscarBem().Executar(gasto.BemId);
        var bem = ComboBens(_contexto, bemSelecionado);
        bem.IsEnabled = gasto is null;
        var tipo = Combo(gasto?.Tipo ?? TipoGastoSaude.Farmacia);
        var descricao = CampoTexto("Descrição", gasto?.Descricao ?? string.Empty);
        var data = DataPicker(gasto?.Data ?? Hoje());
        var valor = CampoTexto("Valor (ex.: 89,90)", TextoValor(gasto?.Valor.Valor), Entrada.Dinheiro);
        var moeda = ComboMoeda(gasto?.Valor.CodigoMoeda);
        var prestador = CampoTexto("Médico, clínica, laboratório...", gasto?.Prestador ?? string.Empty);
        var documentoPrestador = CampoTexto("CPF ou CNPJ de quem recebeu (está no recibo ou na nota)",
            gasto is null || gasto.DocumentoPrestador.Length == 0 ? string.Empty : Dominio.Compartilhado.CpfCnpj.Formatar(gasto.DocumentoPrestador), Entrada.CpfCnpj);
        var reembolsoPedido = DataPicker(gasto?.ReembolsoPedidoEm);
        reembolsoPedido.ToolTip = "Quando o reembolso foi pedido ao plano (vazio = não foi pedido).";
        var reembolsado = CampoTexto("Vazio = sem resposta · 0 = negado", TextoValor(gasto?.ValorReembolsado), Entrada.Dinheiro);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Titular *", bem);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Descrição *", descricao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Data *", data);
        AdicionarCampo(grade, 2, 1, "Valor *", valor);
        AdicionarCampo(grade, 3, 0, "Moeda *", moeda);
        AdicionarSecao(grade, 4, "Para o Imposto de Renda (consultas, exames, procedimentos e plano de saúde)");
        AdicionarCampo(grade, 5, 0, "Prestador", prestador);
        AdicionarCampo(grade, 5, 1, "CPF/CNPJ do prestador", ServicosOnlineApoio.CampoCnpj(_contexto, documentoPrestador, prestador));
        AdicionarSecao(grade, 6, "Reembolso do plano (o que voltar não pode ser deduzido)");
        AdicionarCampo(grade, 7, 0, "Pedido em", reembolsoPedido);
        AdicionarCampo(grade, 7, 1, "Valor reembolsado", reembolsado);

        var salvou = MostrarFormulario(gasto is null ? "Novo gasto" : "Editar gasto", grade, () =>
        {
            var dataValor = DataObrigatoria(data, "do gasto");
            var valorDecimal = DecimalOpcional(valor.Text) ?? throw new ArgumentException("valor do gasto é obrigatório");
            var codigoMoeda = MoedaEscolhida(moeda);
            var valorReembolsado = DecimalOpcional(reembolsado.Text);
            if (valorReembolsado is < 0 || valorReembolsado > valorDecimal)
            {
                // Antes de gravar: senão o gasto novo fica salvo e salvar de novo cria outro.
                throw new ArgumentException("o reembolso deve ficar entre zero e o valor pago.");
            }

            GastoSaude salvo;
            if (gasto is null)
            {
                salvo = _contexto.RegistrarGastoSaude().Executar(new RegistrarGastoSaudeComando(
                    ExigirBemSelecionado(bem).Id, ValorEnum<TipoGastoSaude>(tipo), descricao.Text, dataValor, valorDecimal, codigoMoeda,
                    prestador.Text, documentoPrestador.Text));
            }
            else
            {
                salvo = _contexto.EditarGastoSaude().Executar(new EditarGastoSaudeComando(
                    gasto.Id, ValorEnum<TipoGastoSaude>(tipo), descricao.Text, dataValor, valorDecimal, codigoMoeda,
                    prestador.Text, documentoPrestador.Text));
            }

            var pedido = ValorData(reembolsoPedido);
            if (pedido != salvo.ReembolsoPedidoEm || valorReembolsado != salvo.ValorReembolsado)
            {
                _contexto.DefinirReembolsoGastoSaude().Executar(salvo.Id, pedido, valorReembolsado);
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private static Dominio.Documento.VinculoDocumento Vinculo(GastoSaude gasto) => new(Dominio.Documento.TipoVinculoDocumento.GastoSaude, gasto.Id.Valor);

    /// <summary>O recibo ou a nota do médico, clínica ou laboratório — o que a Receita pede para comprovar a dedução.</summary>
    private void AnexarRecibo(GastoSaude gasto) => ComprovanteApoio.Anexar(_contexto, gasto.BemId, Vinculo(gasto), gasto.Descricao);

    private void ExcluirGasto(GastoSaudeLinha linha)
    {
        if (!MostrarConfirmacao("Excluir gasto",
                $"O gasto \"{linha.Descricao}\" ({linha.Valor}, {linha.Data}) será excluído. {ExclusaoApoio.Aviso} Deseja continuar?",
                "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Gasto de saúde: {linha.Descricao} ({linha.Data})", () => _contexto.ExcluirGastoSaude().Executar(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
