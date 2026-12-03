using System.Globalization;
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

/// <summary>Montagem do módulo "Investimentos" a partir das suas páginas.</summary>
internal static class ModuloInvestimentos
{
    internal const string Titulo = "Investimentos";

    internal static ModuloComAbas Criar(ContextoAplicacao contexto)
    {
        var operacoes = new PaginaOperacoes(contexto);
        var carteira = new PaginaCarteira(contexto, operacoes);
        return new ModuloComAbas(Titulo, "Carteira, operações e IR", () => carteira.Quantidade, carteira, operacoes, new PaginaImpostoRenda(contexto));
    }

    internal static string Quantidade(decimal quantidade) => quantidade.ToString("#,##0.########", CultureInfo.GetCultureInfo("pt-BR"));

    internal static string Percentual(decimal? valor) => valor is { } v ? v.ToString("+0.00%;-0.00%;0.00%", CultureInfo.GetCultureInfo("pt-BR")) : "—";
}

internal sealed record PosicaoLinha(
    AtivoId Id, string Nome, string Classe, string Quantidade, string PrecoMedio, string Investido, string Atual, string Resultado, string Rentabilidade,
    string Proventos, string Fonte, string LinhaClasse, PosicaoAtivo Origem)
{
    public decimal InvestidoOrdenacao => Origem.Investido;
    public decimal AtualOrdenacao => Origem.ValorAtual;
    public decimal ResultadoOrdenacao => Origem.ResultadoAberto;
    public decimal RentabilidadeOrdenacao => Origem.Rentabilidade ?? 0;
}

