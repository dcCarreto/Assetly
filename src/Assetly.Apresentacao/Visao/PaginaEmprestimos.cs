using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record EmprestimoLinha(
    EmprestimoId Id, string Descricao, string Credor, string Sistema, string Parcelas, string Proxima, string Saldo, string Juros, string Status,
    string StatusClasse, string LinhaClasse, SituacaoEmprestimo Origem)
{
    public string Detalhe => DetalheLinha.Juntar(Credor, $"{Parcelas} pagas", Sistema);
    public decimal SaldoOrdenacao => Origem.SaldoDevedor;
}

/// <summary>Empréstimos e financiamentos (Price ou SAC): as parcelas aparecem em Lançamentos para pagar; aqui, o saldo devedor e os juros.</summary>
internal sealed class PaginaEmprestimos : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<EmprestimoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Empréstimos";
    public UIElement Conteudo { get; }

    internal PaginaEmprestimos(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar empréstimo ou credor", "Novo empréstimo", () => AbrirFormulario(null));
        _filtro = new FiltroTabela<EmprestimoLinha>(_tabela, l => l.Id, l => $"{l.Descricao} {l.Credor}",
        [
            new("Em aberto", l => !l.Origem.Quitado),
            new("Quitados", l => l.Origem.Quitado),
            new("Todos", _ => true)
        ]) { TextoSemRegistros = "Nenhum empréstimo. Cadastre financiamentos (carro, imóvel), empréstimos e consignados: as parcelas entram em Lançamentos com juros e saldo devedor." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Saldo devedor, juros e parcelas. Clique num empréstimo para ver o contrato e as próximas parcelas.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null), () => AbrirFormulario(Selecionada().Origem.Emprestimo), () => Excluir(Selecionada()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var situacao = _contexto.Emprestimos().Situacao();
        var moeda = ApoioFichas.MoedaPadrao;
        var abertos = situacao.Where(s => !s.Quitado).ToList();
        var proxima = abertos.Where(s => s.Proxima is not null).MinBy(s => s.Proxima!.Vencimento);
        _indicadores.Mostrar(
            new Indicador("Saldo devedor", Formatador.Valor(abertos.Sum(s => s.SaldoDevedor), moeda), $"{abertos.Count} contrato(s) em aberto"),
            new Indicador("Parcelas por mês", Formatador.Valor(abertos.Sum(s => s.Proxima?.Valor ?? 0), moeda), "compromete a renda mensal"),
            new Indicador("Juros a pagar", Formatador.Valor(abertos.Sum(s => s.JurosTotais - s.JurosPagos), moeda), "amortizar antes reduz este valor", null,
                "Juros que ainda serão cobrados até a última parcela. Pagar parcelas antecipadas (amortizar) elimina os juros delas."),
            new Indicador("Próxima parcela", proxima is null ? "—" : Formatador.Prazo(proxima.Proxima!.Vencimento, Hoje()),
                proxima is null ? null : $"{Formatador.Valor(proxima.Proxima!.Valor, moeda)} · {proxima.Emprestimo.Descricao}"));
        var hoje = Hoje();
        _filtro.AtualizarDados(situacao.Select(s =>
        {
            var e = s.Emprestimo;
            var atrasada = s.Proxima is { } proxima && proxima.Vencimento < hoje;
            var (status, classe, linha) = s.Quitado ? ("Quitado", "etiqueta-concluida", "linha-ok")
                : atrasada ? ("Parcela atrasada", "etiqueta-atrasada", "linha-perigo")
                : ("Em dia", "etiqueta-em-dia", "linha-informativa");
            return new EmprestimoLinha(e.Id, e.Descricao, Formatador.TextoOuTraco(e.Credor),
                $"{(e.Sistema == SistemaAmortizacao.Price ? "Price" : "SAC")} · {e.TaxaMensal.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))}% a.m.",
                $"{s.Pagas}/{e.Parcelas}", s.Proxima is { } p ? $"{Formatador.Data(p.Vencimento)} · {Formatador.Valor(p.Valor, moeda)}" : Formatador.TextoOuTraco(null),
                Formatador.Valor(s.SaldoDevedor, moeda), $"{Formatador.Valor(s.JurosPagos, moeda)} de {Formatador.Valor(s.JurosTotais, moeda)}",
                status, classe, linha, s);
        }).ToList());
    }

    private EmprestimoLinha Selecionada() => Selecionado<EmprestimoLinha>(_tabela, "Selecione um empréstimo.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Empréstimo", Estrela(1), comIcone: false, nome: nameof(EmprestimoLinha.Descricao)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(EmprestimoLinha.Status), nameof(EmprestimoLinha.StatusClasse), new DataGridLength(130)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Saldo devedor", nameof(EmprestimoLinha.Saldo), new DataGridLength(140), nameof(EmprestimoLinha.SaldoOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Próxima parcela", nameof(EmprestimoLinha.Proxima), new DataGridLength(200)));
        TabelaApoio.ConfigurarLinhas<EmprestimoLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private void AbrirFormulario(Emprestimo? emprestimo)
    {
        var descricao = CampoTexto("Ex.: Financiamento do carro", emprestimo?.Descricao);
        var tipo = Combo(emprestimo?.Tipo ?? TipoEmprestimo.Financiamento);
        var credor = CampoTexto("Banco ou financeira", emprestimo?.Credor);
        var sistema = Combo(emprestimo?.Sistema ?? SistemaAmortizacao.Price);
        var valor = CampoTexto("Valor emprestado ou financiado", TextoValor(emprestimo?.ValorFinanciado), Entrada.Dinheiro);
        var taxa = CampoTexto("% ao mês (ex.: 1,49)", TextoValor(emprestimo?.TaxaMensal), Entrada.Numero);
        var parcelas = CampoTexto("Quantidade", TextoInteiro(emprestimo?.Parcelas), Entrada.Inteiro);
        var primeiro = DataPicker(emprestimo?.PrimeiroVencimento ?? Hoje().AddMonths(1));
        var conta = ComboContas(_contexto, emprestimo?.ContaId ?? _contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao, filtro: c => !c.EhCartao);
        var titular = ComboTitulares(_contexto, emprestimo?.TitularId);
        var bens = _contexto.RepositorioBem.Listar().Where(b => b.Tipo != TipoBem.Pessoa)
            .OrderBy(b => b.Nome.Valor, StringComparer.CurrentCulture).Select(b => new ItemValor<BemId?>(b.Id, b.Nome.Valor))
            .Prepend(new ItemValor<BemId?>(null, "(nenhum)")).ToList();
        var bem = ApoioFichas.ComboItens(bens, id => id == emprestimo?.BemId);
        var previa = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"] };

        void AtualizarPrevia()
        {
            try
            {
                var simulado = Emprestimo.Criar("x", TipoEmprestimo.Outro, null, ValorEnum<SistemaAmortizacao>(sistema), DecimalOpcional(valor.Text) ?? 0,
                    DecimalOpcional(taxa.Text) ?? 0, InteiroOpcional(parcelas.Text, "parcelas") ?? 0, Hoje(), ContaFinanceiraId.Nova(), null, null).Cronograma();
                // A taxa ao ano ao lado: "18" no campo mensal (pensando em 18% ao ano) vira 628% ao ano e salta aos olhos.
                previa.Text = $"1ª parcela {Formatador.Valor(simulado[0].Valor, ApoioFichas.MoedaPadrao)}, última {Formatador.Valor(simulado[^1].Valor, ApoioFichas.MoedaPadrao)} · "
                              + $"juros no total {Formatador.Valor(simulado.Sum(p => p.Juros), ApoioFichas.MoedaPadrao)} · "
                              + $"{TaxaAnual(DecimalOpcional(taxa.Text) ?? 0):0.##}% ao ano";
            }
            catch (ArgumentException)
            {
                previa.Text = "Preencha valor, taxa e parcelas para ver as prestações.";
            }
        }

        foreach (var campo in new[] { valor, taxa, parcelas })
        {
            campo.TextChanged += (_, _) => AtualizarPrevia();
        }

        sistema.SelectionChanged += (_, _) => AtualizarPrevia();
        AtualizarPrevia();

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Descrição *", descricao);
        AdicionarCampo(grade, 0, 1, "Tipo *", tipo);
        AdicionarCampo(grade, 1, 0, "Credor", credor);
        AdicionarCampo(grade, 1, 1, "Sistema *", sistema);
        AdicionarCampo(grade, 2, 0, "Valor *", valor);
        AdicionarCampo(grade, 2, 1, "Juros ao mês (%) *", taxa);
        AdicionarCampo(grade, 3, 0, "Parcelas *", parcelas);
        AdicionarCampo(grade, 3, 1, "1º vencimento *", primeiro);
        AdicionarCampo(grade, 4, 0, "Pagas pela conta *", conta);
        AdicionarCampo(grade, 4, 1, "Pessoa", titular);
        AdicionarCampo(grade, 5, 0, "Bem financiado", bem);
        AdicionarCampo(grade, 6, 0, "Prestações", previa, ocupaLinhaToda: true);

        var salvou = MostrarFormulario(emprestimo is null ? "Novo empréstimo" : $"Editar: {emprestimo.Descricao}", grade, () =>
        {
            var comando = new EmprestimoComando(descricao.Text, ValorEnum<TipoEmprestimo>(tipo), credor.Text, ValorEnum<SistemaAmortizacao>(sistema),
                DecimalOpcional(valor.Text) ?? throw new ArgumentException("informe o valor."), DecimalOpcional(taxa.Text) ?? 0,
                InteiroOpcional(parcelas.Text, "parcelas") ?? throw new ArgumentException("informe o número de parcelas."), DataObrigatoria(primeiro, "1º vencimento"),
                ContaObrigatoria(conta, "escolha a conta que paga as parcelas."), TitularEscolhido(titular), (bem.SelectedItem as ItemValor<BemId?>)?.Valor);
            if (comando.TaxaMensal > TaxaMensalSuspeita && comando.TaxaMensal != emprestimo?.TaxaMensal
                && !MostrarConfirmacao("Confira a taxa de juros",
                    $"{comando.TaxaMensal:0.##}% ao mês dá {TaxaAnual(comando.TaxaMensal):0.##}% ao ano. O campo é a taxa mensal: se o contrato diz " +
                    $"{comando.TaxaMensal:0.##}% ao ano, informe {(Math.Pow(1 + (double)comando.TaxaMensal / 100, 1 / 12.0) - 1) * 100:0.##}% ao mês.",
                    "Salvar assim mesmo", destrutiva: false))
            {
                throw new OperationCanceledException(); // volta ao formulário para corrigir
            }

            if (emprestimo is null)
            {
                _contexto.Emprestimos().Criar(comando);
            }
            else
            {
                _contexto.Emprestimos().Editar(emprestimo.Id, comando);
            }
        }, 660);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    /// <summary>Acima disto (ao mês) a taxa provavelmente foi digitada ao ano: só rotativo de cartão e agiota cobram mais.</summary>
    private const decimal TaxaMensalSuspeita = 5m;

    private static double TaxaAnual(decimal mensal) => (Math.Pow(1 + (double)mensal / 100, 12) - 1) * 100;

    private void AbrirFicha(EmprestimoLinha linha)
    {
        var s = linha.Origem;
        var moeda = ApoioFichas.MoedaPadrao;
        var proximas = s.Cronograma.Where(p => p.Numero > s.Pagas).Take(6)
            .Select(p => $"{p.Numero}ª  ·  {Formatador.Data(p.Vencimento)}  ·  {Formatador.Valor(p.Valor, moeda)}  (juros {Formatador.Valor(p.Juros, moeda)})");
        FichaDialogo.Mostrar(new Ficha(linha.Descricao, linha.Status, linha.StatusClasse, linha.Saldo,
                $"saldo devedor · {Formatador.TextoEnum(s.Emprestimo.Tipo)}" + (s.Emprestimo.Credor is { Length: > 0 } credor ? $" com {credor}" : string.Empty),
            [
                new SecaoFicha("Contrato",
                [
                    new CampoFicha("Sistema e taxa", linha.Sistema),
                    new CampoFicha("Parcelas pagas", linha.Parcelas),
                    new CampoFicha("Próxima parcela", linha.Proxima),
                    new CampoFicha("Valor financiado", Formatador.Valor(s.Emprestimo.ValorFinanciado, moeda)),
                    new CampoFicha("Juros pagos", linha.Juros),
                    new CampoFicha("Juros a pagar", Formatador.Valor(s.JurosTotais - s.JurosPagos, moeda))
                ]),
                new SecaoFicha("Próximas parcelas", [], s.Quitado ? null : string.Join(Environment.NewLine, proximas))
            ]),
            new AcaoFicha("Editar", () => AbrirFormulario(s.Emprestimo)), [], [new AcaoFicha("Ver todas as parcelas…", () => VerCronograma(s))],
            new AcaoFicha("Excluir…", () => Excluir(linha)));
    }

    private static void VerCronograma(SituacaoEmprestimo situacao)
    {
        var moeda = ApoioFichas.MoedaPadrao;
        var linhas = situacao.Cronograma.Select(p =>
            $"{p.Numero,3}  {Formatador.Data(p.Vencimento)}  {Formatador.Valor(p.Valor, moeda),14}  juros {Formatador.Valor(p.Juros, moeda),12}  saldo {Formatador.Valor(p.SaldoDevedor, moeda),14}{(p.Numero <= situacao.Pagas ? "  ✓" : string.Empty)}");
        var texto = string.Join("\n", linhas.Take(60)) + (situacao.Cronograma.Count > 60 ? $"\n… e mais {situacao.Cronograma.Count - 60} parcelas." : string.Empty);
        MostrarInformacao($"Parcelas: {situacao.Emprestimo.Descricao}", texto);
    }

    private void Excluir(EmprestimoLinha linha)
    {
        if (!MostrarConfirmacao("Excluir empréstimo", $"\"{linha.Descricao}\" e as parcelas em aberto serão excluídos. As já pagas continuam em Lançamentos. {ExclusaoApoio.Aviso} Deseja continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Empréstimo: {linha.Descricao}", () => _contexto.Emprestimos().Excluir(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
