using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record LancamentoLinha(
    Guid Id, string Data, string Status, string StatusClasse, string LinhaClasse, string Descricao, string Categoria, string Conta,
    string Titular, string Valor, string Origem, MovimentoFinanceiro Movimento)
{
    public DateOnly DataOrdenacao => Movimento.Data;
    public decimal ValorOrdenacao => FinancasApoio.ValorComSinal(Movimento);

    // Coluna Descrição (ver TabelaApoio.ColunaRegistro): a descrição em cima, categoria e pessoa embaixo.
    public string Nome => Descricao;
    public string Detalhe => Titular == "—" ? Categoria : $"{Categoria} · {Titular}";

    /// <summary>Faixa do grupo: "Hoje, 05/12", "Quarta, 23/12" (com o ano, se não for o atual).</summary>
    public string Dia
    {
        get
        {
            var hoje = ContextoApoio.Hoje();
            var data = Movimento.Data.ToString(Movimento.Data.Year == hoje.Year ? "dd/MM" : "dd/MM/yyyy", CartaoApoio.PtBr);
            if (Movimento.Data == hoje)
            {
                return $"Hoje, {data}";
            }

            var semana = Movimento.Data.ToString("dddd", CartaoApoio.PtBr).Replace("-feira", string.Empty, StringComparison.Ordinal);
            return $"{char.ToUpper(semana[0], CartaoApoio.PtBr)}{semana[1..]}, {data}";
        }
    }

    public System.Windows.Media.Brush CorValor => CartaoApoio.Pincel(Movimento.Tipo == Dominio.Financeiro.TipoLancamento.Receita ? "StatusEmDia" : "Text1");
}