/// <summary>A carteira: cada investimento com quantidade, preço médio, quanto foi investido, quanto vale e o resultado.</summary>
internal sealed class PaginaCarteira : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly PaginaOperacoes _operacoes;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<PosicaoLinha> _filtro;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Carteira";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaCarteira(ContextoAplicacao contexto, PaginaOperacoes operacoes)
    {
        _contexto = contexto;
        _operacoes = operacoes;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar investimento", "Novo investimento", () => AbrirFormulario(_contexto, null));
        busca.Width = 150;
        var obter = BotaoSecundario("Obter cotações", () => CotacoesApoio.ObterAgora(_contexto));
        obter.ToolTip = "Busca na internet o preço de ações, FIIs, ETFs, BDRs e cripto (Yahoo Finance) e os índices CDI, Selic e IPCA (Banco Central). Só os códigos são enviados.";
        InserirNoCabecalho(direita, 1, obter);

        _filtro = new FiltroTabela<PosicaoLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Classe}",
        [
            new("Em carteira", l => !l.Origem.Encerrada && !l.Origem.Ativo.Arquivado),
            new("Renda variável", l => !l.Origem.Encerrada && l.Origem.Ativo.EhRendaVariavel),
            new("Renda fixa e Tesouro", l => !l.Origem.Encerrada && l.Origem.Ativo.UsaIndexador),
            new("Outros", l => !l.Origem.Encerrada && !l.Origem.Ativo.EhRendaVariavel && !l.Origem.Ativo.UsaIndexador),
            new("Encerrados", l => l.Origem.Encerrada),
            new("Todos", _ => true)
        ]) { TextoSemRegistros = "Nenhum investimento. Cadastre ações, FIIs, CDBs, Tesouro, fundos, cripto ou previdência e registre as compras — preço médio, resultado e proventos são calculados." };
        _filtro.ConectarBusca(busca);

        var contextual = BarraContextual(_tabela,
        [
            ("Nova operação", () => _operacoes.AbrirFormulario(null, Selecionada().Origem.Ativo.Id)),
            ("Informar cotação", () => InformarCotacao(Selecionada().Origem.Ativo)),
            ("Editar", () => AbrirFormulario(_contexto, Selecionada().Origem.Ativo)),
            ("Arquivar / reativar", () => Arquivar(Selecionada().Origem.Ativo))
        ],
        [
            ("Excluir", () => Excluir(Selecionada().Origem.Ativo))
        ]);

        Conteudo = TelaComTabela(Titulo, "Investido, valor de hoje e resultado.", direita,
            _filtro.Barra, _tabela, contextual, BarraResumoTabela(_resumoEsquerda, _resumoDireita), _indicadores);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(_contexto, null), () => AbrirFormulario(_contexto, Selecionada().Origem.Ativo),
            () => Excluir(Selecionada().Origem.Ativo));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var posicoes = _contexto.Investimentos().Carteira(Hoje());
        Quantidade = posicoes.Count(p => !p.Encerrada);
        var abertas = posicoes.Where(p => !p.Encerrada).ToList();
        _resumoEsquerda.Text = $"Investido {Formatador.TotalComSinal(abertas.Select(p => (p.Investido, p.Ativo.Moeda)))}"
            + $" · vale {Formatador.TotalComSinal(abertas.Select(p => (p.ValorAtual, p.Ativo.Moeda)))}"
            + $" · proventos {Formatador.TotalComSinal(posicoes.Select(p => (p.Proventos, p.Ativo.Moeda)))}";
        var emReais = abertas.Where(p => p.Ativo.Moeda == ApoioFichas.MoedaPadrao).ToList();
        var investido = emReais.Sum(p => p.Investido);
        var resultado = emReais.Sum(p => p.ValorAtual) - investido;
        var proventos = posicoes.Where(p => p.Ativo.Moeda == ApoioFichas.MoedaPadrao).Sum(p => p.Proventos);
        var valorTotal = emReais.Sum(p => p.ValorAtual);
        var rendaVariavel = emReais.Where(p => p.Ativo.Classe is ClasseAtivo.Acao or ClasseAtivo.Fii or ClasseAtivo.Etf or ClasseAtivo.Bdr or ClasseAtivo.Cripto).Sum(p => p.ValorAtual);
        _indicadores.Mostrar(
            new Indicador("Investido", Formatador.TotalComSinal(abertas.Select(p => (p.Investido, p.Ativo.Moeda))), $"{abertas.Count} posição(ões)"),
            new Indicador("Vale hoje", Formatador.TotalComSinal(abertas.Select(p => (p.ValorAtual, p.Ativo.Moeda))),
                valorTotal > 0 ? $"{rendaVariavel / valorTotal:P0} em renda variável" : null,
                Dica: "Renda variável: ações, FIIs, ETFs, BDRs e cripto. O restante é renda fixa, Tesouro, fundos e previdência."),
            new Indicador("Resultado", (resultado > 0 ? "+" : "") + Formatador.Valor(resultado, ApoioFichas.MoedaPadrao),
                investido > 0 ? $"{resultado / investido:+0.0%;-0.0%;0,0%} sobre o investido" : null, resultado < 0 ? "StatusAviso" : null),
            new Indicador("Proventos recebidos", Formatador.Valor(proventos, ApoioFichas.MoedaPadrao),
                investido > 0 ? $"retorno total {(resultado + proventos) / investido:+0.0%;-0.0%;0,0%}" : null,
                Dica: "Dividendos, JCP e rendimentos líquidos. Retorno total = resultado + proventos, sobre o investido."));
        var configuracao = _contexto.RepositorioConfiguracaoFinanceira.Obter();
        _resumoDireita.Text = configuracao.CotacoesAtualizadasEm is { } em
            ? $"Cotações de {Formatador.DataHora(em.LocalDateTime)}{(configuracao.CotacoesAutomaticas ? " · automáticas" : string.Empty)}"
            : "Cotações: use \"Obter cotações\" ou informe à mão";

        _filtro.AtualizarDados(posicoes.Select(p =>
        {
            var moeda = p.Ativo.Moeda;
            var linha = p.Encerrada ? "linha-neutra" : p.ResultadoAberto < 0 ? "linha-aviso" : "linha-ok";
            return new PosicaoLinha(p.Ativo.Id, p.Ativo.Codigo.Length > 0 ? $"{p.Ativo.Codigo} · {p.Ativo.Nome}" : p.Ativo.Nome, Formatador.TextoEnum(p.Ativo.Classe),
                ModuloInvestimentos.Quantidade(p.Quantidade), Formatador.Valor(p.PrecoMedio, moeda), Formatador.Valor(p.Investido, moeda),
                Formatador.Valor(p.ValorAtual, moeda), Formatador.Valor(p.ResultadoAberto, moeda), ModuloInvestimentos.Percentual(p.Rentabilidade),
                Formatador.Valor(p.Proventos, moeda), p.OrigemValor, linha, p);
        }).OrderBy(l => l.Origem.Encerrada).ThenByDescending(l => l.Origem.ValorAtual).ToList());
    }

    private PosicaoLinha Selecionada() => Selecionado<PosicaoLinha>(_tabela, "Selecione um investimento.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Investimento", nameof(PosicaoLinha.Nome), Estrela(1.6), 160, estiloBase: "CelulaDestaqueStyle"));
        var tipo = TabelaApoio.ColunaTexto("Tipo", nameof(PosicaoLinha.Classe), Estrela(1), 110, estiloBase: "CelulaSecundariaStyle");
        _tabela.Columns.Add(tipo);
        var quantidade = TabelaApoio.ColunaNumero("Qtde.", nameof(PosicaoLinha.Quantidade), new DataGridLength(90));
        _tabela.Columns.Add(quantidade);
        var precoMedio = TabelaApoio.ColunaNumero("Preço médio", nameof(PosicaoLinha.PrecoMedio), new DataGridLength(110));
        _tabela.Columns.Add(precoMedio);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Investido", nameof(PosicaoLinha.Investido), new DataGridLength(120), nameof(PosicaoLinha.InvestidoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vale hoje", nameof(PosicaoLinha.Atual), new DataGridLength(120), nameof(PosicaoLinha.AtualOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Resultado", nameof(PosicaoLinha.Resultado), new DataGridLength(120), nameof(PosicaoLinha.ResultadoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("%", nameof(PosicaoLinha.Rentabilidade), new DataGridLength(80), nameof(PosicaoLinha.RentabilidadeOrdenacao)));
        var proventos = TabelaApoio.ColunaNumero("Proventos", nameof(PosicaoLinha.Proventos), new DataGridLength(110));
        _tabela.Columns.Add(proventos);
        var fonte = TabelaApoio.ColunaTexto("Valor por", nameof(PosicaoLinha.Fonte), new DataGridLength(130), estiloBase: "CelulaSecundariaStyle");
        _tabela.Columns.Add(fonte);
        TabelaApoio.ColunasOpcionais(_tabela, fonte, proventos, tipo, precoMedio, quantidade);
        TabelaApoio.ConfigurarLinhas<PosicaoLinha>(_tabela, l => l.LinhaClasse, null, l => _operacoes.AbrirFormulario(null, l.Origem.Ativo.Id));
    }

    internal static void AbrirFormulario(ContextoAplicacao contexto, Ativo? ativo)
    {
        var classe = Combo(ativo?.Classe ?? ClasseAtivo.Acao);
        var nome = CampoTexto("Ex.: Petrobras PN, CDB Banco X 110% CDI", ativo?.Nome);
        var codigo = CampoTexto("PETR4, HGLG11, IVVB11, BTC — vazio na renda fixa", ativo?.Codigo);
        var moeda = ComboMoeda(ativo?.Moeda);
        var conta = ComboContas(contexto, ativo?.ContaId, "(nenhuma — não mexe em conta)", c => !c.EhCartao);
        var titular = ComboTitulares(contexto, ativo?.TitularId);
        var indexador = ComboItens(Enum.GetValues<Indexador>().Select(i => new ItemValor<Indexador?>(i, Formatador.TextoEnum(i)))
            .Prepend(new ItemValor<Indexador?>(null, "(sem cálculo — cotação informada)")).ToList(), ativo?.Indexador);
        var taxa = CampoTexto("% a.a. ou % do índice (110)", TextoValor(ativo?.Taxa));
        var vencimento = DataPicker(ativo?.Vencimento);
        var isento = CaixaMarcacao("Isento de IR (LCI, LCA, CRI, CRA, poupança, debênture incentivada)", ativo?.IsentoIr ?? false);
        var cnpj = CampoTexto("Do emissor, fundo ou corretora (vai para o IRPF)", ativo?.Cnpj);

        void AjustarClasse()
        {
            var rendaFixa = ValorEnum<ClasseAtivo>(classe) is ClasseAtivo.RendaFixa or ClasseAtivo.TesouroDireto;
            indexador.IsEnabled = taxa.IsEnabled = rendaFixa;
        }

        classe.SelectionChanged += (_, _) => AjustarClasse();
        AjustarClasse();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Tipo *", classe);
        AdicionarCampo(grade, 0, 1, "Código (para a cotação online)", codigo);
        AdicionarCampo(grade, 1, 0, "Nome *", nome, ocupaLinhaToda: true);
        AdicionarCampo(grade, 2, 0, "Corretora ou banco (conta)", conta);
        AdicionarCampo(grade, 2, 1, "Pessoa (titular)", titular);
        AdicionarCampo(grade, 3, 0, "Moeda *", moeda);
        AdicionarCampo(grade, 3, 1, "CNPJ", ServicosOnlineApoio.CampoCnpj(contexto, cnpj, nome));
        AdicionarSecao(grade, 4, "Renda fixa e Tesouro");
        AdicionarCampo(grade, 5, 0, "Rende por", indexador);
        AdicionarCampo(grade, 5, 1, "Taxa", taxa);
        AdicionarCampo(grade, 6, 0, "Vencimento", vencimento);
        AdicionarCampo(grade, 7, 0, "Imposto de renda", isento, ocupaLinhaToda: true);

        var salvou = MostrarFormulario(ativo is null ? "Novo investimento" : $"Editar: {ativo.Nome}", grade, () =>
        {
            var comando = new AtivoComando(nome.Text, codigo.Text, ValorEnum<ClasseAtivo>(classe), MoedaEscolhida(moeda), ContaEscolhida(conta),
                TitularEscolhido(titular), (indexador.SelectedItem as ItemValor<Indexador?>)?.Valor, DecimalOpcional(taxa.Text), ValorData(vencimento),
                isento.IsChecked == true, cnpj.Text);
            if (ativo is null)
            {
                contexto.Investimentos().CriarAtivo(comando);
            }
            else
            {
                contexto.Investimentos().EditarAtivo(ativo.Id, comando);
            }
        }, 660);

        if (salvou)
        {
            contexto.NotificarAlteracao();
        }
    }

    private static ComboBox ComboItens<T>(IReadOnlyList<ItemValor<T>> itens, T selecionado) =>
        ApoioFichas.ComboItens(itens, v => EqualityComparer<T>.Default.Equals(v, selecionado));

    private void InformarCotacao(Ativo ativo)
    {
        var preco = CampoTexto("Vazio = voltar ao cálculo automático", TextoValor(ativo.Cotacao));
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, ativo.UsaIndexador ? "Valor de cada unidade hoje (como no extrato)" : "Preço de cada cota/ação hoje", preco, ocupaLinhaToda: true);
        if (MostrarFormulario($"Cotação: {ativo.Nome}", grade,
                () => _contexto.Investimentos().InformarCotacao(ativo.Id, DecimalOpcional(preco.Text), DateTimeOffset.Now), 520))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Arquivar(Ativo ativo)
    {
        _contexto.Investimentos().Arquivar(ativo.Id, !ativo.Arquivado);
        _contexto.NotificarAlteracao();
    }

    private void Excluir(Ativo ativo)
    {
        if (!MostrarConfirmacao("Excluir investimento", $"\"{ativo.Nome}\" será excluído. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Investimento: {ativo.Nome}", () => _contexto.Investimentos().ExcluirAtivo(ativo.Id));
        _contexto.NotificarAlteracao();
    }
}

