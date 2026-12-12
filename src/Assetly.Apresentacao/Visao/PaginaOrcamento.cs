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

internal sealed record OrcamentoLinha(
    OrcamentoId Id, string Categoria, string Pessoa, string Limite, string Gasto, string Disponivel, string Percentual, string Status,
    string StatusClasse, string LinhaClasse, AcompanhamentoOrcamento Origem)
{
    public string Detalhe => DetalheLinha.Juntar(Pessoa);
    public string ProgressoValor => $"{Gasto} de {Limite}";
    public System.Windows.GridLength ProgressoCheio => new((double)Math.Clamp(Origem.Percentual, 0, 1), System.Windows.GridUnitType.Star);
    public System.Windows.GridLength ProgressoResto => new(1 - (double)Math.Clamp(Origem.Percentual, 0, 1), System.Windows.GridUnitType.Star);
    // Acima do limite, vencido; acima de 80%, vence em breve.
    public System.Windows.Media.Brush ProgressoCor => CartaoApoio.Pincel(Origem.Percentual > 1 ? "StatusVencido" : Origem.Percentual > 0.8m ? "StatusEmBreve" : "Teal");
    public decimal LimiteOrdenacao => Origem.Orcamento.LimiteMensal;
    public decimal GastoOrdenacao => Origem.Gasto;
    public decimal DisponivelOrdenacao => Origem.Disponivel;
    public decimal PercentualOrdenacao => Origem.Percentual;
}