/// <summary>
/// O livro-caixa: os lançamentos do financeiro e, na mesma lista, as contas de veículos e imóveis, manutenções concluídas,
/// abastecimentos e gastos de saúde (que não precisam ser digitados de novo — aqui se escolhe só conta, categoria e titular).
/// </summary>
internal sealed class PaginaLancamentos : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<LancamentoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Lançamentos";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaLancamentos(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Descrição, categoria, conta…", "Novo lançamento", () => AbrirFormulario(null));

        _filtro = new FiltroTabela<LancamentoLinha>(_tabela, l => l.Id, l => $"{l.Descricao} {l.Categoria} {l.Conta} {l.Titular} {l.Origem}",
        [
            new("Este mês", l => l.Movimento.Data >= InicioMes(Hoje()) && l.Movimento.Data <= FimMes(Hoje())),
            new("Em aberto", l => l.Movimento.PagoEm is null),
            new("Atrasados", l => l.Movimento.StatusEm(Hoje()) == StatusLancamento.Atrasado, Alerta: true),
            new("Receitas", l => l.Movimento.Tipo == TipoLancamento.Receita),
            new("Despesas", l => l.Movimento.Tipo == TipoLancamento.Despesa),
            new("Transferências", l => l.Movimento.Tipo == TipoLancamento.Transferencia),
            new("Sem conta", l => l.Movimento.Conta is null),
            new("Todos", _ => true)
        ]) { TextoSemRegistros = "Nada lançado ainda. Cadastre suas contas na aba Contas e lance receitas, despesas e transferências — as contas de veículos, imóveis, manutenções, abastecimentos e gastos de saúde já aparecem aqui sozinhas." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Livro-caixa único. Contas de veículos, imóveis, manutenções e saúde entram aqui sozinhas.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores,
            [
                ("Lançar por boleto ou Pix (copia e cola ou foto)…", () =>
                {
                    if (CodigoPagamentoDialogo.Pedir() is { } sugestao)
                    {
                        AbrirFormulario(null, sugestao);
                    }
                }, true),
                ("Importar extrato do banco ou cartão (OFX, CSV)…", () => ImportacaoExtratoDialogo.Mostrar(_contexto), true),
                ("", null, true),
                ("Categorias…", () => AbrirPaginaEmJanela(new PaginaCategorias(_contexto), _contexto), true)
            ]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null), () => Editar(Selecionada().Movimento), () => Excluir(Selecionada().Movimento));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var movimentos = _contexto.LivroCaixa().Movimentos();
        Quantidade = movimentos.Count;
        _filtro.AtualizarDados(ConstruirLinhas(movimentos));
    }

    private LancamentoLinha Selecionada() => Selecionado<LancamentoLinha>(_tabela, "Selecione um lançamento.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Descrição", Estrela(1), comIcone: false));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Conta", nameof(LancamentoLinha.Conta), new DataGridLength(190), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(LancamentoLinha.Status), nameof(LancamentoLinha.StatusClasse), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Valor", nameof(LancamentoLinha.Valor), new DataGridLength(140), nameof(LancamentoLinha.ValorOrdenacao), nameof(LancamentoLinha.CorValor)));
        // Agrupada por dia, com o total do dia na faixa (só o que está na lista filtrada).
        TabelaApoio.Agrupar(_tabela, nameof(LancamentoLinha.Dia), linhas => ValorComSinalTexto(linhas.OfType<LancamentoLinha>()
            .Where(l => l.Movimento.Moeda == ApoioFichas.MoedaPadrao).Sum(l => l.ValorOrdenacao), ApoioFichas.MoedaPadrao));
        TabelaApoio.ConfigurarLinhas<LancamentoLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private IReadOnlyList<LancamentoLinha> ConstruirLinhas(IReadOnlyList<MovimentoFinanceiro> movimentos)
    {
        var hoje = Hoje();
        var contas = _contexto.RepositorioContaFinanceira.Listar().ToDictionary(c => c.Id);
        var categoria = NomesCategorias(_contexto.RepositorioCategoria.Listar());
        var nomeBem = NomesBens(_contexto);
        string Conta(ContaFinanceiraId? id) => id is { } valor && contas.TryGetValue(valor, out var conta) ? conta.Nome : "(sem conta)";

        var doMes = movimentos.Where(m => m.Data >= InicioMes(hoje) && m.Data <= FimMes(hoje)).ToList();
        var receitas = doMes.Where(m => m.Tipo == TipoLancamento.Receita).Select(m => (m.Valor, m.Moeda)).ToList();
        var despesas = doMes.Where(m => m.Tipo == TipoLancamento.Despesa).Select(m => (m.Valor, m.Moeda)).ToList();
        var abertos = movimentos.Where(m => m.PagoEm is null).ToList();
        var atrasados = abertos.Count(m => m.StatusEm(hoje) == StatusLancamento.Atrasado);
        var resultadoReais = receitas.Where(r => r.Moeda == ApoioFichas.MoedaPadrao).Sum(r => r.Valor) - despesas.Where(d => d.Moeda == ApoioFichas.MoedaPadrao).Sum(d => d.Valor);
        var receitasReais = receitas.Where(r => r.Moeda == ApoioFichas.MoedaPadrao).Sum(r => r.Valor);
        _indicadores.Mostrar(
            new Indicador("Receitas do mês", Formatador.TotalComSinal(receitas), $"{receitas.Count} lançamento(s)"),
            new Indicador("Despesas do mês", Formatador.TotalComSinal(despesas), $"{despesas.Count} lançamento(s)"),
            new Indicador("Resultado", ValorComSinalTexto(resultadoReais, ApoioFichas.MoedaPadrao),
                receitasReais > 0 ? $"taxa de poupança {resultadoReais / receitasReais:P0}" : "sem receitas no mês", resultadoReais < 0 ? "StatusPerigo" : resultadoReais > 0 ? "StatusEmDia" : null,
                Dica: "Taxa de poupança = resultado ÷ receitas. Guardar 10% a 20% da renda é a referência usual de planejamento financeiro."),
            new Indicador("Atrasados", atrasados.ToString(), $"{abertos.Count} em aberto ao todo", atrasados > 0 ? "StatusPerigo" : null));

        return movimentos.Select(m =>
        {
            var status = m.StatusEm(hoje);
            var conta = m.Tipo == TipoLancamento.Transferencia ? $"{Conta(m.Conta)} → {Conta(m.ContaDestino)}" : Conta(m.Conta);
            var descricao = m.Descricao
                + (m.TotalParcelas is { } total && !m.Descricao.Contains($"{m.Parcela}/{total}", StringComparison.Ordinal) ? $" · {m.Parcela}/{total}" : string.Empty)
                + (m.Recorrente ? " · mensal" : string.Empty);
            return new LancamentoLinha(m.Id, Formatador.Data(m.Data), Formatador.TextoEnum(status), ClasseEtiqueta(status), ClasseLinha(status),
                descricao, m.Origem == OrigemMovimento.Investimento && m.Tipo == TipoLancamento.Transferencia ? "Investimento"
                    : m.Tipo == TipoLancamento.Transferencia ? "Transferência" : categoria(m.Categoria), conta,
                m.Titular is { } titular ? nomeBem(titular) : Formatador.TextoOuTraco(null), ValorComSinalTexto(ValorComSinal(m), m.Moeda),
                Origem(m.Origem), m);
        }).ToList();
    }

    private void AbrirFicha(LancamentoLinha linha)
    {
        var m = linha.Movimento;
        var pagavel = m.Origem is OrigemMovimento.Lancamento or OrigemMovimento.DespesaBem;
        var proprio = m.Origem == OrigemMovimento.Lancamento;
        var vinculo = new Dominio.Documento.VinculoDocumento(Dominio.Documento.TipoVinculoDocumento.Lancamento, m.Id);
        var editar = new AcaoFicha(proprio ? "Editar" : "Conta, categoria e pessoa…", () => Editar(m), m.Origem != OrigemMovimento.Investimento);
        var pagar = pagavel && m.PagoEm is null;
        FichaDialogo.Mostrar(new Ficha(m.Descricao, linha.Status, linha.StatusClasse, linha.Valor, $"{linha.Categoria} · {linha.Conta}",
            [
                new SecaoFicha("Lançamento",
                [
                    new CampoFicha(m.PagoEm is null ? "Vence em" : "Data", linha.Data),
                    new CampoFicha("Pago em", Formatador.Data(m.PagoEm)),
                    new CampoFicha("Tipo", Formatador.TextoEnum(m.Tipo)),
                    new CampoFicha("Conta", linha.Conta),
                    new CampoFicha("Categoria", linha.Categoria),
                    new CampoFicha("Pessoa", linha.Titular),
                    new CampoFicha("Bem", m.Bem is { } bem ? NomesBens(_contexto)(bem) : null),
                    new CampoFicha("Parcela", m.TotalParcelas is { } total ? $"{m.Parcela} de {total}" : null),
                    new CampoFicha("Repete", m.Recorrente ? "todo mês" : null),
                    new CampoFicha("Vem de", proprio ? null : linha.Origem)
                ])
            ]),
            pagar ? new AcaoFicha("Pagar…", () => Pagar(m)) : editar, pagar ? [editar] : [],
            [
                new AcaoFicha("Anexar comprovante…", () => ComprovanteApoio.Anexar(_contexto, m.Bem ?? m.Titular, vinculo, m.Descricao), proprio),
                new AcaoFicha("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, vinculo), proprio),
                new AcaoFicha("", null),
                new AcaoFicha("Desfazer pagamento", () => DesfazerPagamento(m), pagavel && m.PagoEm is not null)
            ], proprio ? new AcaoFicha("Excluir…", () => Excluir(m)) : null);
    }

    private ContextMenu MenuContexto(LancamentoLinha linha)
    {
        var m = linha.Movimento;
        var pagavel = m.Origem is OrigemMovimento.Lancamento or OrigemMovimento.DespesaBem;
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Pagar…", () => Pagar(m), pagavel && m.PagoEm is null));
        menu.Items.Add(ItemMenu("Desfazer pagamento", () => DesfazerPagamento(m), pagavel && m.PagoEm is not null));
        menu.Items.Add(ItemMenu(m.Origem == OrigemMovimento.Lancamento ? "Editar" : "Conta, categoria e pessoa…", () => Editar(m),
            m.Origem != OrigemMovimento.Investimento));
        var vinculo = new Dominio.Documento.VinculoDocumento(Dominio.Documento.TipoVinculoDocumento.Lancamento, m.Id);
        menu.Items.Add(ItemMenu("Anexar comprovante…", () => ComprovanteApoio.Anexar(_contexto, m.Bem ?? m.Titular, vinculo, m.Descricao),
            m.Origem == OrigemMovimento.Lancamento));
        menu.Items.Add(ItemMenu("Ver comprovante", () => ComprovanteApoio.Abrir(_contexto, vinculo), m.Origem == OrigemMovimento.Lancamento));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => Excluir(m), m.Origem == OrigemMovimento.Lancamento));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void Editar(MovimentoFinanceiro movimento)
    {
        if (movimento.Origem == OrigemMovimento.Investimento)
        {
            throw new InvalidOperationException($"este movimento é uma operação de investimento: edite-a em {ModuloDeOrigem(movimento.Origem)}.");
        }

        if (movimento.Origem == OrigemMovimento.Lancamento)
        {
            AbrirFormulario(_contexto.RepositorioLancamento.BuscarPorId(new LancamentoId(movimento.Id)));
        }
        else
        {
            EditarVinculo(movimento);
        }
    }

    internal void AbrirFormulario(Lancamento? lancamento, SugestaoLancamento? sugestao = null)
    {
        var tipoInicial = lancamento?.Tipo ?? TipoLancamento.Despesa;
        var tipo = Combo(tipoInicial);
        var conta = ComboContas(_contexto, lancamento?.ContaId ?? _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao);
        var destino = ComboContas(_contexto, lancamento?.ContaDestinoId, "(escolha, para transferência)");
        var valor = CampoTexto("Valor (ex.: 1.234,56)", TextoValor(lancamento?.Valor.Valor ?? sugestao?.Valor), Entrada.Dinheiro);
        var data = DataPicker(lancamento?.Data ?? sugestao?.Data ?? Hoje());
        // Boleto ou Pix: entra em aberto (a pagar), não como já pago.
        var pagoEm = DataPicker(lancamento is null ? (sugestao is null ? Hoje() : null) : lancamento.PagoEm);
        var descricao = CampoTexto("Descrição", lancamento?.Descricao ?? sugestao?.Descricao);
        var categoria = ComboCategorias(_contexto, TipoCategoria(tipoInicial), lancamento?.CategoriaId);
        var titular = ComboTitulares(_contexto, lancamento?.TitularId);
        var bem = ComboBensDoLancamento(_contexto, lancamento?.BemId);
        var parcelas = CampoTexto("1 = à vista", "1", Entrada.Inteiro);
        var valorDaParcela = CaixaMarcacao("O valor informado é o de cada parcela (sem marcar: é o total, dividido)", false);
        var recorrente = CaixaMarcacao("Mensal sem fim (salário, aluguel, assinatura): ao pagar, gera o do mês seguinte", lancamento?.Recorrente ?? false);
        var observacoes = AreaTexto(lancamento?.Observacoes ?? sugestao?.Observacoes);

        void AjustarTipo()
        {
            var escolhido = ValorEnum<TipoLancamento>(tipo);
            destino.IsEnabled = escolhido == TipoLancamento.Transferencia;
            categoria.IsEnabled = escolhido != TipoLancamento.Transferencia;
            if (categoria.IsEnabled)
            {
                PreencherCategorias(categoria, _contexto, TipoCategoria(escolhido), CategoriaEscolhida(categoria));
            }
        }

        tipo.SelectionChanged += (_, _) => AjustarTipo();
        AjustarTipo();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Tipo *", tipo);
        AdicionarCampo(grade, 0, 1, "Valor *", valor);
        AdicionarCampo(grade, 1, 0, "Descrição *", descricao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Conta ou cartão *", conta);
        AdicionarCampo(grade, 2, 1, "Para a conta (transferência)", destino);
        AdicionarCampo(grade, 3, 0, "Data (vencimento ou compra) *", data);
        AdicionarCampo(grade, 3, 1, "Pago em (vazio = em aberto)", pagoEm);
        AdicionarCampo(grade, 4, 0, "Categoria", categoria);
        AdicionarCampo(grade, 4, 1, "Pessoa (vazio = a da conta)", titular);
        AdicionarCampo(grade, 5, 0, "Imóvel, veículo ou bem (IPTU, IPVA…)", bem);
        var linha = 6;
        if (lancamento is null)
        {
            AdicionarCampo(grade, linha, 0, "Parcelas (uma por mês)", parcelas);
            AdicionarCampo(grade, linha + 1, 0, "Parcelamento", valorDaParcela, ocupaLinhaToda: true);
            linha += 2;
            recorrente.Checked += (_, _) => parcelas.Text = "1";
        }

        if (lancamento?.TotalParcelas is null)
        {
            AdicionarCampo(grade, linha++, 0, "Recorrência", recorrente, ocupaLinhaToda: true);
        }

        AdicionarCampo(grade, linha, 0, "Observações", observacoes, ocupaLinhaToda: true);

        // Lançamento novo começa pelo boleto ou Pix (preenche aqui mesmo) ou pelo extrato (fecha e abre a importação).
        FrameworkElement formulario = grade;
        var importarExtrato = false;
        if (lancamento is null && sugestao is null)
        {
            var explicacao = ExplicacaoImportacao("Cole a linha digitável, o Pix copia e cola ou a foto do código.");
            Button? ler = null;
            var extrato = CartaoApoio.Link("Muitos de uma vez? Importe o extrato (OFX ou CSV)", () =>
            {
                importarExtrato = true;
                Window.GetWindow(ler!)?.Close();
            });
            extrato.HorizontalAlignment = HorizontalAlignment.Left;
            ler = BotaoSecundario("Ler código…", () =>
            {
                if (CodigoPagamentoDialogo.Pedir() is not { } lido)
                {
                    return;
                }

                tipo.SelectedItem = tipo.Items.Cast<ItemEnum<TipoLancamento>>().First(i => i.Valor == TipoLancamento.Despesa);
                valor.Text = TextoValor(lido.Valor);
                data.SelectedDate = lido.Data?.ToDateTime(TimeOnly.MinValue) ?? data.SelectedDate;
                pagoEm.SelectedDate = null;
                descricao.Text = lido.Descricao;
                observacoes.Text = lido.Observacoes;
                explicacao.Text = "Lido. Confira a conta e a categoria e salve.";
            });
            formulario = ComFaixaImportacao(FaixaImportacao("scan-line", "Tem o boleto ou o Pix? Comece por ele.", UiApoio.Coluna(4, explicacao, extrato), ler), grade);
        }

        var salvou = MostrarFormulario(lancamento is null ? "Novo lançamento" : "Editar lançamento", formulario, () =>
        {
            var tipoEscolhido = ValorEnum<TipoLancamento>(tipo);
            var comando = new LancamentoComando(tipoEscolhido, ContaObrigatoria(conta, "escolha a conta ou cartão."),
                tipoEscolhido == TipoLancamento.Transferencia ? ContaObrigatoria(destino, "escolha a conta que recebe a transferência.") : null,
                DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor."), DataObrigatoria(data, "data"), ValorData(pagoEm),
                descricao.Text, CategoriaEscolhida(categoria), TitularEscolhido(titular), TitularEscolhido(bem), observacoes.Text,
                InteiroOpcional(parcelas.Text, "parcelas") ?? 1, valorDaParcela.IsChecked == true, recorrente.IsChecked == true, lancamento?.FaturaReferencia);
            if (lancamento is null)
            {
                _contexto.Lancamentos().Registrar(comando);
            }
            else
            {
                _contexto.Lancamentos().Editar(lancamento.Id, comando);
            }
        }, 640);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
        else if (importarExtrato)
        {
            ImportacaoExtratoDialogo.Mostrar(_contexto);
        }
    }

    private void EditarVinculo(MovimentoFinanceiro movimento)
    {
        var vinculo = _contexto.RepositorioVinculoFinanceiro.Listar().FirstOrDefault(v => v.Origem == movimento.Origem && v.OrigemId == movimento.Id);
        var conta = ComboContas(_contexto, vinculo?.Conta, "(a conta padrão, se houver)", c => c.Moeda == movimento.Moeda);
        var categoria = ComboCategorias(_contexto, Dominio.Financeiro.TipoCategoria.Despesa, vinculo?.Categoria ?? movimento.Categoria);
        var titular = ComboTitulares(_contexto, vinculo?.Titular ?? movimento.Titular);
        var aviso = new TextBlock
        {
            Text = $"{movimento.Descricao} — {Formatador.Valor(movimento.Valor, movimento.Moeda)} em {Formatador.Data(movimento.Data)}.\n"
                + $"Valor, data e pagamento são editados em {ModuloDeOrigem(movimento.Origem)}; aqui você escolhe de onde saiu o dinheiro.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"]
        };

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Registro", aviso, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Conta ou cartão", conta);
        AdicionarCampo(grade, 1, 1, "Pessoa", titular);
        AdicionarCampo(grade, 2, 0, "Categoria", categoria, ocupaLinhaToda: true);
        if (MostrarFormulario($"{Origem(movimento.Origem)} no financeiro", grade, () =>
                _contexto.Lancamentos().DefinirVinculo(movimento.Origem, movimento.Id, ContaEscolhida(conta), CategoriaEscolhida(categoria), TitularEscolhido(titular))))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Pagar(MovimentoFinanceiro movimento)
    {
        if (movimento.PagoEm is not null)
        {
            throw new InvalidOperationException("este lançamento já está pago.");
        }

        var data = DataPicker(Hoje());
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Data do pagamento *", data);
        if (MostrarFormulario($"Pagar: {movimento.Descricao}", grade,
                () => _contexto.Lancamentos().Pagar(movimento.Origem, movimento.Id, DataObrigatoria(data, "pagamento")), 480))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void DesfazerPagamento(MovimentoFinanceiro movimento)
    {
        _contexto.Lancamentos().DesfazerPagamento(movimento.Origem, movimento.Id);
        _contexto.NotificarAlteracao();
    }

    private void Excluir(MovimentoFinanceiro movimento)
    {
        if (movimento.Origem != OrigemMovimento.Lancamento)
        {
            throw new InvalidOperationException($"este registro vem de {ModuloDeOrigem(movimento.Origem)}: exclua-o lá.");
        }

        var id = new LancamentoId(movimento.Id);
        var resumo = $"\"{movimento.Descricao}\" ({Formatador.Valor(movimento.Valor, movimento.Moeda)}, {Formatador.Data(movimento.Data)})";
        var excluidos = 0;
        if (movimento.TotalParcelas is { } total && movimento.Parcela < total)
        {
            var escolha = MostrarEscolha("Excluir parcela", $"{resumo} é a parcela {movimento.Parcela} de {total}.", "Só esta parcela", "Esta e as próximas", "Cancelar");
            if (escolha is < 0 or 2)
            {
                return;
            }

            ExclusaoApoio.Excluir(_contexto, $"Lançamento: {movimento.Descricao} ({Formatador.Data(movimento.Data)})",
                () => excluidos = _contexto.Lancamentos().Excluir(id, tambemProximasParcelas: escolha == 1));
        }
        else
        {
            if (!MostrarConfirmacao("Excluir lançamento", $"O lançamento {resumo} será excluído. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
            {
                return;
            }

            ExclusaoApoio.Excluir(_contexto, $"Lançamento: {movimento.Descricao} ({Formatador.Data(movimento.Data)})",
                () => excluidos = _contexto.Lancamentos().Excluir(id));
        }

        if (excluidos > 0)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private static TipoCategoria TipoCategoria(TipoLancamento tipo) => tipo == TipoLancamento.Receita ? Dominio.Financeiro.TipoCategoria.Receita : Dominio.Financeiro.TipoCategoria.Despesa;
}
