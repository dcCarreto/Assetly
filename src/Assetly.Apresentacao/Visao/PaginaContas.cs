using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record ContaLinha(
    ContaFinanceiraId Id, string Nome, string Tipo, string Instituicao, string Titular, string Saldo, string Previsto, string Status,
    string StatusClasse, string LinhaClasse, ContaFinanceira Origem, decimal SaldoOrdenacao, decimal PrevistoOrdenacao);

/// <summary>Contas bancárias, carteira, benefícios e cartões de crédito, com o saldo de hoje e o previsto para o fim do mês.</summary>
internal sealed class PaginaContas : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<ContaLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Contas e cartões";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaContas(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por nome, banco ou pessoa", "Nova conta", () => AbrirFormulario(_contexto, null, TipoConta.ContaCorrente));

        _filtro = new FiltroTabela<ContaLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Tipo} {l.Instituicao} {l.Titular}",
        [
            new("Em uso", l => !l.Origem.Arquivada),
            new("Contas", l => !l.Origem.Arquivada && !l.Origem.EhCartao),
            new("Cartões", l => !l.Origem.Arquivada && l.Origem.EhCartao),
            new("Arquivadas", l => l.Origem.Arquivada),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma conta. Cadastre sua conta corrente, poupança, carteira e cartões com o saldo de hoje — a partir daí o saldo acompanha os lançamentos." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Contas", "Onde o dinheiro está. Clique numa conta para ver saldos, dados do cartão e ações.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores,
            [("Faturas dos cartões…", () => AbrirPaginaEmJanela(new PaginaFaturas(_contexto), _contexto), true)]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(_contexto, null, TipoConta.ContaCorrente),
            () => AbrirFormulario(_contexto, Selecionada().Origem, Selecionada().Origem.Tipo), () => Excluir(Selecionada().Origem));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var hoje = Hoje();
        var saldos = _contexto.LivroCaixa().Saldos(hoje);
        var padrao = _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao;
        var nomeBem = NomesBens(_contexto);
        Quantidade = saldos.Count(s => !s.Conta.Arquivada);

        var emUso = saldos.Where(s => !s.Conta.Arquivada).ToList();
        var contasCorrentes = emUso.Where(s => !s.Conta.EhCartao).ToList();
        var negativas = contasCorrentes.Count(s => s.Atual < 0);
        _indicadores.Mostrar(
            new Indicador("Saldo nas contas", Formatador.TotalComSinal(contasCorrentes.Select(s => (s.Atual, s.Conta.Moeda))),
                negativas == 0 ? $"{contasCorrentes.Count} conta(s)" : $"{negativas} no negativo", negativas > 0 ? "StatusPerigo" : null),
            new Indicador("Previsto no fim do mês", Formatador.TotalComSinal(contasCorrentes.Select(s => (s.PrevistoFimDoMes, s.Conta.Moeda))), "com o que ainda vai entrar e sair"),
            new Indicador("Devido nos cartões", Formatador.TotalComSinal(emUso.Where(s => s.Conta.EhCartao).Select(s => (-s.Atual, s.Conta.Moeda))),
                $"{emUso.Count(s => s.Conta.EhCartao)} cartão(ões)"));

        _filtro.AtualizarDados(saldos.Select(s =>
        {
            var conta = s.Conta;
            var (status, classe, linha) = conta.Arquivada ? ("Arquivada", "etiqueta-arquivado", "linha-arquivada")
                : conta.Id == padrao ? ("Padrão", "etiqueta-ativa", "linha-ok")
                : ("Em uso", "etiqueta-informativo", "linha-informativa");
            var tipo = conta.EhCartao && conta.DiaFechamento is { } fecha ? $"Cartão · fecha dia {fecha}, vence dia {conta.DiaVencimento}" : Formatador.TextoEnum(conta.Tipo);
            return new ContaLinha(conta.Id, conta.Nome, tipo, Formatador.TextoOuTraco(conta.Instituicao),
                conta.TitularId is { } titular ? nomeBem(titular) : Formatador.TextoOuTraco(null),
                Formatador.Valor(s.Atual, conta.Moeda), Formatador.Valor(s.PrevistoFimDoMes, conta.Moeda), status, classe, linha, conta, s.Atual, s.PrevistoFimDoMes);
        }).ToList());
    }

    private ContaLinha Selecionada() => Selecionado<ContaLinha>(_tabela, "Selecione uma conta.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Conta", nameof(ContaLinha.Nome), Estrela(1.4), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(ContaLinha.Status), nameof(ContaLinha.StatusClasse), new DataGridLength(100)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Tipo", nameof(ContaLinha.Tipo), Estrela(1.4), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Saldo hoje", nameof(ContaLinha.Saldo), new DataGridLength(130), nameof(ContaLinha.SaldoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Fim do mês", nameof(ContaLinha.Previsto), new DataGridLength(130), nameof(ContaLinha.PrevistoOrdenacao)));
        TabelaApoio.ConfigurarLinhas<ContaLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    /// <summary>Formulário de conta ou cartão (também usado pela aba Cartões para "Novo cartão").</summary>
    internal static void AbrirFormulario(ContextoAplicacao contexto, ContaFinanceira? conta, TipoConta tipoInicial)
    {
        var tipo = Combo(tipoInicial);
        var nome = CampoTexto("Ex.: Nubank, Itaú conta-salário, Carteira", conta?.Nome);
        var instituicao = CampoTexto("Banco ou emissor", conta?.Instituicao);
        var moeda = ComboMoeda(conta?.Moeda);
        var saldo = CampoTexto("Pode ser negativo (cheque especial)", TextoValor(conta?.SaldoInicial ?? 0), Entrada.DinheiroComSinal);
        var saldoEm = DataPicker(conta?.SaldoInicialEm ?? Hoje());
        var titular = ComboTitulares(contexto, conta?.TitularId);
        var limite = CampoTexto("Limite do cartão", TextoValor(conta?.Limite), Entrada.Dinheiro);
        var fechamento = ComboDia(conta?.DiaFechamento);
        var vencimento = ComboDia(conta?.DiaVencimento);
        var pagamento = ComboContas(contexto, conta?.ContaPagamentoId, "(escolher ao pagar)", c => !c.EhCartao && c.Id != conta?.Id);

        void AjustarTipo()
        {
            var cartao = ValorEnum<TipoConta>(tipo) == TipoConta.CartaoCredito;
            foreach (var campo in new FrameworkElement[] { limite, fechamento, vencimento, pagamento })
            {
                campo.IsEnabled = cartao;
            }
        }

        tipo.SelectionChanged += (_, _) => AjustarTipo();
        AjustarTipo();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Nome *", nome);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Instituição", instituicao);
        AdicionarCampo(grade, 1, 1, "Pessoa (titular)", titular);
        AdicionarCampo(grade, 2, 0, "Saldo inicial", saldo);
        AdicionarCampo(grade, 2, 1, "Saldo em (data) *", saldoEm);
        AdicionarCampo(grade, 3, 0, "Moeda *", moeda);
        AdicionarSecao(grade, 4, "Cartão de crédito · fecha e vence nesses dias todo mês");
        AdicionarCampo(grade, 5, 0, "Dia do fechamento *", fechamento);
        AdicionarCampo(grade, 5, 1, "Dia do vencimento *", vencimento);
        AdicionarCampo(grade, 6, 0, "Limite", limite);
        AdicionarCampo(grade, 6, 1, "Paga a fatura pela conta", pagamento);

        var salvou = MostrarFormulario(conta is not null ? $"Editar: {conta.Nome}" : tipoInicial == TipoConta.CartaoCredito ? "Novo cartão" : "Nova conta", grade, () =>
        {
            var cartao = ValorEnum<TipoConta>(tipo) == TipoConta.CartaoCredito;
            var comando = new ContaComando(nome.Text, ValorEnum<TipoConta>(tipo), instituicao.Text, MoedaEscolhida(moeda),
                DecimalOpcional(saldo.Text) ?? 0, DataObrigatoria(saldoEm, "data do saldo"), TitularEscolhido(titular),
                cartao ? DecimalOpcional(limite.Text) : null,
                cartao ? ApoioFichas.ValorItem<int?>(fechamento, "") ?? throw new ArgumentException("escolha o dia do fechamento da fatura.") : null,
                cartao ? ApoioFichas.ValorItem<int?>(vencimento, "") ?? throw new ArgumentException("escolha o dia do vencimento da fatura.") : null,
                cartao ? ContaEscolhida(pagamento) : null);
            if (conta is null)
            {
                contexto.GerenciarContas().Criar(comando);
            }
            else
            {
                contexto.GerenciarContas().Editar(conta.Id, comando);
            }
        }, 640);

        if (salvou)
        {
            contexto.NotificarAlteracao();
        }
    }

    // Lista de dias em vez de texto livre: o campo pedia um dia do mês e era fácil digitar uma data inteira.
    private static ComboBox ComboDia(int? atual) => ApoioFichas.ComboItens(
        [new ItemValor<int?>(null, "Escolher o dia"), .. Enumerable.Range(1, 31).Select(d => new ItemValor<int?>(d, $"Dia {d}"))],
        d => d == atual);

    private void AbrirFicha(ContaLinha linha)
    {
        var conta = linha.Origem;
        var contas = _contexto.RepositorioContaFinanceira.Listar().ToDictionary(c => c.Id, c => c.Nome);
        FichaDialogo.Mostrar(new Ficha(conta.Nome, linha.Status, linha.StatusClasse, linha.Saldo,
                $"{Formatador.TextoEnum(conta.Tipo)}" + (conta.Instituicao.Length > 0 ? $" · {conta.Instituicao}" : string.Empty) + (conta.EhCartao ? " · valor devido hoje" : " · saldo hoje"),
            [
                new SecaoFicha("Saldo",
                [
                    new CampoFicha("Hoje", linha.Saldo),
                    new CampoFicha("Previsto no fim do mês", linha.Previsto),
                    new CampoFicha("Saldo inicial", $"{Formatador.Valor(conta.SaldoInicial, conta.Moeda)} em {Formatador.Data(conta.SaldoInicialEm)}")
                ]),
                new SecaoFicha("Cartão de crédito",
                [
                    new CampoFicha("Limite", conta.EhCartao && conta.Limite is { } limite ? Formatador.Valor(limite, conta.Moeda) : null),
                    new CampoFicha("Fecha", conta.EhCartao && conta.DiaFechamento is { } fecha ? $"dia {fecha} de cada mês" : null),
                    new CampoFicha("Vence", conta.EhCartao && conta.DiaVencimento is { } vence ? $"dia {vence} de cada mês" : null),
                    new CampoFicha("Paga pela conta", conta.ContaPagamentoId is { } pagadora ? contas.GetValueOrDefault(pagadora) : null)
                ]),
                new SecaoFicha("Conta",
                [
                    new CampoFicha("Instituição", conta.Instituicao),
                    new CampoFicha("Pessoa (titular)", linha.Titular),
                    new CampoFicha("Moeda", conta.Moeda)
                ])
            ]),
            new AcaoFicha("Editar", () => AbrirFormulario(_contexto, conta, conta.Tipo)), [],
            [
                new AcaoFicha("Usar como conta padrão", () => DefinirPadrao(conta), !conta.Arquivada && !conta.EhCartao),
                new AcaoFicha(conta.Arquivada ? "Reativar" : "Arquivar", () => Arquivar(conta))
            ], new AcaoFicha("Excluir…", () => Excluir(conta)));
    }

    private void DefinirPadrao(ContaFinanceira conta)
    {
        if (!MostrarConfirmacao("Conta padrão",
                $"As contas de veículos e imóveis, manutenções, abastecimentos e gastos de saúde sem conta escolhida passam a sair de \"{conta.Nome}\" (só os em {conta.Moeda}). Continuar?",
                "Usar como padrão"))
        {
            return;
        }

        _contexto.Lancamentos().DefinirContaPadrao(conta.Id);
        _contexto.NotificarAlteracao();
    }

    private void Arquivar(ContaFinanceira conta)
    {
        _contexto.GerenciarContas().Arquivar(conta.Id, !conta.Arquivada);
        _contexto.NotificarAlteracao();
    }

    private void Excluir(ContaFinanceira conta)
    {
        if (!MostrarConfirmacao("Excluir conta", $"A conta \"{conta.Nome}\" será excluída. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Conta: {conta.Nome}", () => _contexto.GerenciarContas().Excluir(conta.Id));
        _contexto.NotificarAlteracao();
    }
}
