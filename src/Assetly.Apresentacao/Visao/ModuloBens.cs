using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Leitura;
using Assetly.Apresentacao.Leitura;
using Assetly.Dominio.Alerta;
using Assetly.Dominio.Bem;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed class ModuloBens : IModulo, IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<BemLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();
    private int _contador;

    public string Titulo => "Bens";
    public string Descricao => "Inventário e status";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador => _contador;

    internal ModuloBens(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Nome, marca, nº de série…", "Novo bem", () => AbrirDialogoBem(null));

        _filtro = new FiltroTabela<BemLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Tipo} {l.Responsavel} {l.Observacoes} {l.Origem.Inventario.Marca} {l.Origem.Inventario.Modelo} " +
            $"{l.Origem.Inventario.NumeroSerie} {l.Origem.Inventario.Loja} {l.Origem.Inventario.Localizacao} {Aplicacao.CasoDeUso.Impressos.CodigoEtiqueta(l.Id)}",
        [
            new("Todos", _ => true),
            new("Ativos", l => l.Origem.Status == StatusBem.Ativo),
            new("Em manutenção", l => l.Origem.Status == StatusBem.EmManutencao),
            new("Arquivados", l => l.Origem.Status == StatusBem.Arquivado),
            new("Descartados", l => l.Origem.Status == StatusBem.Descartado)
        ]) { TextoSemRegistros = "Nenhum bem cadastrado. Clique em \"Novo bem\" ou use \"Importar planilha…\" para trazer vários de uma vez.", Contados = "bens" };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Bens", "Tudo o que você possui, com nota fiscal, garantia, manutenção e documentos.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores,
        [
            ("Importar nota fiscal eletrônica (XML)…", () => ImportacaoApoio.ImportarNotaXml(_contexto), true),
            ("Importar planilha de bens (CSV)…", () => ImportacaoApoio.ImportarCsvBens(_contexto), true),
            ("", null, true),
            ("Imprimir inventário para o seguro…", () =>
                ImpressaoApoio.Imprimir(ImpressaoApoio.Inventario(_contexto.Impressos().Inventario(ContextoApoio.Hoje())), "Inventário"), true),
            ("Imprimir etiquetas com QR dos bens em uso…", () => ImprimirEtiquetas(null), true),
            ("", null, true),
            ("Lixeira…", () => LixeiraDialogo.Mostrar(_contexto), true)
        ], "Arquivados e descartados não entram no patrimônio. Ctrl+Z desfaz a última exclusão.");

        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogoBem(null),
            () => AbrirDialogoBem(SelecionadoAtual().Origem),
            () => ExcluirBem(SelecionadoAtual().Origem));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var bens = _contexto.ListarBens().Executar();
        _contador = bens.Count(b => b.Tipo != TipoBem.Pessoa);
        _filtro.AtualizarDados(ConstruirLinhas(bens));
    }

    private BemLinha SelecionadoAtual() => Selecionado<BemLinha>(_tabela, "Selecione um bem.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Bem", Estrela(1)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(BemLinha.Status), nameof(BemLinha.StatusClasse), new DataGridLength(160)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Vale hoje", nameof(BemLinha.ValeHoje), new DataGridLength(160), nameof(BemLinha.ValeHojeOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Comprado em", nameof(BemLinha.Compra), new DataGridLength(120), nameof(BemLinha.CompraOrdenacao)));
        TabelaApoio.ConfigurarLinhas<BemLinha>(_tabela, l => l.LinhaClasse, l => MenuContextoBem(l.Origem),
            aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l.Origem)));
    }

    private IReadOnlyList<BemLinha> ConstruirLinhas(IReadOnlyList<Bem> bens)
    {
        var itens = bens.Where(b => b.Tipo != TipoBem.Pessoa).ToList();
        var ativos = itens.Count(b => b.Status == StatusBem.Ativo);
        var emManutencao = itens.Count(b => b.Status == StatusBem.EmManutencao);
        var emUso = itens.Where(b => b.Status is StatusBem.Ativo or StatusBem.EmManutencao);
        var hoje = ContextoApoio.Hoje();
        var patrimonio = _contexto.CalcularPatrimonio().Executar(hoje);
        var bensSemNota = _contexto.ListarAlertas().Executar().Where(a => a.EstaAcionavel() && a.Tipo == TipoAlerta.DocumentoAusente).Select(a => a.BemId).ToHashSet();
        var semNota = bensSemNota.Count;
        var foraDeUso = itens.Count - ativos - emManutencao;
        _indicadores.Mostrar(
            new Indicador("Em uso", (ativos + emManutencao).ToString(), $"{emManutencao} em manutenção · {foraDeUso} fora de uso", emManutencao > 0 ? "StatusAviso" : null),
            new Indicador("Pagos", Formatador.Total(emUso.Select(b => b.PrecoCompra)), patrimonio.SemPreco > 0 ? $"{patrimonio.SemPreco} sem preço de compra" : "preço de compra somado"),
            new Indicador("Valem hoje", patrimonio.ValorAtual.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")),
                patrimonio.ValorCompra == 0 ? "—" : $"{1 - patrimonio.PercentualDepreciado:P0} da compra · depreciação {Formatador.Reais(patrimonio.Depreciacao)}",
                Dica: "Depreciação linear por tipo de bem, ou o valor informado/tabela FIPE quando houver. O detalhamento está em Patrimônio."),
            new Indicador("Sem nota fiscal", semNota.ToString(), semNota == 0 ? "todos com nota" : "a nota prova a compra e aciona a garantia", semNota > 0 ? "StatusAviso" : null));
        var nomes = bens.ToDictionary(b => b.Id, b => b.Nome.Valor);
        var fotos = _contexto.Impressos().Fotos();

        // As pessoas da família (tipo Pessoa) moram em Configurações › Pessoas da família: não são itens do inventário.
        return itens.Select(bem => new BemLinha(
            bem.Id,
            bem.Nome.Valor,
            Formatador.TextoEnum(bem.Tipo),
            Formatador.TextoEnum(bem.Status),
            Formatador.ClasseEtiqueta(bem.Status),
            ClasseLinha(bem.Status),
            Formatador.Data(bem.CompradoEm),
            Formatador.Dinheiro(bem.PrecoCompra),
            bem.ResponsavelId is { } responsavel && nomes.TryGetValue(responsavel, out var nomeResponsavel) ? nomeResponsavel : string.Empty,
            bem.Observacoes,
            bem)
        {
            Foto = MiniaturaApoio.Carregar(fotos.GetValueOrDefault(bem.Id)),
            Icone = TabelaApoio.IconeDeLista(IconeDoBem(bem)),
            // "Veículo · Titular demo" e, em âmbar, " · sem nota fiscal".
            Detalhe = bem.ResponsavelId is { } dono && nomes.TryGetValue(dono, out var nomeDono)
                ? $"{Formatador.TextoEnum(bem.Tipo)} · {nomeDono}" : Formatador.TextoEnum(bem.Tipo),
            Falta = bensSemNota.Contains(bem.Id) ? " · sem nota fiscal" : string.Empty,
            ValeHoje = Formatador.Dinheiro(Depreciacao.ValorEstimado(bem, hoje)),
            ValeHojeOrdenacao = Depreciacao.ValorEstimado(bem, hoje)?.Valor
        }).ToList();
    }

    /// <summary>Ícone Lucide do tile do bem: pelo tipo, e pelo nome quando o tipo é largo (veículo de duas rodas).</summary>
    internal static string IconeDoBem(Bem bem) => bem.Tipo switch
    {
        _ when Tem(bem, "ar-condicionado") || Tem(bem, "ar condicionado") => "air-vent",
        TipoBem.Eletronico when Tem(bem, "câmera") || Tem(bem, "camera") => "camera",
        TipoBem.Eletronico when Tem(bem, "monitor") || Tem(bem, " tv") || Tem(bem, "televis") => "monitor",
        TipoBem.Eletronico when Tem(bem, "celular") || Tem(bem, "smartphone") => "smartphone",
        TipoBem.Veiculo when bem.Nome.Valor.Contains("bicicleta", StringComparison.OrdinalIgnoreCase) || bem.Nome.Valor.Contains("bike", StringComparison.OrdinalIgnoreCase) => "bike",
        TipoBem.Veiculo => "car",
        TipoBem.Imovel => "building-2",
        TipoBem.Eletronico => "laptop",
        TipoBem.Eletrodomestico => "refrigerator",
        TipoBem.Ferramenta => "drill",
        TipoBem.Movel => "sofa",
        TipoBem.Pessoa => "user",
        _ => "package"
    };

    private static bool Tem(Bem bem, string trecho) => bem.Nome.Valor.Contains(trecho, StringComparison.OrdinalIgnoreCase);

    private static string ClasseLinha(StatusBem status) => status switch
    {
        StatusBem.Ativo => "linha-ok",
        StatusBem.EmManutencao => "linha-aviso",
        StatusBem.Descartado => "linha-arquivada",
        StatusBem.Arquivado => "linha-arquivada",
        _ => "linha-neutra"
    };

    internal ContextMenu MenuContextoBem(Bem bem)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogoBem(bem)));
        menu.Items.Add(ItemMenu("Abrir ficha", () => AbrirFicha(bem)));
        menu.Items.Add(ItemMenu("Imprimir ficha (seguro, boletim de ocorrência)…", () => ImprimirFicha(bem), bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(ItemMenu("Imprimir etiqueta com QR…", () => ImprimirEtiquetas([bem.Id]), bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu(bem.Status == StatusBem.Arquivado ? "Desarquivar (ativar)" : "Ativar", () => AlterarStatusBem(bem, StatusBem.Ativo),
            bem.Status is not (StatusBem.Ativo or StatusBem.Descartado)));
        menu.Items.Add(ItemMenu("Marcar em manutenção", () => AlterarStatusBem(bem, StatusBem.EmManutencao),
            bem.Status is StatusBem.Ativo && bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Histórico de alterações…", () =>
            HistoricoDialogo.Mostrar(_contexto, $"Histórico: {bem.Nome.Valor}", _contexto.RepositorioHistorico.Listar(bem: bem.Id))));
        menu.Items.Add(ItemMenu("Registrar venda…", () => RegistrarVenda(bem), bem.Status != StatusBem.Descartado && bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(ItemMenu("Arquivar", () => AlterarStatusBem(bem, StatusBem.Arquivado),
            bem.Status is StatusBem.Ativo or StatusBem.EmManutencao && bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(ItemMenu("Descartar", () => AlterarStatusBem(bem, StatusBem.Descartado), bem.Status != StatusBem.Descartado && bem.Tipo != TipoBem.Pessoa));
        menu.Items.Add(ItemMenu("Excluir…", () => ExcluirBem(bem)));
        return menu;
    }

    /// <summary>Venda do bem: sai de uso (descartado), entra no relatório do IR (ganho de capital, "Bens e Direitos" do ano) e,
    /// se quiser, a receita entra nas Finanças.</summary>
    private void RegistrarVenda(Bem bem)
    {
        var data = DataPicker(ContextoApoio.Hoje());
        var valor = CampoTexto("Valor recebido", string.Empty, Entrada.Dinheiro);
        var conta = FinancasApoio.ComboContas(_contexto, _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao, "(não lançar nas Finanças)", c => !c.EhCartao);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Vendido em *", data);
        AdicionarCampo(grade, 0, 1, "Valor da venda *", valor);
        AdicionarCampo(grade, 1, 0, "Receita na conta", conta, ocupaLinhaToda: true);
        if (!MostrarFormulario($"Registrar venda: {bem.Nome.Valor}", grade, () =>
            {
                var dia = DataObrigatoria(data, "venda");
                var total = DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor da venda.");
                _contexto.GanhoCapital().RegistrarVenda(bem.Id, dia, total, ContextoApoio.Hoje());
                if (FinancasApoio.ContaEscolhida(conta) is { } destino)
                {
                    _contexto.Lancamentos().Registrar(new Aplicacao.Financeiro.LancamentoComando(Dominio.Financeiro.TipoLancamento.Receita, destino, null, total, dia, dia,
                        $"Venda: {bem.Nome.Valor}", Dominio.Financeiro.CategoriasPadrao.Id(Dominio.Financeiro.CategoriasPadrao.VendaBens), Bem: bem.Id));
                }
            }, 560))
        {
            return;
        }

        _contexto.NotificarAlteracao();
        var ganho = _contexto.GanhoCapital().DoAno(ValorData(data)!.Value.Year).FirstOrDefault(g => g.Bem == bem.Nome.Valor);
        if (ganho is { Imposto: > 0 })
        {
            MostrarInformacao("Ganho de capital", $"Ganho de {Formatador.Valor(ganho.Ganho, "BRL")}: imposto estimado de {Formatador.Valor(ganho.Imposto, "BRL")}, DARF " +
                $"{Aplicacao.CasoDeUso.GanhoCapital.CodigoDarf} até {Formatador.Data(ganho.Vencimento)}. Confira no programa GCAP da Receita.");
        }
    }

    private void ImprimirFicha(Bem bem) =>
        ImpressaoApoio.Imprimir(ImpressaoApoio.Ficha(_contexto.Impressos().Ficha(bem.Id, ContextoApoio.Hoje())), $"Ficha — {bem.Nome.Valor}");

    /// <summary>Etiquetas dos bens dados, ou de todos os em uso (ativos e em manutenção).</summary>
    private void ImprimirEtiquetas(IReadOnlyCollection<BemId>? bens)
    {
        var emUso = _contexto.ListarBens().Executar().Where(b => b.Status is StatusBem.Ativo or StatusBem.EmManutencao).Select(b => b.Id).ToHashSet();
        var itens = _contexto.Impressos().Inventario(ContextoApoio.Hoje()).Comodos.SelectMany(c => c.Itens)
            .Where(i => bens?.Contains(i.Id) ?? emUso.Contains(i.Id)).OrderBy(i => i.Nome, StringComparer.CurrentCulture).ToList();
        if (itens.Count == 0)
        {
            throw new InvalidOperationException("nenhum bem para etiquetar.");
        }

        ImpressaoApoio.Imprimir(ImpressaoApoio.Etiquetas(itens), "Etiquetas");
    }

    private static MenuItem ItemMenu(string texto, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, IsEnabled = habilitado };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    /// <summary>Garantia legal de produto durável (CDC, art. 26, II).</summary>
    private const int GarantiaLegalDias = 90;

    internal void AbrirDialogoBem(Bem? bem, TipoBem tipoNovo = TipoBem.Eletronico)
    {
        var nome = CampoTexto("Nome", bem?.Nome.Valor ?? string.Empty);
        var tipo = Combo(bem?.Tipo ?? tipoNovo);
        var compradoEm = DataPicker(bem?.CompradoEm);
        var preco = CampoTexto("Preço (ex.: 1.234,56)", TextoValor(bem?.PrecoCompra?.Valor), Entrada.Dinheiro);
        var moeda = ComboMoeda(bem?.PrecoCompra?.CodigoMoeda ?? bem?.ValorInformado?.CodigoMoeda);
        var observacoes = AreaTexto(bem?.Observacoes ?? string.Empty);
        var responsavel = ComboResponsavel(bem);
        var inventario = bem?.Inventario ?? InventarioBem.Vazio;
        var marca = CampoTexto("Marca", inventario.Marca);
        var modelo = CampoTexto("Modelo", inventario.Modelo);
        var numeroSerie = CampoTexto("Número de série (etiqueta do produto ou nota)", inventario.NumeroSerie);
        var localizacao = CampoTexto("Onde fica (cômodo, endereço, garagem...)", inventario.Localizacao);
        var loja = CampoTexto("Loja onde foi comprado", inventario.Loja);
        var valorAtual = CampoTexto("Valor de hoje (avaliação, tabela FIPE...). Vazio = estimar pela depreciação", TextoValor(bem?.ValorInformado?.Valor), Entrada.Dinheiro);
        var avaliadoEm = DataPicker(bem?.ValorInformado is null ? null : bem.ValorInformadoEm);
        var taxa = CampoTexto("Depreciação própria em % ao ano. Vazio = a padrão do tipo", TextoValor(bem?.TaxaDepreciacao * 100), Entrada.Numero);
        string? imagemNota = null;
        DadosNotaFiscal? dadosNota = null;
        var situacaoNota = UiApoio.Texto("Foto ou imagem escaneada da nota: lê o QR Code da NFC-e e o texto impresso (OCR do Windows, sem internet) e preenche data e valor.",
            11.5, FontWeights.Normal, (System.Windows.Media.Brush)Application.Current.Resources["TextMuted"]);
        situacaoNota.TextWrapping = TextWrapping.Wrap;
        var lerNota = BotaoSecundario("Preencher pela nota (foto)…", () =>
        {
            var caminho = SelecionarImagem();
            if (caminho is null)
            {
                return;
            }

            var cursor = System.Windows.Input.Mouse.OverrideCursor;
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            LeituraImagemNota leitura;
            try
            {
                leitura = LeitorNotaImagem.Ler(caminho, ContextoApoio.Hoje());
            }
            finally
            {
                System.Windows.Input.Mouse.OverrideCursor = cursor;
            }

            imagemNota = caminho;
            dadosNota = leitura.Dados;
            if (leitura.Dados.Emissao is { } emissao)
            {
                compradoEm.SelectedDate = emissao.ToDateTime(TimeOnly.MinValue);
            }

            if (leitura.Dados.ValorTotal is { } total)
            {
                preco.Text = TextoValor(total);
                EscolherMoeda(moeda, "BRL");
            }

            situacaoNota.Text = LeitorNotaImagem.Descrever(leitura) + " A imagem será anexada como nota fiscal ao salvar.";
        });
        var dadosPessoa = bem is null ? null : _contexto.Familia().Dados(bem.Id);
        var cpf = CampoTexto("CPF (para o IR de dependentes e de saúde)", dadosPessoa?.Cpf is { Length: 11 } c ? Dominio.Compartilhado.CpfCnpj.Formatar(c) : string.Empty, Entrada.CpfCnpj);
        var nascimento = DataPicker(dadosPessoa?.Nascimento);
        var parentesco = CampoTexto("Titular, cônjuge, filho(a), pai, mãe...", dadosPessoa?.Parentesco);
        var dependente = CaixaMarcacao("Dependente no Imposto de Renda", dadosPessoa?.DependenteIr ?? false);
        var secaoPessoa = new StackPanel();
        var gradePessoa = GradeFormulario();
        AdicionarCampo(gradePessoa, 0, 0, "CPF", cpf);
        AdicionarCampo(gradePessoa, 0, 1, "Nascimento", nascimento);
        AdicionarCampo(gradePessoa, 1, 0, "Parentesco", parentesco);
        AdicionarCampo(gradePessoa, 1, 1, "Imposto de Renda", dependente);
        secaoPessoa.Children.Add(gradePessoa);
        // O bloco inteiro (rótulo + campos) aparece só para o tipo Pessoa.
        void AjustarPessoa() => ((secaoPessoa.Parent as UIElement) ?? secaoPessoa).Visibility =
            ValorEnum<TipoBem>(tipo) == TipoBem.Pessoa ? Visibility.Visible : Visibility.Collapsed;
        tipo.SelectionChanged += (_, _) => AjustarPessoa();
        AjustarPessoa();
        var garantiaLegal = CaixaMarcacao($"Registrar a garantia legal de {GarantiaLegalDias} dias (Código de Defesa do Consumidor) a partir da compra", true);
        garantiaLegal.ToolTip = "Todo produto durável tem 90 dias de garantia legal, mesmo sem garantia do fabricante. Só vale com a data de compra.";
        garantiaLegal.Visibility = bem is null ? Visibility.Visible : Visibility.Collapsed;
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Nome *", nome, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 1, "Responsável (modo família)", responsavel);
        AdicionarCampo(grade, 2, 0, "Marca", marca);
        AdicionarCampo(grade, 2, 1, "Modelo", modelo);
        AdicionarCampo(grade, 3, 0, "Número de série", numeroSerie);
        AdicionarCampo(grade, 3, 1, "Localização", localizacao);
        AdicionarCampo(grade, 4, 0, "Dados da pessoa", secaoPessoa, ocupaLinhaToda: true);
        AjustarPessoa();
        AdicionarSecao(grade, 5, "Compra");
        AdicionarCampo(grade, 6, 0, "Data de compra", compradoEm);
        AdicionarCampo(grade, 6, 1, "Preço de compra", preco);
        AdicionarCampo(grade, 7, 0, "Moeda", moeda);
        AdicionarCampo(grade, 7, 1, "Loja", loja);
        AdicionarCampo(grade, 8, 0, "Nota fiscal", UiApoio.Coluna(6, lerNota, situacaoNota, garantiaLegal), ocupaLinhaToda: true);
        AdicionarSecao(grade, 9, "Valor atual (opcional)");
        AdicionarCampo(grade, 10, 0, "Valor atual informado", valorAtual);
        AdicionarCampo(grade, 10, 1, "Avaliado em (vazio = hoje)", avaliadoEm);
        AdicionarCampo(grade, 11, 0, "Depreciação própria (% ao ano)", taxa);
        AdicionarCampo(grade, 12, 0, "Observações", observacoes, ocupaLinhaToda: true);
        lerNota.HorizontalAlignment = HorizontalAlignment.Left;

        var salvou = MostrarFormulario(bem is null ? "Novo bem" : "Editar bem", grade, () =>
        {
            var compradoEmValor = ValorData(compradoEm);
            var precoValor = DecimalOpcional(preco.Text);
            var moedaValor = MoedaEscolhida(moeda);
            var responsavelValor = (responsavel.SelectedItem as ItemResponsavel)?.Pessoa?.Id;
            var inventarioValor = new InventarioBem(marca.Text, modelo.Text, numeroSerie.Text, loja.Text, localizacao.Text);
            var valorAtualValor = DecimalOpcional(valorAtual.Text);
            var taxaValor = DecimalOpcional(taxa.Text) / 100;
            var salvo = bem is null
                ? _contexto.CadastrarBem().Executar(new CadastrarBemComando(nome.Text, ValorEnum<TipoBem>(tipo), compradoEmValor, precoValor, moedaValor,
                    observacoes.Text, responsavelValor, inventarioValor, valorAtualValor, ValorData(avaliadoEm), taxaValor))
                : _contexto.EditarBem().Executar(new EditarBemComando(bem.Id, nome.Text, ValorEnum<TipoBem>(tipo), compradoEmValor, precoValor, moedaValor,
                    observacoes.Text, responsavelValor, inventarioValor, valorAtualValor, ValorData(avaliadoEm), taxaValor));
            if (salvo.Tipo == TipoBem.Pessoa)
            {
                _contexto.Familia().SalvarDados(new Aplicacao.Repositorio.DadosPessoa(salvo.Id, cpf.Text, ValorData(nascimento), parentesco.Text,
                    dependente.IsChecked == true), ContextoApoio.Hoje());
            }

            if (bem is null && garantiaLegal.IsChecked == true && compradoEmValor is { } compra && salvo.Tipo is not (TipoBem.Pessoa or TipoBem.Imovel))
            {
                _contexto.RegistrarGarantia().Executar(new RegistrarGarantiaComando(salvo.Id, Dominio.Garantia.TipoGarantia.Legal,
                    loja.Text.Length > 0 ? loja.Text : "Código de Defesa do Consumidor", compra, compra.AddDays(GarantiaLegalDias), "Procon ou a loja"));
            }

            if (imagemNota is not null)
            {
                _contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(salvo.Id, Dominio.Documento.TipoDocumento.NotaFiscal,
                    "Nota fiscal" + (dadosNota?.Chave is { } chave ? $" nº {chave.Numero}" : string.Empty), imagemNota,
                    dadosNota?.Emissao ?? ContextoApoio.Hoje(), dadosNota?.Chave?.Valor, dadosNota?.UrlConsulta));
            }
        });

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AlterarStatusBem(Bem bem, StatusBem status)
    {
        if (bem.Tipo == TipoBem.Pessoa && status != StatusBem.Ativo)
        {
            throw new InvalidOperationException($"\"{bem.Nome.Valor}\" é uma pessoa da família: não entra em manutenção nem é arquivada ou descartada. Para tirá-la do cadastro, use Excluir.");
        }

        if (status is StatusBem.Descartado or StatusBem.Arquivado
            && !MostrarConfirmacao(status == StatusBem.Descartado ? "Descartar bem" : "Arquivar bem",
                status == StatusBem.Descartado
                    ? $"\"{bem.Nome.Valor}\" será marcado como descartado. Descarte é definitivo: o bem não poderá ser reativado (o histórico é mantido). Deseja continuar?"
                    : $"\"{bem.Nome.Valor}\" será arquivado e deixará de gerar alertas. Você pode desarquivá-lo depois com \"Ativar\". Deseja continuar?",
                status == StatusBem.Descartado ? "Descartar" : "Arquivar"))
        {
            return;
        }

        _contexto.AlterarStatusBem().Executar(new AlterarStatusBemComando(bem.Id, status));
        _contexto.NotificarAlteracao();
    }

    internal void ExcluirBem(Bem bem)
    {
        var garantias = _contexto.RepositorioGarantia.ListarPorBem(bem.Id).Count;
        var manutencoes = _contexto.RepositorioManutencao.ListarPorBem(bem.Id).Count;
        var documentos = _contexto.RepositorioDocumento.ListarPorBem(bem.Id).Count;
        var convenios = _contexto.RepositorioSaude.ListarPorBem(bem.Id).Count;
        var gastos = _contexto.RepositorioGastoSaude.ListarPorBem(bem.Id).Count;
        var alertas = _contexto.RepositorioAlerta.ListarPorBem(bem.Id).Count;
        var abastecimentos = _contexto.RepositorioAbastecimento.ListarPorBem(bem.Id).Count;
        var despesas = _contexto.RepositorioDespesa.ListarPorBem(bem.Id).Count;
        var vinculados = garantias + manutencoes + documentos + convenios + gastos + alertas + abastecimentos + despesas;

        var detalhe = vinculados == 0
            ? "Nenhum outro registro está ligado a ele."
            : $"Também serão excluídos: {garantias} garantia(s), {manutencoes} manutenção(ões), {documentos} documento(s) " +
              $"(incluindo as cópias dos arquivos), {convenios} convênio(s), {gastos} gasto(s) de saúde, {abastecimentos} abastecimento(s), " +
              $"{despesas} despesa(s)/conta(s) e {alertas} alerta(s), além da ficha de veículo ou imóvel, se houver.";
        if (!MostrarConfirmacao("Excluir bem",
                $"\"{bem.Nome.Valor}\" será excluído. {detalhe}\n\nTudo vai para a lixeira (botão \"Lixeira\" no topo desta tela) e pode ser restaurado " +
                $"por {Aplicacao.CasoDeUso.LixeiraBens.DiasRetencao} dias. Se o item só saiu de uso, prefira Arquivar ou Descartar para manter o histórico.",
                "Excluir"))
        {
            return;
        }

        _contexto.ExcluirBem().Executar(bem.Id);
        _contexto.NotificarAlteracao();
    }

    /// <summary>Ficha do bem em modal: tudo o que a lista não mostra, em seções, e as ações dele no rodapé.</summary>
    internal void AbrirFicha(Bem bem)
    {
        static string Quantos(int n) => n == 0 ? string.Empty : n.ToString();
        var pessoa = bem.Tipo == TipoBem.Pessoa;
        var hoje = ContextoApoio.Hoje();
        var estimado = Depreciacao.ValorEstimado(bem, hoje);
        var ficha = new Ficha(bem.Nome.Valor, Formatador.TextoEnum(bem.Status), Formatador.ClasseEtiqueta(bem.Status),
            pessoa || estimado is null ? null : Formatador.Dinheiro(estimado),
            pessoa ? "Pessoa da família" : $"{Formatador.TextoEnum(bem.Tipo)} · {(estimado is null ? "sem preço de compra" : bem.ValorInformado is null ? "valor estimado hoje" : $"valor informado em {Formatador.Data(bem.ValorInformadoEm)}")}",
        [
            new SecaoFicha("Identificação",
            [
                new CampoFicha("Marca e modelo", $"{bem.Inventario.Marca} {bem.Inventario.Modelo}".Trim()),
                new CampoFicha("Número de série", bem.Inventario.NumeroSerie),
                new CampoFicha("Onde fica", bem.Inventario.Localizacao),
                new CampoFicha("Responsável", NomeResponsavel(bem)),
                new CampoFicha("Código da etiqueta", pessoa ? null : Aplicacao.CasoDeUso.Impressos.CodigoEtiqueta(bem.Id))
            ]),
            new SecaoFicha("Compra e valor",
            [
                new CampoFicha("Comprado em", Formatador.Data(bem.CompradoEm)),
                new CampoFicha("Loja", bem.Inventario.Loja),
                new CampoFicha("Preço pago", Formatador.Dinheiro(bem.PrecoCompra)),
                new CampoFicha(bem.ValorInformado is null ? "Vale hoje (estimativa)" : "Vale hoje (informado)", pessoa ? null : Formatador.Dinheiro(estimado)),
                new CampoFicha("Depreciação própria", bem.TaxaDepreciacao is { } taxa ? $"{taxa:P0} ao ano" : null)
            ]),
            new SecaoFicha("Ligado a este bem",
            [
                new CampoFicha("Garantias", Quantos(_contexto.RepositorioGarantia.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Manutenções", Quantos(_contexto.RepositorioManutencao.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Documentos", Quantos(_contexto.RepositorioDocumento.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Convênios", Quantos(_contexto.RepositorioSaude.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Gastos de saúde", Quantos(_contexto.RepositorioGastoSaude.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Abastecimentos", Quantos(_contexto.RepositorioAbastecimento.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Despesas e contas", Quantos(_contexto.RepositorioDespesa.ListarPorBem(bem.Id).Count)),
                new CampoFicha("Alertas abertos", Quantos(_contexto.RepositorioAlerta.ListarPorBem(bem.Id).Count(a => a.Status != StatusAlerta.Resolvido)))
            ]),
            new SecaoFicha("Observações", [], bem.Observacoes)
        ]);

        var secundarias = new List<AcaoFicha>();
        if (!pessoa && bem.Status == StatusBem.Ativo)
        {
            secundarias.Add(new AcaoFicha("Em manutenção", () => AlterarStatusBem(bem, StatusBem.EmManutencao)));
        }
        else if (bem.Status is StatusBem.EmManutencao or StatusBem.Arquivado)
        {
            secundarias.Add(new AcaoFicha(bem.Status == StatusBem.Arquivado ? "Desarquivar" : "Voltar a usar", () => AlterarStatusBem(bem, StatusBem.Ativo)));
        }

        var emUso = bem.Status is StatusBem.Ativo or StatusBem.EmManutencao;
        FichaDialogo.Mostrar(ficha, new AcaoFicha("Editar", () => AbrirDialogoBem(bem)), secundarias,
        [
            new AcaoFicha("Imprimir ficha (seguro, boletim de ocorrência)…", () => ImprimirFicha(bem), !pessoa),
            new AcaoFicha("Imprimir etiqueta com QR…", () => ImprimirEtiquetas([bem.Id]), !pessoa),
            new AcaoFicha("Histórico de alterações…", () =>
                HistoricoDialogo.Mostrar(_contexto, $"Histórico: {bem.Nome.Valor}", _contexto.RepositorioHistorico.Listar(bem: bem.Id))),
            new AcaoFicha("", null),
            new AcaoFicha("Registrar venda…", () => RegistrarVenda(bem), !pessoa && bem.Status != StatusBem.Descartado),
            new AcaoFicha("Arquivar", () => AlterarStatusBem(bem, StatusBem.Arquivado), !pessoa && emUso),
            new AcaoFicha("Descartar", () => AlterarStatusBem(bem, StatusBem.Descartado), !pessoa && bem.Status != StatusBem.Descartado)
        ], new AcaoFicha("Excluir…", () => ExcluirBem(bem)));
    }
    private string? NomeResponsavel(Bem bem) =>
        bem.ResponsavelId is { } id ? _contexto.RepositorioBem.BuscarPorId(id)?.Nome.Valor : null;

    /// <summary>Pessoas cadastradas (tipo "Pessoa") que podem ser responsáveis pelo bem — modo família.</summary>
    private ComboBox ComboResponsavel(Bem? bem)
    {
        var itens = new List<ItemResponsavel> { new(null) };
        itens.AddRange(_contexto.ListarBens().Executar()
            .Where(b => b.Tipo == TipoBem.Pessoa && (bem is null || !b.Id.Equals(bem.Id)))
            .OrderBy(b => b.Nome.Valor)
            .Select(b => new ItemResponsavel(b)));
        return new ComboBox
        {
            Style = (Style)Application.Current.Resources["ComboDialogoStyle"],
            ItemsSource = itens,
            SelectedItem = itens.FirstOrDefault(i => i.Pessoa is not null && i.Pessoa.Id.Equals(bem?.ResponsavelId)) ?? itens[0],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ToolTip = "Cadastre as pessoas da família como bens do tipo \"Pessoa (titular)\" para escolhê-las aqui."
        };
    }

    private sealed record ItemResponsavel(Bem? Pessoa)
    {
        public override string ToString() => Pessoa?.Nome.Valor ?? "Ninguém (bem da casa)";
    }
}