/// <summary>Orçamento do mês: limite por categoria (da família ou de uma pessoa) e quanto já foi gasto, contando pagas e a pagar.</summary>
internal sealed class PaginaOrcamento : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<OrcamentoLinha> _filtro;
    private readonly ComboBox _mes;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Orçamento";
    public UIElement Conteudo { get; }

    internal PaginaOrcamento(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar categoria ou pessoa", "Novo orçamento", () => AbrirFormulario(null));
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        var meses = Enumerable.Range(-1, 14).Select(i => InicioMes(Hoje()).AddMonths(-i))
            .Select(m => new ItemValor<DateOnly>(m, Maiuscula(m.ToString("MMMM 'de' yyyy", cultura)))).ToList();
        _mes = ApoioFichas.ComboItens(meses, m => m == InicioMes(Hoje()));
        System.Windows.Automation.AutomationProperties.SetName(_mes, "Mês");
        _mes.Width = 160;
        busca.Width = 150;
        _mes.ToolTip = "Mês acompanhado";
        _mes.SelectionChanged += (_, _) => Atualizar();
        InserirNoCabecalho(direita, 0, _mes);

        _filtro = new FiltroTabela<OrcamentoLinha>(_tabela, l => l.Id, l => $"{l.Categoria} {l.Pessoa}",
        [
            new("Todos", _ => true),
            new("Estourados", l => l.Origem.Situacao == SituacaoOrcamento.Estourado),
            new($"Acima de {PlanejamentoFinanceiro.PercentualAtencao:P0}", l => l.Origem.Situacao != SituacaoOrcamento.Folga),
            new("Da família", l => l.Origem.Orcamento.TitularId is null),
            new("Por pessoa", l => l.Origem.Orcamento.TitularId is not null)
        ]) { TextoSemRegistros = "Nenhum orçamento. Defina quanto quer gastar por mês em mercado, restaurantes, combustível... — a família toda ou cada pessoa — e acompanhe aqui." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Limite mensal por categoria e quanto já foi. Clique numa linha para editar.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null), () => AbrirFormulario(Selecionada().Origem.Orcamento), () => Excluir(Selecionada()));
    }

    public void Atualizar()
    {
        var mes = _mes.SelectedItem is ItemValor<DateOnly> item ? item.Valor : InicioMes(Hoje());
        var hoje = Hoje();
        var acompanhamento = _contexto.PlanejamentoFinanceiro().Acompanhar(mes, hoje: hoje);
        var categorias = _contexto.RepositorioCategoria.Listar();
        var categoria = NomesCategorias(categorias);
        var nomeBem = NomesBens(_contexto);
        var moeda = ApoioFichas.MoedaPadrao;
        // Totais da família: o orçamento de uma subcategoria já está dentro do da categoria-mãe, quando ela também tem um.
        var pai = categorias.Where(c => c.PaiId is not null).ToDictionary(c => c.Id, c => c.PaiId!.Value);
        var daFamilia = acompanhamento.Where(a => a.Orcamento.TitularId is null).ToList();
        var comOrcamento = daFamilia.Select(a => a.Orcamento.CategoriaId).ToHashSet();
        var somados = daFamilia.Where(a => !(pai.TryGetValue(a.Orcamento.CategoriaId, out var mae) && comOrcamento.Contains(mae))).ToList();
        var limite = somados.Sum(a => a.Orcamento.LimiteMensal);
        var gasto = somados.Sum(a => a.Gasto);
        var agendado = somados.Sum(a => a.Agendado);
        var estourados = acompanhamento.Count(a => a.Situacao == SituacaoOrcamento.Estourado);
        var mesAtual = mes == InicioMes(hoje);
        // Só o que já venceu entra no ritmo; as contas agendadas do mês somam sem ser multiplicadas.
        var projecao = mesAtual && hoje.Day > 0 ? (gasto - agendado) / hoje.Day * DateTime.DaysInMonth(hoje.Year, hoje.Month) + agendado : gasto;
        var usado = limite > 0 ? gasto / limite : 0;
        _indicadores.Mostrar(
            new Indicador("Orçado (família)", Formatador.Valor(limite, moeda), "limite somado das categorias"),
            new Indicador("Gasto (família)", Formatador.Valor(gasto, moeda), limite > 0 ? $"{usado:P0} do orçado" : "sem orçamento", usado > 1 ? "StatusPerigo" : usado > 0.9m ? "StatusAviso" : null),
            new Indicador(mesAtual ? "Ritmo (família)" : "Saldo (família)", mesAtual ? Formatador.Valor(projecao, moeda) : Formatador.Valor(limite - gasto, moeda),
                mesAtual ? (projecao > limite && limite > 0 ? "fecha o mês acima do orçado" : "fecha o mês dentro do orçado") : (limite - gasto < 0 ? "acima do orçado" : "sobrou"),
                mesAtual && projecao > limite && limite > 0 ? "StatusAviso" : null,
                Dica: "Projeção: o gasto até hoje dividido pelos dias corridos, vezes os dias do mês, mais as contas já agendadas para o resto do mês."),
            new Indicador("Estourados", estourados.ToString(), estourados == 0 ? "nenhuma categoria" : "da família ou por pessoa", estourados > 0 ? "StatusPerigo" : null,
                "Conta os orçamentos da família e os de cada pessoa. Os três primeiros números são só os da família, como no rodapé."));

        _filtro.AtualizarDados(acompanhamento.Select(a =>
        {
            var (status, classe, linha) = a.Situacao switch
            {
                SituacaoOrcamento.Estourado => ("Estourado", "etiqueta-vencida", "linha-perigo"),
                SituacaoOrcamento.Atencao => ("Atenção", "etiqueta-atencao", "linha-aviso"),
                _ => ("Com folga", "etiqueta-em-dia", "linha-ok")
            };
            return new OrcamentoLinha(a.Orcamento.Id, categoria(a.Orcamento.CategoriaId),
                a.Orcamento.TitularId is { } titular ? nomeBem(titular) : "Família toda", Formatador.Valor(a.Orcamento.LimiteMensal, moeda),
                Formatador.Valor(a.Gasto, moeda), Formatador.Valor(a.Disponivel, moeda), a.Percentual.ToString("P0", CultureInfo.GetCultureInfo("pt-BR")),
                status, classe, linha, a);
        }).OrderBy(l => l.Categoria, StringComparer.CurrentCulture).ThenBy(l => l.Pessoa, StringComparer.CurrentCulture).ToList());
    }

    private static string Maiuscula(string texto) => texto.Length == 0 ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    private OrcamentoLinha Selecionada() => Selecionado<OrcamentoLinha>(_tabela, "Selecione um orçamento.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Categoria", Estrela(1), comIcone: false, nome: nameof(OrcamentoLinha.Categoria)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(OrcamentoLinha.Status), nameof(OrcamentoLinha.StatusClasse), new DataGridLength(120)));
        _tabela.Columns.Add(TabelaApoio.ColunaProgresso("Gasto no mês", nameof(OrcamentoLinha.PercentualOrdenacao), new DataGridLength(300)));
        TabelaApoio.ConfigurarLinhas<OrcamentoLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private void AbrirFormulario(Orcamento? orcamento)
    {
        var categoria = ComboCategorias(_contexto, TipoCategoria.Despesa, orcamento?.CategoriaId);
        var titular = ComboTitulares(_contexto, orcamento?.TitularId);
        var limite = CampoTexto("Por mês, em reais", TextoValor(orcamento?.LimiteMensal), Entrada.Dinheiro);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Categoria * (inclui as subcategorias)", categoria, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "De quem (vazio = família toda)", titular);
        AdicionarCampo(grade, 1, 1, "Limite mensal *", limite);
        if (MostrarFormulario(orcamento is null ? "Novo orçamento" : "Editar orçamento", grade, () =>
                _contexto.PlanejamentoFinanceiro().DefinirOrcamento(orcamento?.Id,
                    CategoriaEscolhida(categoria) ?? throw new ArgumentException("escolha a categoria."), TitularEscolhido(titular),
                    DecimalOpcional(limite.Text) ?? throw new ArgumentException("informe o limite mensal.")), 560))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AbrirFicha(OrcamentoLinha linha) =>
        FichaDialogo.Mostrar(new Ficha(linha.Categoria, linha.Status, linha.StatusClasse, linha.Disponivel, $"disponível no mês · {linha.Percentual} usado",
            [
                new SecaoFicha("Este mês",
                [
                    new CampoFicha("Limite", linha.Limite),
                    new CampoFicha("Gasto", linha.Gasto),
                    new CampoFicha("Disponível", linha.Disponivel),
                    new CampoFicha("Pessoa", linha.Pessoa)
                ])
            ]),
            new AcaoFicha("Editar", () => AbrirFormulario(linha.Origem.Orcamento)), [], [], new AcaoFicha("Excluir…", () => Excluir(linha)));

    private void Excluir(OrcamentoLinha linha)
    {
        if (!MostrarConfirmacao("Excluir orçamento", $"O orçamento de \"{linha.Categoria}\" ({linha.Pessoa}) será excluído. Os lançamentos não mudam. Continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Orçamento: {linha.Categoria} ({linha.Pessoa})", () => _contexto.PlanejamentoFinanceiro().ExcluirOrcamento(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
