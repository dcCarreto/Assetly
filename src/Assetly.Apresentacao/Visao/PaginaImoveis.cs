using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Imovel;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Fichas dos imóveis: endereço, características, registro (matrícula e IPTU), condomínio,
/// seguro residencial e locação. As contas ficam na aba vizinha.</summary>
internal sealed class PaginaImoveis : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly PaginaDespesas _contas;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<ImovelLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Imóveis";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaImoveis(ContextoAplicacao contexto, PaginaDespesas contas)
    {
        _contexto = contexto;
        _contas = contas;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por nome, endereço, cidade ou inquilino", "Novo imóvel", () => AbrirDialogo(null));

        _filtro = new FiltroTabela<ImovelLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Endereco} {l.Origem.Inquilino} {l.Origem.Matricula}",
        [
            new("Todos", _ => true),
            new("Moradia", l => l.Origem.Situacao == SituacaoImovel.MoradiaPropria),
            new("Alugados", l => l.Origem.Alugado),
            new("Outros", l => l.Origem.Situacao is not (SituacaoImovel.MoradiaPropria or SituacaoImovel.AlugadoParaTerceiros))
        ]) { TextoSemRegistros = "Nenhum imóvel. Cadastre a ficha para acompanhar seguro, condomínio, IPTU e aluguel." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Imóveis", "Clique num imóvel para ver registro, custos, seguro e locação.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, [("Carnê-leão do aluguel…", CarneLeao, true)]);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogo(null), () => AbrirDialogo(Selecionado().Origem), () => Excluir(Selecionado()));
    }

    /// <summary>Contrato de locação (início, índice, inquilino pessoa jurídica) e, quando chega o aniversário, o reajuste calculado
    /// pelo IGP-M ou IPCA (os índices vêm com as cotações, do Banco Central) para aplicar na ficha e no aluguel programado.</summary>
    private void ContratoEReajuste(Imovel imovel)
    {
        var aluguel = _contexto.AluguelImovel();
        var atual = aluguel.Contrato(imovel.BemId);
        var inicio = DataPicker(atual?.Inicio);
        var indice = ApoioFichas.ComboItens(new List<ItemValor<Aplicacao.Repositorio.IndiceReajuste>>
        {
            new(Aplicacao.Repositorio.IndiceReajuste.Igpm, "IGP-M (FGV)"),
            new(Aplicacao.Repositorio.IndiceReajuste.Ipca, "IPCA (IBGE)"),
            new(Aplicacao.Repositorio.IndiceReajuste.Nenhum, "Sem reajuste")
        }, i => i == (atual?.Indice ?? Aplicacao.Repositorio.IndiceReajuste.Igpm));
        var ultimo = DataPicker(atual?.UltimoReajuste);
        var pj = CaixaMarcacao("O inquilino é pessoa jurídica (empresa): o imposto é retido por ela, não entra no carnê-leão", atual?.InquilinoPessoaJuridica ?? false);
        var calculo = aluguel.CalcularReajuste(imovel.BemId);
        var situacao = UiApoio.Texto(calculo switch
        {
            null => "Salve o contrato (e o valor do aluguel na ficha) para ver o próximo reajuste.",
            { Completo: false } c => $"Próximo reajuste em {Formatador.Data(c.Aniversario)}: faltam índices ({c.MesesComIndice} de 12 meses obtidos). " +
                                     "Use \"Obter cotações\" em Investimentos ou ligue a busca automática em Configurações › Serviços online.",
            var c => $"Reajuste de {Formatador.Data(c.Aniversario)}: {c.Indice switch { Aplicacao.Repositorio.IndiceReajuste.Ipca => "IPCA", _ => "IGP-M" }} acumulado " +
                      $"{c.Percentual.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}% — de {Formatador.Valor(c.ValorAtual, "BRL")} " +
                      $"para {Formatador.Valor(c.NovoValor, "BRL")}."
        }, 12, FontWeights.Normal, (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"]);
        situacao.TextWrapping = TextWrapping.Wrap;
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Início do contrato *", inicio);
        AdicionarCampo(grade, 0, 1, "Índice de reajuste *", indice);
        AdicionarCampo(grade, 1, 0, "Último reajuste aplicado", ultimo);
        AdicionarCampo(grade, 2, 0, "Inquilino", pj, ocupaLinhaToda: true);
        AdicionarCampo(grade, 3, 0, "Reajuste", situacao, ocupaLinhaToda: true);
        if (!MostrarFormulario($"Contrato de aluguel: {NomeBem(_contexto, imovel.BemId)}", grade, () =>
                aluguel.SalvarContrato(new Aplicacao.Repositorio.ContratoAluguel(imovel.BemId, DataObrigatoria(inicio, "início do contrato"),
                    ApoioFichas.ValorItem<Aplicacao.Repositorio.IndiceReajuste>(indice, "escolha o índice"), ValorData(ultimo), pj.IsChecked == true)), 600))
        {
            return;
        }

        _contexto.NotificarAlteracao();
        // Mais de um reajuste pendente: pergunta antes se o valor de hoje já os inclui (senão cada confirmação aplica um ano
        // velho sobre o valor atual e o aluguel infla).
        if (aluguel.Contrato(imovel.BemId) is { } salvo && aluguel.CalcularReajuste(imovel.BemId) is { } pendente
            && Aplicacao.Financeiro.AluguelImovel.UltimoAniversario(salvo, Hoje()) is { } recente && pendente.Aniversario < recente)
        {
            var escolha = MostrarEscolha("Reajustes pendentes",
                $"Nenhum reajuste aplicado está registrado desde {Formatador.Data(pendente.Aniversario)}, e o contrato já fez aniversário até " +
                $"{Formatador.Data(recente)}. O aluguel de hoje ({Formatador.Valor(pendente.ValorAtual, "BRL")}) já inclui esses reajustes?",
                "Sim, está em dia", "Não, calcular o de " + pendente.Aniversario.Year, "Decidir depois");
            if (escolha == 0)
            {
                aluguel.SalvarContrato(salvo with { UltimoReajuste = recente });
                _contexto.NotificarAlteracao();
                return;
            }

            if (escolha != 1)
            {
                return;
            }
        }

        if (aluguel.CalcularReajuste(imovel.BemId) is { Completo: true } reajuste && reajuste.Aniversario <= Hoje()
            && MostrarConfirmacao("Aplicar o reajuste",
                $"Pelo índice acumulado de {reajuste.Percentual.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}%, o aluguel passa de " +
                $"{Formatador.Valor(reajuste.ValorAtual, "BRL")} para {Formatador.Valor(reajuste.NovoValor, "BRL")} a partir de {Formatador.Data(reajuste.Aniversario)}. " +
                "A ficha e o aluguel programado em Finanças são atualizados. Aplicar?", "Aplicar", destrutiva: false))
        {
            aluguel.AplicarReajuste(imovel.BemId, reajuste.NovoValor, reajuste.Aniversario);
            _contexto.NotificarAlteracao();
        }
    }

    /// <summary>Carnê-leão do ano dos aluguéis recebidos de pessoa física: imprimir ou lançar os DARFs a pagar.</summary>
    private void CarneLeao()
    {
        var anoAtual = Hoje().Year;
        // Só os anos com a tabela do IR no Assetly: um ano sem ela saía vazio, com "Total de DARF: R$ 0,00".
        var ano = ApoioFichas.ComboItens(Enumerable.Range(0, 4).Select(i => anoAtual - i)
            .Where(a => Aplicacao.Financeiro.TabelaIrMensal.Conhecida(new DateOnly(a, 12, 1)))
            .Select(a => new ItemValor<int>(a, a.ToString())).ToList(), a => a == anoAtual);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Ano *", ano);
        var escolhido = anoAtual;
        if (!MostrarFormulario("Carnê-leão do aluguel", grade, () => escolhido = ApoioFichas.ValorItem<int>(ano, "escolha o ano"), 420))
        {
            return;
        }

        var meses = _contexto.AluguelImovel().CarneLeao(escolhido, _contexto.LivroCaixa().Movimentos(), _contexto.Familia().DependentesNoIr());
        var texto = Aplicacao.Financeiro.AluguelImovel.CarneLeaoParaTexto(escolhido, meses);
        var darfs = meses.Where(m => m.Darf > 0).ToList();
        var escolha = MostrarEscolha("Carnê-leão do aluguel", texto, "Imprimir ou salvar em PDF", darfs.Count > 0 ? $"Lançar {darfs.Count} DARF(s) a pagar" : "Fechar", "Fechar");
        if (escolha == 0)
        {
            ImpressaoApoio.Imprimir(ImpressaoApoio.Texto($"Carnê-leão {escolhido}", texto), $"Carnê-leão {escolhido}");
        }
        else if (escolha == 1 && darfs.Count > 0)
        {
            var conta = _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao
                        ?? throw new InvalidOperationException("defina a conta padrão em Finanças › Contas (\"Usar como padrão\") para lançar os DARFs.");
            var lancamentos = _contexto.Lancamentos();
            var repositorio = _contexto.FonteFinanceira().Lancamentos;
            var existentes = repositorio.Listar().GroupBy(l => l.Descricao).ToDictionary(g => g.Key, g => g.First());
            var pagosDiferentes = new List<string>();
            foreach (var m in darfs)
            {
                if (!existentes.TryGetValue(DescricaoDarf(m.Mes), out var lancado))
                {
                    lancamentos.Registrar(new Aplicacao.Financeiro.LancamentoComando(Dominio.Financeiro.TipoLancamento.Despesa, conta, null, m.Darf, m.Vencimento, null,
                        DescricaoDarf(m.Mes), Dominio.Financeiro.CategoriasPadrao.Id(Dominio.Financeiro.CategoriasPadrao.ImpostoRenda),
                        Observacoes: $"Código {Aplicacao.Financeiro.AluguelImovel.CodigoDarfCarneLeao} — gere o DARF no Carnê-Leão Web (gov.br)."));
                }
                else if (lancado.Valor.Valor != m.Darf && lancado.PagoEm is null)
                {
                    // Aluguel atrasado registrado depois: o DARF em aberto passa ao valor recalculado.
                    lancado.Atualizar(lancado.Tipo, lancado.ContaId, lancado.ContaDestinoId, Dominio.Compartilhado.Dinheiro.De(m.Darf, lancado.Valor.CodigoMoeda),
                        lancado.Data, lancado.Descricao, lancado.CategoriaId, lancado.TitularId, lancado.BemId, lancado.Observacoes);
                    repositorio.Salvar(lancado);
                }
                else if (lancado.Valor.Valor != m.Darf)
                {
                    pagosDiferentes.Add($"{m.Mes:MM/yyyy}: pago {Formatador.Dinheiro(lancado.Valor)}, o cálculo agora dá {Formatador.Dinheiro(Dominio.Compartilhado.Dinheiro.De(m.Darf, "BRL"))}");
                }
            }

            _contexto.NotificarAlteracao();
            if (pagosDiferentes.Count > 0)
            {
                MostrarInformacao("DARF já pago com outro valor",
                    "Estes DARFs já estavam pagos com um valor diferente do cálculo de agora (aluguel ou despesa registrados depois):\n\n"
                    + string.Join("\n", pagosDiferentes) + "\n\nSe faltou imposto, gere um DARF complementar no Carnê-Leão Web.");
            }
        }
    }

    private static string DescricaoDarf(DateOnly mes) => $"DARF carnê-leão {mes:MM/yyyy}";

    /// <summary>Recibo de aluguel para o inquilino (imprimir ou salvar em PDF), com o valor por extenso.</summary>
    private void EmitirRecibo(Imovel imovel)
    {
        if (imovel.EnderecoCompleto.Length == 0)
        {
            throw new InvalidOperationException("o recibo leva o endereço do imóvel: preencha rua, número e cidade em Editar e emita de novo.");
        }

        var dono = _contexto.BuscarBem().Executar(imovel.BemId)?.ResponsavelId is { } r ? _contexto.BuscarBem().Executar(r)?.Nome.Valor : null;
        var locador = CampoTexto("Nome de quem recebe (locador)", dono ?? string.Empty);
        var inquilino = CampoTexto("Nome do inquilino", imovel.Inquilino);
        var valor = CampoTexto("Valor", TextoValor(imovel.ValorAluguel?.Valor), Entrada.Dinheiro);
        var hoje = Hoje();
        var referencia = DataPicker(new DateOnly(hoje.Year, hoje.Month, 1));
        var pagoEm = DataPicker(hoje);
        var cidade = CampoTexto("Cidade", imovel.Cidade);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Locador *", locador);
        AdicionarCampo(grade, 0, 1, "Inquilino *", inquilino);
        AdicionarCampo(grade, 1, 0, "Valor recebido *", valor);
        AdicionarCampo(grade, 1, 1, "Mês de referência *", referencia);
        AdicionarCampo(grade, 2, 0, "Recebido em *", pagoEm);
        AdicionarCampo(grade, 2, 1, "Cidade", cidade);
        Aplicacao.CasoDeUso.ReciboAluguel? recibo = null;
        if (!MostrarFormulario($"Recibo de aluguel: {NomeBem(_contexto, imovel.BemId)}", grade, () =>
            {
                if (string.IsNullOrWhiteSpace(locador.Text) || string.IsNullOrWhiteSpace(inquilino.Text))
                {
                    throw new ArgumentException("informe o locador e o inquilino.");
                }

                recibo = new Aplicacao.CasoDeUso.ReciboAluguel(locador.Text.Trim(), inquilino.Text.Trim(), imovel.EnderecoCompleto,
                    DecimalOpcional(valor.Text) is > 0 and var v ? v : throw new ArgumentException("informe o valor recebido."),
                    DataObrigatoria(referencia, "referência"), DataObrigatoria(pagoEm, "recebimento"), cidade.Text.Trim());
            }, 560) || recibo is null)
        {
            return;
        }

        ImpressaoApoio.Imprimir(ImpressaoApoio.Recibo(recibo), "Recibo de aluguel");
    }

    /// <summary>Imóvel alugado: o aluguel passa a ser uma receita mensal prevista em Finanças (pagar gera a do mês seguinte).</summary>
    private void ProgramarAluguel(Imovel imovel)
    {
        var conta = FinancasApoio.ComboContas(_contexto, _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao, filtro: c => !c.EhCartao);
        var valor = CampoTexto("Valor mensal", TextoValor(imovel.ValorAluguel?.Valor), Entrada.Dinheiro);
        var hoje = Hoje();
        var vencimento = DataPicker(new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(1).AddDays(4));
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Recebido na conta *", conta, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Valor mensal *", valor);
        AdicionarCampo(grade, 1, 1, "Próximo vencimento *", vencimento);
        if (MostrarFormulario($"Aluguel no financeiro: {NomeBem(_contexto, imovel.BemId)}", grade, () =>
                _contexto.Lancamentos().ProgramarAluguel(imovel.BemId, FinancasApoio.ContaObrigatoria(conta, "escolha a conta que recebe o aluguel."),
                    DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor do aluguel."), DataObrigatoria(vencimento, "vencimento"), imovel.Inquilino), 560))
        {
            _contexto.NotificarAlteracao();
        }
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var imoveis = _contexto.ListarImoveis().Executar();
        Quantidade = imoveis.Count;
        _filtro.AtualizarDados(ConstruirLinhas(imoveis));
    }

    private ImovelLinha Selecionado() => Selecionado<ImovelLinha>(_tabela, "Selecione um imóvel.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        // Como Veículos: tile da casa, nome e embaixo uso e endereço; situação; próximo prazo; aluguel.
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Imóvel", nameof(ImovelLinha.Nome), Estrela(1), """
            <DockPanel VerticalAlignment="Center" Margin="0,4">
              <Border DockPanel.Dock="Left" Width="36" Height="36" CornerRadius="8" Background="{DynamicResource Ink5}" Margin="0,0,12,0">
                <Path Data="{Binding Icone}" Width="18" Height="18" Stroke="{DynamicResource Text2}" StrokeThickness="1.5"
                      StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
              </Border>
              <StackPanel VerticalAlignment="Center">
                <TextBlock Text="{Binding Nome}" FontSize="14" FontWeight="Medium" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
                <TextBlock Text="{Binding Detalhe}" FontSize="12" Foreground="{DynamicResource Text2}" TextTrimming="CharacterEllipsis" Margin="0,2,0,0"/>
              </StackPanel>
            </DockPanel>
            """, 200));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(ImovelLinha.Situacao), nameof(ImovelLinha.SituacaoClasse), new DataGridLength(150), dica: nameof(ImovelLinha.Motivo)));
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Próximo prazo", nameof(ImovelLinha.PrazoOrdenacao), new DataGridLength(200), """
            <StackPanel VerticalAlignment="Center">
              <TextBlock Text="{Binding Prazo}" FontSize="14" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
              <TextBlock Text="{Binding PrazoQuando}" FontSize="12" Foreground="{DynamicResource Text2}" Margin="0,1,0,0"/>
            </StackPanel>
            """, 140));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Aluguel", nameof(ImovelLinha.Aluguel), new DataGridLength(120), nameof(ImovelLinha.AluguelOrdenacao)));
        TabelaApoio.ConfigurarLinhas<ImovelLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => MostrarFicha(l)));
    }

    private IReadOnlyList<ImovelLinha> ConstruirLinhas(IReadOnlyList<Imovel> imoveis)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var alugados = imoveis.Where(i => i.Alugado).ToList();
        var valores = _contexto.CalcularPatrimonio().Executar(hoje).Itens.ToDictionary(item => item.Bem.Id, item => item.ValorAtual);
        var comRenda = alugados.Where(i => i.ValorAluguel?.CodigoMoeda == "BRL" && valores.GetValueOrDefault(i.BemId) > 0).ToList();
        var rentabilidade = comRenda.Count == 0 ? (decimal?)null : comRenda.Sum(i => i.ValorAluguel!.Valor) * 12 / comRenda.Sum(i => valores[i.BemId]);
        _indicadores.Mostrar(
            new Indicador("Imóveis", imoveis.Count.ToString(), $"{alugados.Count} alugado{(alugados.Count == 1 ? "" : "s")} para terceiros"),
            new Indicador("Aluguel por mês", Formatador.Total(alugados.Select(i => i.ValorAluguel)), "recebido dos inquilinos"),
            new Indicador("Rentabilidade do aluguel", rentabilidade is null ? "—" : $"{rentabilidade:P1} a.a.",
                rentabilidade is null ? "cadastre aluguel e valor do imóvel" : "bruta, sobre o valor estimado",
                Dica: "Aluguel de 12 meses ÷ valor estimado dos imóveis alugados, antes de IR, condomínio e IPTU. Compare com a renda fixa (CDI) para saber se o imóvel rende bem."),
            new Indicador("Condomínios por mês", Formatador.Total(imoveis.Select(i => i.ValorCondominio)), "de todos os imóveis"));

        var despesas = _contexto.ListarDespesas().Executar().ToLookup(d => d.BemId);
        var icone = Icone.Criar("house", 18).Data;
        return imoveis.Select(i =>
        {
            var proximo = Prazos(i, despesas[i.BemId]).FirstOrDefault(p => p.Data >= hoje);
            var pendencias = new ApoioFichas.Pendencias(hoje);
            pendencias.Prazo("seguro", i.VencimentoSeguro, Imovel.DiasAvisoSeguro);
            if (i.Alugado)
            {
                pendencias.Prazo("contrato de aluguel", i.FimContratoAluguel, Imovel.DiasAvisoContrato);
            }

            pendencias.Contas(despesas[i.BemId]);
            var (situacao, classe, linha) = ApoioFichas.Situacao(pendencias.Vencidos, pendencias.Proximos);
            return new ImovelLinha(
                i.BemId,
                nomeBem(i.BemId),
                Formatador.TextoEnum(i.Tipo),
                Formatador.TextoEnum(i.Situacao),
                Formatador.ClasseEtiqueta(i.Situacao),
                situacao,
                classe,
                linha,
                Formatador.TextoOuTraco(i.EnderecoCompleto),
                i.AreaM2 is null ? Formatador.TextoOuTraco(null) : $"{Formatador.Numero(i.AreaM2, i.AreaM2 % 1 == 0 ? 0 : 2)} m²",
                Formatador.Dinheiro(i.ValorCondominio),
                i.Alugado ? Formatador.Dinheiro(i.ValorAluguel) : Formatador.TextoOuTraco(null),
                ApoioFichas.Prazo(i.VencimentoSeguro, hoje, Imovel.DiasAvisoSeguro),
                pendencias.Motivo,
                i)
            {
                Icone = icone,
                Prazo = proximo is null ? Formatador.TextoOuTraco(null) : $"{proximo.Titulo} · {proximo.Data:dd/MM}",
                PrazoQuando = proximo is null ? string.Empty : Formatador.Prazo(proximo.Data, hoje),
                PrazoOrdenacao = proximo?.Data
            };
        }).ToList();
    }

    /// <summary>Contas em aberto e as datas da ficha (seguro e, alugado, o fim do contrato), por data.</summary>
    internal static IReadOnlyList<ApoioFichas.PrazoBem> Prazos(Imovel imovel, IEnumerable<Dominio.Despesa.Despesa> despesas) =>
        ApoioFichas.Prazos(despesas,
            ("Seguro do imóvel", imovel.VencimentoSeguro, Dominio.Despesa.TipoDespesa.SeguroImovel),
            ("Fim do contrato de aluguel", imovel.Alugado ? imovel.FimContratoAluguel : null, null));

    private ContextMenu MenuContexto(ImovelLinha linha)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Abrir ficha", () => MostrarFicha(linha)));
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogo(linha.Origem)));
        menu.Items.Add(ItemMenu("Nova conta", () => _contas.AbrirDialogo(null, linha.Id)));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => Excluir(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao)
    {
        var item = new MenuItem { Header = texto };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirDialogo(Imovel? imovel)
    {
        var comFicha = _contexto.ListarImoveis().Executar().Select(i => i.BemId).ToHashSet();
        var vinculo = ApoioFichas.ComboVinculo(_contexto, TipoBem.Imovel, comFicha, "Cadastrar novo bem junto com o imóvel");
        var nome = CampoTexto("Nome do bem (vazio = endereço)", string.Empty);
        var compradoEm = DataPicker(null);
        var preco = CampoTexto("Valor de compra", string.Empty, Entrada.Dinheiro);
        var d = imovel?.Dados();
        var tipo = Combo(d?.Tipo ?? TipoImovel.Apartamento);
        var situacao = Combo(d?.Situacao ?? SituacaoImovel.MoradiaPropria);
        var logradouro = CampoTexto("Rua, avenida...", d?.Logradouro);
        var numero = CampoTexto("Número", d?.Numero);
        var complemento = CampoTexto("Apartamento, bloco, casa...", d?.Complemento);
        var bairro = CampoTexto("Bairro", d?.Bairro);
        var cidade = CampoTexto("Cidade", d?.Cidade);
        var uf = CampoTexto("Sigla do estado (SP, RJ...)", d?.Uf, Entrada.Uf);
        var cep = CampoTexto("CEP (00000-000)", imovel?.CepFormatado, Entrada.Cep);
        var area = CampoTexto("Área em m²", d?.AreaM2?.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")), Entrada.Numero);
        var quartos = CampoTexto("Quartos", TextoInteiro(d?.Quartos), Entrada.Inteiro);
        var banheiros = CampoTexto("Banheiros", TextoInteiro(d?.Banheiros), Entrada.Inteiro);
        var vagas = CampoTexto("Vagas de garagem", TextoInteiro(d?.Vagas), Entrada.Inteiro);
        var matricula = CampoTexto("Número da matrícula no cartório de registro de imóveis", d?.Matricula);
        var iptu = CampoTexto("Inscrição imobiliária (IPTU)", d?.InscricaoIptu);
        var condominio = CampoTexto("Valor mensal do condomínio", TextoValor(d?.ValorCondominio?.Valor), Entrada.Dinheiro);
        var seguradora = CampoTexto("Seguradora", d?.Seguradora);
        var apolice = CampoTexto("Número da apólice", d?.Apolice);
        var vencimentoSeguro = DataPicker(d?.VencimentoSeguro);
        var inquilino = CampoTexto("Nome do inquilino", d?.Inquilino);
        var aluguel = CampoTexto("Valor mensal do aluguel", TextoValor(d?.ValorAluguel?.Valor), Entrada.Dinheiro);
        var fimContrato = DataPicker(d?.FimContratoAluguel);

        var grade = GradeFormulario();
        var linha = 0;
        AdicionarSecao(grade, linha++, "Identificação");
        if (imovel is null)
        {
            AdicionarCampo(grade, linha++, 0, "Bem", vinculo, ocupaLinhaToda: true);
            AdicionarCampo(grade, linha++, 0, "Nome do bem", nome, ocupaLinhaToda: true);
        }

        AdicionarCampo(grade, linha, 0, "Tipo *", tipo);
        AdicionarCampo(grade, linha++, 1, "Situação *", situacao);

        AdicionarSecao(grade, linha++, "Endereço");
        AdicionarCampo(grade, linha++, 0, "Logradouro", logradouro, ocupaLinhaToda: true);
        AdicionarCampo(grade, linha, 0, "Número", numero);
        AdicionarCampo(grade, linha++, 1, "Complemento", complemento);
        AdicionarCampo(grade, linha, 0, "Bairro", bairro);
        AdicionarCampo(grade, linha++, 1, "Cidade", cidade);
        AdicionarCampo(grade, linha, 0, "UF", uf);
        AdicionarCampo(grade, linha++, 1, "CEP", ServicosOnlineApoio.CampoCep(_contexto, cep, logradouro, complemento, bairro, cidade, uf));

        AdicionarSecao(grade, linha++, "Características e registro");
        AdicionarCampo(grade, linha, 0, "Área (m²)", area);
        AdicionarCampo(grade, linha++, 1, "Quartos", quartos);
        AdicionarCampo(grade, linha, 0, "Banheiros", banheiros);
        AdicionarCampo(grade, linha++, 1, "Vagas de garagem", vagas);
        AdicionarCampo(grade, linha, 0, "Matrícula", matricula);
        AdicionarCampo(grade, linha++, 1, "Inscrição do IPTU", iptu);
        AdicionarCampo(grade, linha++, 0, "Condomínio mensal", condominio);

        AdicionarSecao(grade, linha++, "Seguro residencial");
        AdicionarCampo(grade, linha, 0, "Seguradora", seguradora);
        AdicionarCampo(grade, linha++, 1, "Apólice", apolice);
        AdicionarCampo(grade, linha++, 0, "Vencimento do seguro", vencimentoSeguro);

        AdicionarSecao(grade, linha++, "Locação (se alugado para terceiros)");
        AdicionarCampo(grade, linha, 0, "Inquilino", inquilino);
        AdicionarCampo(grade, linha++, 1, "Aluguel mensal", aluguel);
        AdicionarCampo(grade, linha++, 0, "Fim do contrato", fimContrato);

        if (imovel is null)
        {
            AdicionarSecao(grade, linha++, "Compra (para um bem novo)");
            AdicionarCampo(grade, linha, 0, "Data de compra", compradoEm);
            AdicionarCampo(grade, linha++, 1, "Valor de compra", preco);
            vinculo.SelectionChanged += (_, _) =>
            {
                var novo = vinculo.SelectedItem is ItemValor<BemId?> { Valor: null };
                nome.IsEnabled = novo;
                compradoEm.IsEnabled = novo;
                preco.IsEnabled = novo;
            };
        }

        Dinheiro? Monetario(TextBox campo) => DecimalOpcional(campo.Text) is { } valor ? Dinheiro.De(valor, ApoioFichas.MoedaPadrao) : null;

        var salvou = MostrarFormulario(imovel is null ? "Novo imóvel" : $"Editar imóvel — {NomeBem(_contexto, imovel.BemId)}", grade, () =>
        {
            var novosDados = new DadosImovel(
                ValorEnum<TipoImovel>(tipo), ValorEnum<SituacaoImovel>(situacao),
                logradouro.Text, numero.Text, complemento.Text, bairro.Text, cidade.Text, uf.Text, cep.Text,
                DecimalOpcional(area.Text), InteiroOpcional(quartos.Text, "quartos"), InteiroOpcional(banheiros.Text, "banheiros"),
                InteiroOpcional(vagas.Text, "vagas"), matricula.Text, iptu.Text, Monetario(condominio),
                seguradora.Text, apolice.Text, ValorData(vencimentoSeguro),
                inquilino.Text, Monetario(aluguel), ValorData(fimContrato));
            if (imovel is null)
            {
                _contexto.CadastrarImovel().Executar(new CadastrarImovelComando(
                    ApoioFichas.ValorItem<BemId?>(vinculo, "selecione o bem"), TextoOpcional(nome.Text), ValorData(compradoEm),
                    DecimalOpcional(preco.Text), ApoioFichas.MoedaPadrao, novosDados));
            }
            else
            {
                _contexto.EditarImovel().Executar(new EditarImovelComando(imovel.BemId, novosDados));
            }
        }, 680);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void MostrarFicha(ImovelLinha linha)
    {
        var imovel = linha.Origem;
        var hoje = Hoje();
        var bem = _contexto.BuscarBem().Executar(imovel.BemId);
        var contas = _contexto.RepositorioDespesa.ListarPorBem(imovel.BemId);
        var pagasNoAno = contas.Where(c => c.PagaEm?.Year == hoje.Year).Select(c => (Dinheiro?)c.Valor);
        var emAberto = contas.Where(c => c.PagaEm is null).Select(c => (Dinheiro?)c.Valor);
        var manutencoes = _contexto.RepositorioManutencao.ListarPorBem(imovel.BemId);
        var comodos = string.Join(" · ", new[]
        {
            imovel.Quartos is null ? null : $"{imovel.Quartos} quarto(s)",
            imovel.Banheiros is null ? null : $"{imovel.Banheiros} banheiro(s)",
            imovel.Vagas is null ? null : $"{imovel.Vagas} vaga(s)"
        }.Where(p => p is not null));
        var alugado = imovel.Alugado;
        var ficha = new Ficha(bem.Nome.Valor, linha.Situacao, linha.SituacaoClasse, alugado ? $"{Formatador.Dinheiro(imovel.ValorAluguel)}/mês" : null,
            $"{linha.Tipo} · {linha.Uso.ToLowerInvariant()}" + (imovel.EnderecoCompleto.Length > 0 ? $" · {imovel.EnderecoCompleto}" : string.Empty),
        [
            new SecaoFicha("Locação",
            [
                new CampoFicha("Inquilino", alugado ? imovel.Inquilino : null),
                new CampoFicha("Aluguel", alugado ? Formatador.Dinheiro(imovel.ValorAluguel) : null),
                new CampoFicha("Contrato até", alugado ? ApoioFichas.Prazo(imovel.FimContratoAluguel, hoje, Imovel.DiasAvisoContrato) : null)
            ]),
            new SecaoFicha("Custos e seguro",
            [
                new CampoFicha("Condomínio", imovel.ValorCondominio is null ? null : $"{Formatador.Dinheiro(imovel.ValorCondominio)}/mês"),
                new CampoFicha("Contas pagas em " + hoje.Year, Formatador.Total(pagasNoAno)),
                new CampoFicha("Contas em aberto", Formatador.Total(emAberto)),
                new CampoFicha($"Pago pelo financeiro em {hoje.Year}", LancamentosDoBemDialogo.PagoNoAno(_contexto, imovel.BemId, hoje.Year)),
                new CampoFicha("Seguro vence", linha.Seguro),
                new CampoFicha("Seguradora", imovel.Seguradora),
                new CampoFicha("Apólice", imovel.Apolice),
                new CampoFicha("Manutenções", manutencoes.Count == 0 ? null : $"{manutencoes.Count} · {Formatador.Total(manutencoes.Select(m => m.Custo))}")
            ]),
            new SecaoFicha("Imóvel e registro",
            [
                new CampoFicha("Área", linha.Area),
                new CampoFicha("Cômodos", comodos),
                new CampoFicha("Matrícula", imovel.Matricula),
                new CampoFicha("Inscrição do IPTU", imovel.InscricaoIptu),
                new CampoFicha("Comprado em", Formatador.Data(bem.CompradoEm)),
                new CampoFicha("Preço pago", Formatador.Dinheiro(bem.PrecoCompra))
            ])
        ])
        {
            Icone = "house",
            Prazos = ApoioFichas.PrazosDaFicha(Prazos(imovel, contas), hoje, Imovel.DiasAvisoSeguro, _contas.Pagar),
            Largura = 700
        };
        FichaDialogo.Mostrar(ficha, new AcaoFicha("Editar", () => AbrirDialogo(imovel)), [new AcaoFicha("Nova conta", () => _contas.AbrirDialogo(null, linha.Id))],
            [
                new AcaoFicha("Lançamentos do financeiro (IPTU, condomínio…)…", () => LancamentosDoBemDialogo.Mostrar(_contexto, imovel.BemId, bem.Nome.Valor)),
                new AcaoFicha("Aluguel no financeiro…", () => ProgramarAluguel(imovel), alugado),
                new AcaoFicha("Recibo de aluguel…", () => EmitirRecibo(imovel), alugado),
                new AcaoFicha("Contrato e reajuste…", () => ContratoEReajuste(imovel), alugado)
            ], new AcaoFicha("Excluir…", () => Excluir(linha)));
    }

    private void Excluir(ImovelLinha linha)
    {
        var contas = _contexto.RepositorioDespesa.ListarPorBem(linha.Id).Count;
        if (!MostrarConfirmacao("Excluir imóvel",
                $"\"{linha.Nome}\" vai para a lixeira, junto com {contas} conta(s) e tudo o que estiver ligado ao bem " +
                "(garantias, manutenções, documentos, alertas). Dá para desfazer logo em seguida ou restaurar pela Lixeira de Bens por 30 dias.\n\nSe o imóvel foi vendido, prefira arquivá-lo no módulo Bens para manter o histórico.",
                "Excluir"))
        {
            return;
        }

        ExclusaoApoio.ExcluirBem(_contexto, linha.Id, linha.Nome);
        _contexto.NotificarAlteracao();
    }
}