internal sealed record OperacaoLinha(
    OperacaoInvestimentoId Id, string Data, string Ativo, string Tipo, string TipoClasse, string Quantidade, string Preco, string Valor, string Custos,
    string Imposto, string Resultado, string LinhaClasse, OperacaoInvestimento Origem)
{
    public DateOnly DataOrdenacao => Origem.Data;
    public decimal ValorOrdenacao => Origem.Valor;
}

/// <summary>Compras, vendas, proventos e amortizações. O dinheiro entra e sai da conta da corretora sozinho (no livro-caixa).</summary>
internal sealed class PaginaOperacoes : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<OperacaoLinha> _filtro;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Operações";
    public UIElement Conteudo { get; }

    internal PaginaOperacoes(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por investimento ou tipo", "Nova operação", () => AbrirFormulario(null, null));
        var importarB3 = BotaoSecundario("Importar da B3…", ImportarB3);
        importarB3.ToolTip = "Planilhas \"Negociação\" (compras e vendas) e \"Movimentação\" (dividendos, JCP, rendimentos) da Área do Investidor da B3, em .xlsx.";
        InserirNoCabecalho(direita, 1, importarB3);
        _filtro = new FiltroTabela<OperacaoLinha>(_tabela, l => l.Id, l => $"{l.Ativo} {l.Tipo}",
        [
            new("Este ano", l => l.Origem.Data.Year == Hoje().Year),
            new("Compras", l => l.Origem.Tipo == TipoOperacao.Compra),
            new("Vendas", l => l.Origem.Tipo == TipoOperacao.Venda),
            new("Proventos", l => l.Origem.Tipo is TipoOperacao.Dividendo or TipoOperacao.Jcp or TipoOperacao.Rendimento),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma operação. Registre as compras (com a posição que já tinha, numa compra com a data e o preço médio), vendas e proventos." };
        _filtro.ConectarBusca(busca);

        var contextual = BarraContextual(_tabela,
        [
            ("Editar", () => AbrirFormulario(Selecionada().Origem, null)),
            ("Anexar nota de corretagem", () => AnexarNota(Selecionada().Origem)),
            ("Ver nota", () => ComprovanteApoio.Abrir(_contexto, VinculoOperacao(Selecionada().Origem)))
        ], [("Excluir", () => Excluir(Selecionada()))]);
        Conteudo = TelaComTabela(Titulo, "Compras, vendas, dividendos, JCP, rendimentos e amortizações.", direita,
            _filtro.Barra, _tabela, contextual, BarraResumoTabela(_resumoEsquerda, _resumoDireita), _indicadores);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null, null), () => AbrirFormulario(Selecionada().Origem, null), () => Excluir(Selecionada()));
    }

    public void Atualizar()
    {
        var ano = Hoje().Year;
        var ativos = _contexto.RepositorioAtivo.Listar().ToDictionary(a => a.Id);
        var operacoes = _contexto.RepositorioOperacaoInvestimento.Listar();
        var vendas = _contexto.Investimentos().Carteira(Hoje()).SelectMany(p => p.Vendas).ToDictionary(v => v.Operacao.Id);
        var doAno = operacoes.Where(o => o.Data.Year == ano && ativos.ContainsKey(o.AtivoId)).ToList();
        _resumoEsquerda.Text = $"Em {ano}: proventos {Formatador.TotalComSinal(doAno.Where(o => !o.MexeNaQuantidade && o.Tipo != TipoOperacao.Amortizacao).Select(o => (o.Valor - o.ImpostoRetido, ativos[o.AtivoId].Moeda)))}"
            + $" · resultado das vendas {Formatador.TotalComSinal(vendas.Values.Where(v => v.Operacao.Data.Year == ano).Select(v => (v.Ganho, v.Ativo.Moeda)))}";
        _resumoDireita.Text = $"{operacoes.Count} operação(ões)";
        _indicadores.Mostrar(
            new Indicador($"Proventos em {ano}", Formatador.TotalComSinal(doAno.Where(o => !o.MexeNaQuantidade && o.Tipo != TipoOperacao.Amortizacao).Select(o => (o.Valor - o.ImpostoRetido, ativos[o.AtivoId].Moeda))), "líquidos de IR retido"),
            new Indicador($"Resultado das vendas em {ano}", Formatador.TotalComSinal(vendas.Values.Where(v => v.Operacao.Data.Year == ano).Select(v => (v.Ganho, v.Ativo.Moeda))), "ganho sobre o preço médio"),
            new Indicador($"Operações em {ano}", doAno.Count.ToString(), $"{operacoes.Count} no total"));

        _filtro.AtualizarDados(operacoes.Where(o => ativos.ContainsKey(o.AtivoId)).Select(o =>
        {
            var ativo = ativos[o.AtivoId];
            var moeda = ativo.Moeda;
            var resultado = vendas.TryGetValue(o.Id, out var venda) ? Formatador.Valor(venda.Ganho, moeda) : Formatador.TextoOuTraco(null);
            var classe = o.Tipo switch
            {
                TipoOperacao.Compra => "etiqueta-informativo",
                TipoOperacao.Venda => "etiqueta-aviso",
                _ => "etiqueta-paga"
            };
            return new OperacaoLinha(o.Id, Formatador.Data(o.Data), ativo.Codigo.Length > 0 ? ativo.Codigo : ativo.Nome,
                Formatador.TextoEnum(o.Tipo) + (o.DayTrade ? " · day trade" : string.Empty), classe,
                o.MexeNaQuantidade ? ModuloInvestimentos.Quantidade(o.Quantidade) : Formatador.TextoOuTraco(null),
                o.MexeNaQuantidade ? Formatador.Valor(o.PrecoUnitario, moeda) : Formatador.TextoOuTraco(null), Formatador.Valor(o.Valor, moeda),
                o.Custos > 0 ? Formatador.Valor(o.Custos, moeda) : Formatador.TextoOuTraco(null),
                o.ImpostoRetido > 0 ? Formatador.Valor(o.ImpostoRetido, moeda) : Formatador.TextoOuTraco(null), resultado, "linha-informativa", o);
        }).OrderByDescending(l => l.Origem.Data).ToList());
    }

    private OperacaoLinha Selecionada() => Selecionado<OperacaoLinha>(_tabela, "Selecione uma operação.");

    /// <summary>Lê a planilha da B3, mostra o que é novo (sem repetir o que já foi lançado) e registra na conta da corretora.</summary>
    private void ImportarB3()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Planilha da Área do Investidor da B3",
            Filter = "Planilha do Excel (*.xlsx)|*.xlsx",
            InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var importacao = _contexto.ImportacaoB3();
        IReadOnlyList<string[]> linhas;
        using (var arquivo = System.IO.File.OpenRead(dialogo.FileName))
        {
            linhas = Aplicacao.Financeiro.ImportacaoB3.LerXlsx(arquivo);
        }

        var (operacoes, ignoradas) = Aplicacao.Financeiro.ImportacaoB3.Interpretar(linhas);
        var plano = importacao.Planejar(operacoes, ignoradas);
        if (plano.Novas.Count == 0)
        {
            MostrarInformacao("Nada novo", $"{plano.JaRegistradas} operação(ões) já estavam lançadas; {plano.Ignoradas} linha(s) não são compras, vendas nem proventos.");
            return;
        }

        var novosAtivos = plano.Novas.Where(n => n.Ativo is null).Select(n => $"{n.Operacao.Codigo} ({Formatador.TextoEnum(n.Classe)})").Distinct().ToList();
        var resumo = UiApoio.Texto($"{plano.Novas.Count} operação(ões) nova(s) · {plano.JaRegistradas} já lançada(s) · {plano.Ignoradas} linha(s) ignorada(s)." +
            (novosAtivos.Count > 0 ? $"\nInvestimentos a cadastrar: {string.Join(", ", novosAtivos)} — confira a classe depois em Carteira." : string.Empty),
            12, FontWeights.Normal, (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"]);
        resumo.TextWrapping = TextWrapping.Wrap;
        var conta = FinancasApoio.ComboContas(_contexto, null, filtro: c => !c.EhCartao);
        var titular = FinancasApoio.ComboTitulares(_contexto, null);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "O que entra", resumo, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Conta da corretora *", conta);
        AdicionarCampo(grade, 1, 1, "Titular", titular);
        var registradas = 0;
        if (MostrarFormulario("Importar da B3", grade, () =>
                registradas = importacao.Executar(plano, FinancasApoio.ContaObrigatoria(conta, "escolha a conta da corretora."), FinancasApoio.TitularEscolhido(titular)), 620))
        {
            _contexto.NotificarAlteracao();
            MostrarInformacao("Importação concluída", $"{registradas} operação(ões) registrada(s).");
        }
    }

    private static Dominio.Documento.VinculoDocumento VinculoOperacao(OperacaoInvestimento operacao) =>
        new(Dominio.Documento.TipoVinculoDocumento.OperacaoInvestimento, operacao.Id.Valor);

    /// <summary>A nota de corretagem (ou o informe) da operação, guardada com o titular do investimento.</summary>
    private void AnexarNota(OperacaoInvestimento operacao)
    {
        var ativo = _contexto.RepositorioAtivo.Listar().FirstOrDefault(a => a.Id == operacao.AtivoId);
        ComprovanteApoio.Anexar(_contexto, ativo?.TitularId, VinculoOperacao(operacao),
            $"{Formatador.TextoEnum(operacao.Tipo)} {ativo?.Codigo ?? ativo?.Nome} {Formatador.Data(operacao.Data)}");
    }

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Data", nameof(OperacaoLinha.Data), new DataGridLength(96), nameof(OperacaoLinha.DataOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Investimento", nameof(OperacaoLinha.Ativo), Estrela(1.3), 120, estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Tipo", nameof(OperacaoLinha.Tipo), nameof(OperacaoLinha.TipoClasse), new DataGridLength(130)));
        var quantidade = TabelaApoio.ColunaNumero("Qtde.", nameof(OperacaoLinha.Quantidade), new DataGridLength(90));
        _tabela.Columns.Add(quantidade);
        var preco = TabelaApoio.ColunaNumero("Preço", nameof(OperacaoLinha.Preco), new DataGridLength(100));
        _tabela.Columns.Add(preco);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Valor", nameof(OperacaoLinha.Valor), new DataGridLength(120), nameof(OperacaoLinha.ValorOrdenacao)));
        var custos = TabelaApoio.ColunaNumero("Custos", nameof(OperacaoLinha.Custos), new DataGridLength(90));
        _tabela.Columns.Add(custos);
        var imposto = TabelaApoio.ColunaNumero("IR retido", nameof(OperacaoLinha.Imposto), new DataGridLength(90));
        _tabela.Columns.Add(imposto);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Resultado", nameof(OperacaoLinha.Resultado), new DataGridLength(110)));
        TabelaApoio.ColunasOpcionais(_tabela, imposto, custos, preco, quantidade);
        TabelaApoio.ConfigurarLinhas<OperacaoLinha>(_tabela, l => l.LinhaClasse, null, l => AbrirFormulario(l.Origem, null));
    }

    internal void AbrirFormulario(OperacaoInvestimento? operacao, AtivoId? ativoInicial)
    {
        var ativos = _contexto.RepositorioAtivo.Listar().Where(a => !a.Arquivado || a.Id == operacao?.AtivoId)
            .Select(a => new ItemValor<AtivoId>(a.Id, a.Codigo.Length > 0 ? $"{a.Codigo} · {a.Nome}" : a.Nome)).ToList();
        if (ativos.Count == 0)
        {
            throw new InvalidOperationException("cadastre primeiro o investimento na aba Carteira.");
        }

        var alvo = operacao?.AtivoId ?? ativoInicial;
        var ativo = ApoioFichas.ComboItens(ativos, id => id == alvo);
        var tipo = Combo(operacao?.Tipo ?? TipoOperacao.Compra);
        var data = DataPicker(operacao?.Data ?? Hoje());
        var quantidade = CampoTexto("Ex.: 100 ou 0,005", operacao is { MexeNaQuantidade: true } ? ModuloInvestimentos.Quantidade(operacao.Quantidade) : null);
        var valor = CampoTexto("Total (quantidade × preço) ou valor recebido", TextoValor(operacao?.Valor));
        var custos = CampoTexto("Corretagem, emolumentos, taxas", TextoValor(operacao?.Custos ?? 0));
        var imposto = CampoTexto("JCP 15%, IR da renda fixa, dedo-duro", TextoValor(operacao?.ImpostoRetido ?? 0));
        var dayTrade = CaixaMarcacao("Day trade (comprou e vendeu no mesmo dia)", operacao?.DayTrade ?? false);
        var observacao = CampoTexto("Opcional", operacao?.Observacao);

        void AjustarTipo()
        {
            var escolhido = ValorEnum<TipoOperacao>(tipo);
            quantidade.IsEnabled = escolhido is TipoOperacao.Compra or TipoOperacao.Venda;
            dayTrade.IsEnabled = quantidade.IsEnabled;
            imposto.IsEnabled = escolhido != TipoOperacao.Compra;
        }

        tipo.SelectionChanged += (_, _) => AjustarTipo();
        AjustarTipo();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Investimento *", ativo, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Operação *", tipo);
        AdicionarCampo(grade, 1, 1, "Data *", data);
        AdicionarCampo(grade, 2, 0, "Quantidade *", quantidade);
        AdicionarCampo(grade, 2, 1, "Valor total *", valor);
        AdicionarCampo(grade, 3, 0, "Custos", custos);
        AdicionarCampo(grade, 3, 1, "Imposto retido na fonte", imposto);
        AdicionarCampo(grade, 4, 0, "Tipo de operação", dayTrade, ocupaLinhaToda: true);
        AdicionarCampo(grade, 5, 0, "Observação", observacao, ocupaLinhaToda: true);

        var salvou = MostrarFormulario(operacao is null ? "Nova operação" : "Editar operação", grade, () =>
        {
            var escolhido = ValorEnum<TipoOperacao>(tipo);
            var comando = new OperacaoComando(ApoioFichas.ValorItem<AtivoId>(ativo, "escolha o investimento"), escolhido, DataObrigatoria(data, "data"),
                escolhido is TipoOperacao.Compra or TipoOperacao.Venda ? DecimalOpcional(quantidade.Text) ?? throw new ArgumentException("informe a quantidade.") : 0,
                DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor."), DecimalOpcional(custos.Text) ?? 0,
                DecimalOpcional(imposto.Text) ?? 0, dayTrade.IsChecked == true, observacao.Text);
            if (operacao is null)
            {
                _contexto.Investimentos().RegistrarOperacao(comando);
            }
            else
            {
                _contexto.Investimentos().EditarOperacao(operacao.Id, comando);
            }
        }, 620);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Excluir(OperacaoLinha linha)
    {
        if (!MostrarConfirmacao("Excluir operação", $"A operação {linha.Tipo} de {linha.Ativo} ({linha.Valor}, {linha.Data}) será excluída. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Operação: {linha.Tipo} de {linha.Ativo} ({linha.Data})", () => _contexto.Investimentos().ExcluirOperacao(linha.Id));
        _contexto.NotificarAlteracao();
    }
}

