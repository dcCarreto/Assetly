using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Documento;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Contas a pagar de veículos (IPVA, licenciamento, seguro, multas...) ou de imóveis (IPTU, condomínio,
/// água, energia...). A mesma página serve aos dois módulos: muda só quais bens aparecem (os que têm
/// ficha de veículo ou de imóvel) e quais tipos de despesa são oferecidos.
/// </summary>
internal sealed class PaginaDespesas : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly Func<IReadOnlyCollection<BemId>> _bensDoModulo;
    private readonly IReadOnlyList<TipoDespesa> _tipos;
    private readonly string _rotuloBem;
    private readonly string _termo;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<DespesaLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo { get; }
    public UIElement Conteudo { get; }

    internal PaginaDespesas(ContextoAplicacao contexto, string titulo, string descricao, string rotuloBem,
        IReadOnlyList<TipoDespesa> tipos, Func<IReadOnlyCollection<BemId>> bensDoModulo, string termo = "despesa")
    {
        _contexto = contexto;
        Titulo = titulo;
        _rotuloBem = rotuloBem;
        _termo = termo;
        _tipos = tipos;
        _bensDoModulo = bensDoModulo;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao($"Buscar por {rotuloBem.ToLowerInvariant()}, tipo ou descrição", $"Nova {termo}", () => AbrirDialogo(null, null));

        _filtro = new FiltroTabela<DespesaLinha>(_tabela, l => l.Id, l => $"{l.Bem} {l.Tipo} {l.Descricao}",
        [
            new("Em aberto", l => l.Origem.PagaEm is null),
            new("Vencidas", l => l.StatusClasse == "etiqueta-vencida", Alerta: true),
            new($"Vencem em {Despesa.DiasAvisoVencimento} dias", l => l.StatusClasse == "etiqueta-a-vencer"),
            new("Pagas", l => l.Origem.PagaEm is not null),
            new("Este ano", l => l.Origem.Vencimento.Year == Hoje().Year),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma conta lançada. Lance IPVA, IPTU, condomínio, energia... com o vencimento para ser avisado antes." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(titulo, descricao, direita, _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogo(null, null), () => AbrirDialogo(Selecionada().Origem, null), () => Excluir(Selecionada()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var bens = _bensDoModulo().ToHashSet();
        var despesas = _contexto.ListarDespesas().Executar().Where(d => bens.Contains(d.BemId)).ToList();
        _filtro.AtualizarDados(ConstruirLinhas(despesas));
    }

    private DespesaLinha Selecionada() => Selecionado<DespesaLinha>(_tabela, "Selecione uma despesa.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Conta", Estrela(1), comIcone: false, nome: nameof(DespesaLinha.Descricao)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(DespesaLinha.Status), nameof(DespesaLinha.StatusClasse), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Valor", nameof(DespesaLinha.Valor), new DataGridLength(124), nameof(DespesaLinha.ValorOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vencimento", nameof(DespesaLinha.Vencimento), new DataGridLength(110), nameof(DespesaLinha.VencimentoOrdenacao)));
        TabelaApoio.ConfigurarLinhas<DespesaLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<DespesaLinha> ConstruirLinhas(IReadOnlyList<Despesa> despesas)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var abertas = despesas.Where(d => d.PagaEm is null).ToList();
        var vencidas = abertas.Count(d => d.StatusEm(hoje) == StatusDespesa.Vencida);
        var pagasNoAno = despesas.Where(d => d.PagaEm?.Year == hoje.Year);
        var vencidasLista = abertas.Where(d => d.StatusEm(hoje) == StatusDespesa.Vencida).ToList();
        var aVencer = abertas.Where(d => d.Vencimento >= hoje && d.Vencimento <= hoje.AddDays(30)).ToList();
        _indicadores.Mostrar(
            new Indicador("Em aberto", Formatador.Total(abertas.Select(d => (Dominio.Compartilhado.Dinheiro?)d.Valor)), $"{abertas.Count} conta{(abertas.Count == 1 ? "" : "s")}"),
            new Indicador("Vencidas", Formatador.Total(vencidasLista.Select(d => (Dominio.Compartilhado.Dinheiro?)d.Valor)),
                vencidas == 0 ? "nenhuma" : $"{vencidas} conta{(vencidas == 1 ? "" : "s")} · multa e juros correndo", vencidas > 0 ? "StatusPerigo" : null),
            new Indicador("Vencem em 30 dias", Formatador.Total(aVencer.Select(d => (Dominio.Compartilhado.Dinheiro?)d.Valor)), $"{aVencer.Count} conta{(aVencer.Count == 1 ? "" : "s")}"),
            new Indicador($"Pago em {hoje.Year}", Formatador.Total(pagasNoAno.Select(d => (Dominio.Compartilhado.Dinheiro?)d.Valor)), $"{pagasNoAno.Count()} pagamento(s)"));

        var comComprovante = ComprovanteApoio.ComComprovante(_contexto, TipoVinculoDocumento.Despesa);
        return despesas.Select(d =>
        {
            var status = d.StatusEm(hoje);
            var descricao = (d.Recorrente ? $"{d.Descricao} · mensal" : d.Descricao) + (comComprovante.Contains(d.Id.Valor) ? ComprovanteApoio.Marca : string.Empty);
            return new DespesaLinha(d.Id, nomeBem(d.BemId), Formatador.TextoEnum(d.Tipo), descricao,
                Formatador.Data(d.Vencimento),
                Formatador.Dinheiro(d.Valor), Formatador.TextoEnum(status), Formatador.ClasseEtiqueta(status), ClasseLinha(status),
                Formatador.Data(d.PagaEm), d);
        }).ToList();
    }

    private static string ClasseLinha(StatusDespesa status) => status switch
    {
        StatusDespesa.Vencida => "linha-perigo",
        StatusDespesa.AVencer => "linha-aviso",
        StatusDespesa.Paga => "linha-ok",
        _ => "linha-informativa"
    };

    private void AbrirFicha(DespesaLinha linha)
    {
        var despesa = linha.Origem;
        var paga = despesa.PagaEm is not null;
        var editar = new AcaoFicha("Editar", () => AbrirDialogo(despesa, null));
        FichaDialogo.Mostrar(new Ficha($"{linha.Tipo}: {linha.Bem}", linha.Status, linha.StatusClasse, linha.Valor,
                paga ? $"paga em {linha.PagaEm}" : (despesa.Vencimento < Hoje() ? "venceu " : "vence ") + Formatador.Prazo(despesa.Vencimento, Hoje()),
            [
                new SecaoFicha("Conta",
                [
                    new CampoFicha(_rotuloBem, linha.Bem),
                    new CampoFicha("Tipo", linha.Tipo),
                    new CampoFicha("Vencimento", linha.Vencimento),
                    new CampoFicha("Paga em", linha.PagaEm),
                    new CampoFicha("Repete", despesa.Recorrente ? "todo mês" : null)
                ], despesa.Descricao)
            ]),
            paga ? editar : new AcaoFicha("Marcar como paga", () => Pagar(despesa)), paga ? [] : [editar],
            [
                new AcaoFicha("Anexar comprovante…", () => AnexarComprovante(despesa)),
                new AcaoFicha("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, Vinculo(despesa))),
                new AcaoFicha("", null),
                new AcaoFicha("Desfazer pagamento", () => DesfazerPagamento(despesa), paga)
            ], new AcaoFicha("Excluir…", () => Excluir(linha)));
    }

    private ContextMenu MenuContexto(DespesaLinha linha)
    {
        var paga = linha.Origem.PagaEm is not null;
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Marcar como paga", () => Pagar(linha.Origem), !paga));
        menu.Items.Add(ItemMenu("Desfazer pagamento", () => DesfazerPagamento(linha.Origem), paga));
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogo(linha.Origem, null)));
        menu.Items.Add(ItemMenu("Anexar comprovante…", () => AnexarComprovante(linha.Origem)));
        menu.Items.Add(ItemMenu("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, Vinculo(linha.Origem))));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => Excluir(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    /// <summary>Abre o formulário de despesa. <paramref name="bemPreSelecionado"/> vem das ações da ficha
    /// ("Nova despesa" a partir de um veículo/imóvel selecionado).</summary>
    internal void AbrirDialogo(Despesa? despesa, BemId? bemPreSelecionado)
    {
        var nomeBem = NomesBens(_contexto);
        var bens = _bensDoModulo().Select(id => new ItemValor<BemId>(id, nomeBem(id))).OrderBy(i => i.Texto, StringComparer.CurrentCulture).ToList();
        if (bens.Count == 0)
        {
            throw new InvalidOperationException($"cadastre primeiro um {_rotuloBem.ToLowerInvariant()} na aba ao lado para poder lançar despesas.");
        }

        var alvo = despesa?.BemId ?? bemPreSelecionado;
        var bem = ApoioFichas.ComboItens(bens, id => alvo is not null && id.Equals(alvo.Value));
        bem.IsEnabled = despesa is null;
        var tipo = ComboValores(_tipos, despesa?.Tipo ?? _tipos[0]);
        var descricao = CampoTexto("Descrição", despesa?.Descricao ?? string.Empty);
        var vencimento = DataPicker(despesa?.Vencimento ?? Hoje());
        var valor = CampoTexto("Valor (ex.: 1.234,56)", TextoValor(despesa?.Valor.Valor), Entrada.Dinheiro);
        var pagaEm = DataPicker(despesa?.PagaEm);
        var repeticoes = CampoTexto("Quantidade de parcelas (IPVA, IPTU, financiamento)", "1", Entrada.Inteiro);
        var valorDaParcela = CaixaMarcacao("O valor informado é o de cada parcela (sem marcar: é o total, dividido)", false);
        var recorrente = CaixaMarcacao("Conta mensal sem fim (condomínio, energia...): ao pagar, gera a do mês seguinte", despesa?.Recorrente ?? false);

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, $"{_rotuloBem} *", bem);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Descrição *", descricao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Vencimento *", vencimento);
        AdicionarCampo(grade, 2, 1, "Valor *", valor);
        AdicionarCampo(grade, 3, 0, "Paga em (vazio = em aberto)", pagaEm);
        if (despesa is null)
        {
            AdicionarCampo(grade, 3, 1, "Parcelas (meses)", repeticoes);
            recorrente.Checked += (_, _) => repeticoes.Text = "1";
            AdicionarCampo(grade, 5, 0, "Parcelamento", valorDaParcela, ocupaLinhaToda: true);
        }

        AdicionarCampo(grade, 4, 0, "Recorrência", recorrente, ocupaLinhaToda: true);

        // Preenche a descrição com o tipo quando o usuário ainda não digitou nada.
        tipo.SelectionChanged += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(descricao.Text) || _tipos.Any(t => Formatador.TextoEnum(t) == descricao.Text))
            {
                descricao.Text = Formatador.TextoEnum(ValorEnum<TipoDespesa>(tipo));
            }
        };
        if (despesa is null)
        {
            descricao.Text = Formatador.TextoEnum(_tipos[0]);
        }

        // Conta nova começa pelo boleto: a linha digitável (ou o Pix, ou a foto do código) traz o valor e o vencimento.
        FrameworkElement formulario = grade;
        if (despesa is null)
        {
            var explicacao = ExplicacaoImportacao("Cole a linha digitável, o Pix copia e cola ou a foto do código: o valor e o vencimento vêm dele.");
            var ler = BotaoSecundario("Ler código…", () =>
            {
                if (CodigoPagamentoDialogo.Pedir() is not { } lido)
                {
                    return;
                }

                valor.Text = TextoValor(lido.Valor);
                vencimento.SelectedDate = lido.Data?.ToDateTime(TimeOnly.MinValue) ?? vencimento.SelectedDate;
                pagaEm.SelectedDate = null;
                explicacao.Text = $"Lido: {lido.Descricao}. Confira o tipo e salve.";
            });
            formulario = ComFaixaImportacao(FaixaImportacao("scan-line", "Tem o boleto? Comece por ele.", explicacao, ler), grade);
        }

        var salvou = MostrarFormulario(despesa is null ? $"Nova {_termo}" : $"Editar {_termo}", formulario, () =>
        {
            var dataVencimento = DataObrigatoria(vencimento, "vencimento");
            var valorDecimal = DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor da despesa.");
            var dataPagamento = ValorData(pagaEm);
            if (dataPagamento is { } dataPaga)
            {
                // Antes de gravar: a despesa nova não pode ficar órfã (em aberto) se o pagamento for recusado depois.
                Dominio.Compartilhado.Validacao.ExigirDataNaoFutura(dataPaga, "data do pagamento", Hoje());
            }

            if (despesa is null)
            {
                var quantidade = InteiroOpcional(repeticoes.Text, "repetir por") ?? 1;
                if (quantidade > 1 && dataPagamento is not null)
                {
                    throw new ArgumentException("para várias parcelas, deixe \"Paga em\" vazio e marque cada parcela como paga quando pagar.");
                }

                var criadas = _contexto.RegistrarDespesa().Executar(new RegistrarDespesaComando(
                    ApoioFichas.ValorItem<BemId>(bem, "selecione o bem"), ValorEnum<TipoDespesa>(tipo), descricao.Text, dataVencimento,
                    valorDecimal, ApoioFichas.MoedaPadrao, quantidade, recorrente.IsChecked == true, valorDaParcela.IsChecked == true));
                if (dataPagamento is not null)
                {
                    _contexto.PagarDespesa().Executar(criadas[0].Id, dataPagamento.Value);
                }
            }
            else
            {
                _contexto.EditarDespesa().Executar(new EditarDespesaComando(despesa.Id, ValorEnum<TipoDespesa>(tipo), descricao.Text,
                    dataVencimento, valorDecimal, despesa.Valor.CodigoMoeda, recorrente.IsChecked == true));
                if (despesa.PagaEm != dataPagamento)
                {
                    if (despesa.PagaEm is not null)
                    {
                        _contexto.DesfazerPagamentoDespesa().Executar(despesa.Id);
                    }

                    if (dataPagamento is not null)
                    {
                        _contexto.PagarDespesa().Executar(despesa.Id, dataPagamento.Value);
                    }
                }
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    internal void Pagar(Despesa despesa)
    {
        if (despesa.PagaEm is not null)
        {
            throw new InvalidOperationException("esta despesa já está paga.");
        }

        var data = DataPicker(Hoje());
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Data do pagamento *", data);
        if (MostrarFormulario($"Pagar: {despesa.Descricao}", grade,
                () => _contexto.PagarDespesa().Executar(despesa.Id, DataObrigatoria(data, "pagamento")), 480))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void DesfazerPagamento(Despesa despesa)
    {
        _contexto.DesfazerPagamentoDespesa().Executar(despesa.Id);
        _contexto.NotificarAlteracao();
    }

    private static VinculoDocumento Vinculo(Despesa despesa) => new(TipoVinculoDocumento.Despesa, despesa.Id.Valor);

    private void AnexarComprovante(Despesa despesa) => ComprovanteApoio.Anexar(_contexto, despesa.BemId, Vinculo(despesa), despesa.Descricao);

    private void Excluir(DespesaLinha linha)
    {
        if (!MostrarConfirmacao($"Excluir {_termo}", $"A {_termo} \"{linha.Descricao}\" ({linha.Valor}, vencimento {linha.Vencimento}) será excluída. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"{_termo}: {linha.Descricao} ({linha.Vencimento})", () => _contexto.ExcluirDespesa().Executar(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