internal sealed record ApuracaoLinha(
    DateOnly Id, string Mes, string VendasAcoes, string Comum, string DayTrade, string Fii, string Cripto, string Imposto, string IrRetido, string Darf,
    string Vencimento, string Status, string StatusClasse, string LinhaClasse, ApuracaoMes Origem)
{
    public decimal DarfOrdenacao => Origem.Darf6015 + Origem.Darf4600;
}

/// <summary>Imposto de renda dos investimentos: apuração mês a mês (DARF 6015 e 4600), prejuízos a compensar e o relatório
/// para a declaração.</summary>
internal sealed class PaginaImpostoRenda : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<ApuracaoLinha> _filtro;
    private readonly ComboBox _ano;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Imposto de renda";
    public UIElement Conteudo { get; }

    internal PaginaImpostoRenda(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var anos = Enumerable.Range(0, 6).Select(i => Hoje().Year - i).Select(a => new ItemValor<int>(a, a.ToString(CultureInfo.InvariantCulture))).ToList();
        _ano = ApoioFichas.ComboItens(anos, a => a == Hoje().Year);
        System.Windows.Automation.AutomationProperties.SetName(_ano, "Ano");
        _ano.Width = 90;
        _ano.ToolTip = "Ano-calendário";
        _ano.SelectionChanged += (_, _) => Atualizar();
        var relatorio = BotaoPrimarioCriacao("Relatório para o IRPF", () => RelatorioIrpfApoio.Gerar(_contexto), comSinalMais: false);
        var direita = UiApoio.Linha(10, _ano, relatorio);

        _filtro = new FiltroTabela<ApuracaoLinha>(_tabela, l => l.Id, l => l.Mes,
        [
            new("Todos os meses", _ => true),
            new("Com vendas", l => l.Origem.TemMovimento),
            new("Com DARF", l => l.DarfOrdenacao > 0)
        ]) { TextoSemRegistros = "Nenhuma venda de ações, ETFs, BDRs, FIIs ou cripto neste ano — nada a apurar mês a mês. Proventos e renda fixa vão para o relatório do IRPF." };

        Conteudo = TelaComTabela(Titulo, "Apuração mensal da renda variável e o DARF de cada mês.", direita,
            _filtro.Barra, _tabela, new Border(), BarraResumoTabela(_resumoEsquerda, _resumoDireita), _indicadores);
    }

    public void Atualizar()
    {
        var ano = _ano.SelectedItem is ItemValor<int> item ? item.Valor : Hoje().Year;
        var resumo = _contexto.Investimentos().ResumoIr(ano);
        var hoje = Hoje();
        string R(decimal valor) => Formatador.Valor(valor, ApoioFichas.MoedaPadrao);
        string Resultado(ApuracaoMes mes, GrupoIr grupo) =>
            mes.Grupos.FirstOrDefault(g => g.Grupo == grupo) is { } g && (g.Vendas > 0 || g.Resultado != 0) ? R(g.Resultado) : Formatador.TextoOuTraco(null);

        _resumoEsquerda.Text = $"DARF no ano {R(resumo.Meses.Sum(m => m.Darf6015 + m.Darf4600))} · isentos {R(resumo.GanhoIsentoAcoes)}";
        _resumoDireita.Text = $"A compensar: comum {R(resumo.PrejuizoComum)} · DT {R(resumo.PrejuizoDayTrade)} · FII {R(resumo.PrejuizoFii)}";
        var proximoDarf = resumo.Meses.Where(m => m.Darf6015 + m.Darf4600 > 0 && m.Vencimento >= hoje).MinBy(m => m.Vencimento);
        _indicadores.Mostrar(
            new Indicador("DARF no ano", R(resumo.Meses.Sum(m => m.Darf6015 + m.Darf4600)),
                proximoDarf is null ? "nada a pagar pela frente" : $"próximo vence {Formatador.Prazo(proximoDarf.Vencimento, hoje)}", proximoDarf is null ? null : "StatusAviso"),
            new Indicador("Ganhos isentos", R(resumo.GanhoIsentoAcoes), "vendas de ações até R$ 20 mil no mês",
                Dica: "Ganho em ações (fora day trade) é isento de IR quando o total vendido no mês não passa de R$ 20 mil. Vai na declaração como rendimento isento."),
            new Indicador("Prejuízo a compensar", R(resumo.PrejuizoComum + resumo.PrejuizoDayTrade + resumo.PrejuizoFii),
                $"comum {R(resumo.PrejuizoComum)} · DT {R(resumo.PrejuizoDayTrade)} · FII {R(resumo.PrejuizoFii)}",
                Dica: "Prejuízos abatem lucros futuros do mesmo tipo (comum, day trade ou FII), sem prazo para acabar."));
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        _filtro.AtualizarDados(resumo.Meses.Select(m =>
        {
            var darf = m.Darf6015 + m.Darf4600;
            var (status, classe, linha) = darf > 0 ? (m.Vencimento < hoje ? ("Venceu", "etiqueta-vencida", "linha-perigo") : ("A pagar", "etiqueta-a-vencer", "linha-aviso"))
                : m.AcumuladoParaProximo > 0 ? ("Abaixo de R$ 10", "etiqueta-informativo", "linha-informativa")
                : m.GanhoIsentoAcoes > 0 || m.GanhoIsentoCripto > 0 ? ("Isento", "etiqueta-em-dia", "linha-ok")
                : m.TemMovimento ? ("Sem imposto", "etiqueta-em-dia", "linha-ok")
                : ("Sem vendas", "etiqueta-arquivado", "linha-neutra");
            var nomeMes = m.Mes.ToString("MMMM", cultura);
            return new ApuracaoLinha(m.Mes, char.ToUpperInvariant(nomeMes[0]) + nomeMes[1..], m.VendasAcoes > 0 ? R(m.VendasAcoes) : Formatador.TextoOuTraco(null),
                Resultado(m, GrupoIr.Comum), Resultado(m, GrupoIr.DayTrade), Resultado(m, GrupoIr.Fii), Resultado(m, GrupoIr.Cripto),
                R(m.ImpostoRendaVariavel + m.Darf4600), m.IrRetido > 0 ? R(m.IrRetido) : Formatador.TextoOuTraco(null), darf > 0 ? R(darf) : Formatador.TextoOuTraco(null),
                darf > 0 ? Formatador.Data(m.Vencimento) : Formatador.TextoOuTraco(null), status, classe, linha, m);
        }).ToList());
    }

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Mês", nameof(ApuracaoLinha.Mes), Estrela(1), 90, estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(ApuracaoLinha.Status), nameof(ApuracaoLinha.StatusClasse), new DataGridLength(120)));
        var vendas = TabelaApoio.ColunaNumero("Vendas ações", nameof(ApuracaoLinha.VendasAcoes), new DataGridLength(110));
        _tabela.Columns.Add(vendas);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Comum", nameof(ApuracaoLinha.Comum), new DataGridLength(105)));
        var dayTrade = TabelaApoio.ColunaNumero("Day trade", nameof(ApuracaoLinha.DayTrade), new DataGridLength(100));
        _tabela.Columns.Add(dayTrade);
        var fii = TabelaApoio.ColunaNumero("FII", nameof(ApuracaoLinha.Fii), new DataGridLength(100));
        _tabela.Columns.Add(fii);
        var cripto = TabelaApoio.ColunaNumero("Cripto", nameof(ApuracaoLinha.Cripto), new DataGridLength(100));
        _tabela.Columns.Add(cripto);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Imposto", nameof(ApuracaoLinha.Imposto), new DataGridLength(100)));
        var retido = TabelaApoio.ColunaNumero("IR retido", nameof(ApuracaoLinha.IrRetido), new DataGridLength(90));
        _tabela.Columns.Add(retido);
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("DARF", nameof(ApuracaoLinha.Darf), new DataGridLength(100), nameof(ApuracaoLinha.DarfOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vence", nameof(ApuracaoLinha.Vencimento), new DataGridLength(96)));
        TabelaApoio.ColunasOpcionais(_tabela, retido, cripto, dayTrade, vendas, fii);
        TabelaApoio.ConfigurarLinhas<ApuracaoLinha>(_tabela, l => l.LinhaClasse);
    }
}
