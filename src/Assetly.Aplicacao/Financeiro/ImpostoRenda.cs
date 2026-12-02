using System.Globalization;
using System.Text;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public enum GrupoIr
{
    Comum,
    DayTrade,
    Fii,
    Cripto
}

/// <param name="Resultado">Ganho (+) ou perda (−) do mês no grupo, já sem o ganho isento.</param>
/// <param name="Base">O que é tributado depois de compensar os prejuízos anteriores.</param>
public sealed record ApuracaoGrupo(GrupoIr Grupo, decimal Vendas, decimal Resultado, decimal PrejuizoCompensado, decimal Base, decimal Aliquota,
    decimal Imposto, decimal PrejuizoAcumulado);

/// <param name="Darf6015">Renda variável (ações, ETFs, BDRs, FIIs, day trade) a pagar no mês, já abatido o IR retido e
/// somado o que ficou abaixo de R$ 10 nos meses anteriores. Zero quando fica para o próximo mês.</param>
/// <param name="Darf4600">Ganho de capital em criptomoedas.</param>
public sealed record ApuracaoMes(DateOnly Mes, IReadOnlyList<ApuracaoGrupo> Grupos, decimal VendasAcoes, decimal GanhoIsentoAcoes, decimal GanhoIsentoCripto,
    decimal IrRetido, decimal Darf6015, decimal Darf4600, decimal AcumuladoParaProximo, DateOnly Vencimento)
{
    public decimal ImpostoRendaVariavel => Grupos.Where(g => g.Grupo != GrupoIr.Cripto).Sum(g => g.Imposto);

    public bool TemMovimento => Grupos.Any(g => g.Vendas > 0) || VendasAcoes > 0;
}

/// <param name="Codigo">Código sugerido de Bens e Direitos (vazio quando não há um claro — conferir no programa da Receita).</param>
public sealed record BemDireitoFinanceiro(string Codigo, string Discriminacao, decimal SituacaoAnterior, decimal SituacaoAtual);

public sealed record ResumoIrFinanceiro(
    int Ano,
    IReadOnlyList<ApuracaoMes> Meses,
    IReadOnlyList<BemDireitoFinanceiro> Bens,
    decimal GanhoIsentoAcoes,
    decimal Dividendos,
    decimal RendimentosFii,
    decimal RendaFixaIsenta,
    decimal Jcp,
    decimal RendaFixaTributada,
    decimal IrRetidoRendaFixa,
    decimal PrejuizoComum,
    decimal PrejuizoDayTrade,
    decimal PrejuizoFii)
{
    public string ParaTexto()
    {
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        string R(decimal valor) => valor.ToString("C", cultura);
        var texto = new StringBuilder();
        texto.AppendLine();
        texto.AppendLine("INVESTIMENTOS E CONTAS");
        texto.AppendLine(new string('=', 78));
        texto.AppendLine();
        texto.AppendLine("BENS E DIREITOS — INVESTIMENTOS E CONTAS (pelo custo de aquisição; contas pelo saldo)");
        texto.AppendLine(new string('-', 78));
        if (Bens.Count == 0)
        {
            texto.AppendLine("Nenhum investimento ou conta com saldo em 31/12.");
        }

        foreach (var bem in Bens)
        {
            texto.AppendLine($"{(bem.Codigo.Length > 0 ? $"[{bem.Codigo}] " : "[código: confira] ")}{bem.Discriminacao}");
            texto.AppendLine($"    situação em 31/12/{Ano - 1}: {R(bem.SituacaoAnterior)} · em 31/12/{Ano}: {R(bem.SituacaoAtual)}");
        }

        texto.AppendLine();
        texto.AppendLine("RENDIMENTOS ISENTOS E NÃO TRIBUTÁVEIS");
        texto.AppendLine(new string('-', 78));
        texto.AppendLine($"Lucros e dividendos recebidos: {R(Dividendos)}");
        texto.AppendLine($"Ganhos líquidos em ações (vendas de até R$ 20.000 no mês): {R(GanhoIsentoAcoes)}");
        texto.AppendLine($"Rendimentos de fundos imobiliários (FII): {R(RendimentosFii)}");
        texto.AppendLine($"Rendimentos de LCI, LCA, CRI, CRA, poupança e outros isentos (resgatados): {R(RendaFixaIsenta)}");
        texto.AppendLine();
        texto.AppendLine("RENDIMENTOS SUJEITOS À TRIBUTAÇÃO EXCLUSIVA/DEFINITIVA");
        texto.AppendLine(new string('-', 78));
        texto.AppendLine($"Juros sobre capital próprio (líquido): {R(Jcp)}");
        texto.AppendLine($"Rendimentos de aplicações financeiras (CDB, Tesouro, resgatados, já descontado o IR): {R(RendaFixaTributada)}");
        texto.AppendLine();
        texto.AppendLine("RENDA VARIÁVEL — GANHOS LÍQUIDOS OU PERDAS (mês a mês)");
        texto.AppendLine(new string('-', 78));
        var comMovimento = Meses.Where(m => m.TemMovimento).ToList();
        if (comMovimento.Count == 0)
        {
            texto.AppendLine("Nenhuma venda de ações, ETFs, BDRs, FIIs ou cripto no ano.");
        }

        foreach (var mes in comMovimento)
        {
            var grupos = string.Join(" · ", mes.Grupos.Where(g => g.Vendas > 0 || g.Resultado != 0)
                .Select(g => $"{NomeGrupo(g.Grupo)}: resultado {R(g.Resultado)}, imposto {R(g.Imposto)}"));
            texto.AppendLine($"{mes.Mes.ToString("MM/yyyy", cultura)}  {grupos}");
            if (mes.GanhoIsentoAcoes > 0)
            {
                texto.AppendLine($"    ações isentas (vendas de {R(mes.VendasAcoes)}): ganho {R(mes.GanhoIsentoAcoes)}");
            }

            if (mes.Darf6015 > 0 || mes.Darf4600 > 0)
            {
                texto.AppendLine($"    DARF: {(mes.Darf6015 > 0 ? $"6015 {R(mes.Darf6015)} " : string.Empty)}{(mes.Darf4600 > 0 ? $"4600 {R(mes.Darf4600)} " : string.Empty)}— vence {mes.Vencimento.ToString("dd/MM/yyyy", cultura)}");
            }
        }

        texto.AppendLine();
        texto.AppendLine($"Prejuízos a compensar em 31/12/{Ano}: operações comuns {R(PrejuizoComum)} · day trade {R(PrejuizoDayTrade)} · FII {R(PrejuizoFii)}");
        texto.AppendLine("Cálculo de apoio: confira com as notas de corretagem e os informes de rendimentos antes de declarar.");
        return texto.ToString();
    }

    public static string NomeGrupo(GrupoIr grupo) => grupo switch
    {
        GrupoIr.DayTrade => "Day trade",
        GrupoIr.Fii => "FII",
        GrupoIr.Cripto => "Cripto",
        _ => "Operações comuns"
    };
}

/// <summary>
/// Imposto de renda dos investimentos, pelas regras da Receita para pessoa física: apuração mensal da renda variável em
/// grupos com prejuízos próprios (operações comuns em ações, ETFs e BDRs a 15%, com isenção para ações quando as vendas do
/// mês somam até R$ 20 mil; day trade a 20%; FII a 20%), IR retido na fonte abatido, DARF 6015 (abaixo de R$ 10 fica para o
/// mês seguinte); cripto com isenção até R$ 35 mil de vendas no mês e 15% no DARF 4600. E o resumo anual para o IRPF.
/// </summary>
public static class ImpostoRenda
{
    public const decimal IsencaoAcoes = 20_000m;
    public const decimal IsencaoCripto = 35_000m;
    public const decimal DarfMinimo = 10m;

    // shortcut: prejuízo de day trade só compensa day trade e o de operações comuns só as comuns (o mais conservador);
    // cripto sem compensação de perdas e sempre a 15% (sem as faixas acima de R$ 5 milhões).
    public static IReadOnlyList<ApuracaoMes> Apurar(IEnumerable<VendaApurada> vendas, int ano)
    {
        var lista = vendas.Where(v => v.Operacao.Data.Year <= ano).ToList();
        if (lista.Count == 0)
        {
            return Enumerable.Range(1, 12).Select(m => MesVazio(new DateOnly(ano, m, 1))).ToList();
        }

        var prejuizo = new Dictionary<GrupoIr, decimal> { [GrupoIr.Comum] = 0, [GrupoIr.DayTrade] = 0, [GrupoIr.Fii] = 0 };
        decimal acumulado = 0, irRetidoSobrando = 0;
        var meses = new List<ApuracaoMes>();
        var primeiro = new DateOnly(lista.Min(v => v.Operacao.Data).Year, lista.Min(v => v.Operacao.Data).Month, 1);
        for (var mes = primeiro; mes <= new DateOnly(ano, 12, 1); mes = mes.AddMonths(1))
        {
            var doMes = lista.Where(v => v.Operacao.Data.Year == mes.Year && v.Operacao.Data.Month == mes.Month).ToList();
            if (mes.Year != ano && doMes.Count == 0)
            {
                continue;
            }

            var grupos = new List<ApuracaoGrupo>();

            // Operações comuns: ações (com isenção) + ETFs e BDRs (sem isenção).
            var comuns = doMes.Where(v => !v.Operacao.DayTrade && v.Ativo.Classe is ClasseAtivo.Acao or ClasseAtivo.Etf or ClasseAtivo.Bdr).ToList();
            var acoes = comuns.Where(v => v.Ativo.Classe == ClasseAtivo.Acao).ToList();
            var vendasAcoes = acoes.Sum(v => v.Operacao.Valor);
            var resultadoAcoes = acoes.Sum(v => v.Ganho);
            var resultadoOutros = comuns.Where(v => v.Ativo.Classe != ClasseAtivo.Acao).Sum(v => v.Ganho);
            var isento = vendasAcoes <= IsencaoAcoes && resultadoAcoes > 0 ? resultadoAcoes : 0;
            grupos.Add(Grupo(GrupoIr.Comum, comuns.Sum(v => v.Operacao.Valor), resultadoAcoes - isento + resultadoOutros, 0.15m, prejuizo));

            var dayTrade = doMes.Where(v => v.Operacao.DayTrade && v.Ativo.Classe is ClasseAtivo.Acao or ClasseAtivo.Etf or ClasseAtivo.Bdr).ToList();
            grupos.Add(Grupo(GrupoIr.DayTrade, dayTrade.Sum(v => v.Operacao.Valor), dayTrade.Sum(v => v.Ganho), 0.20m, prejuizo));

            var fii = doMes.Where(v => v.Ativo.Classe == ClasseAtivo.Fii).ToList();
            grupos.Add(Grupo(GrupoIr.Fii, fii.Sum(v => v.Operacao.Valor), fii.Sum(v => v.Ganho), 0.20m, prejuizo));

            var cripto = doMes.Where(v => v.Ativo.Classe == ClasseAtivo.Cripto).ToList();
            var vendasCripto = cripto.Sum(v => v.Operacao.Valor);
            var ganhoCripto = Math.Max(0, cripto.Sum(v => v.Ganho));
            var criptoIsento = vendasCripto <= IsencaoCripto;
            var impostoCripto = criptoIsento ? 0 : Math.Round(ganhoCripto * 0.15m, 2, MidpointRounding.AwayFromZero);
            grupos.Add(new ApuracaoGrupo(GrupoIr.Cripto, vendasCripto, criptoIsento ? 0 : ganhoCripto, 0, criptoIsento ? 0 : ganhoCripto, 0.15m, impostoCripto, 0));

            var irRetido = doMes.Where(v => v.Ativo.EhRendaVariavel).Sum(v => v.Operacao.ImpostoRetido);
            var devido = grupos.Where(g => g.Grupo != GrupoIr.Cripto).Sum(g => g.Imposto);
            var abatido = Math.Min(devido, irRetido + irRetidoSobrando);
            irRetidoSobrando = irRetido + irRetidoSobrando - abatido;
            if (mes.Month == 12)
            {
                irRetidoSobrando = 0; // o IR retido que sobra no ano vai para a declaração, não para o ano seguinte
            }

            var aPagar = devido - abatido + acumulado;
            var darf = aPagar >= DarfMinimo ? aPagar : 0;
            acumulado = aPagar >= DarfMinimo ? 0 : aPagar;
            meses.Add(new ApuracaoMes(mes, grupos, vendasAcoes, isento, criptoIsento ? ganhoCripto : 0, irRetido, darf,
                impostoCripto, acumulado, UltimoDiaUtil(mes.AddMonths(1))));
        }

        return Enumerable.Range(1, 12).Select(m => meses.FirstOrDefault(x => x.Mes == new DateOnly(ano, m, 1)) ?? MesVazio(new DateOnly(ano, m, 1))).ToList();
    }

    private static ApuracaoGrupo Grupo(GrupoIr grupo, decimal vendas, decimal resultado, decimal aliquota, Dictionary<GrupoIr, decimal> prejuizo)
    {
        decimal compensado = 0, baseCalculo = 0;
        if (resultado > 0)
        {
            compensado = Math.Min(prejuizo[grupo], resultado);
            baseCalculo = resultado - compensado;
            prejuizo[grupo] -= compensado;
        }
        else
        {
            prejuizo[grupo] += -resultado;
        }

        return new ApuracaoGrupo(grupo, vendas, resultado, compensado, baseCalculo, aliquota,
            Math.Round(baseCalculo * aliquota, 2, MidpointRounding.AwayFromZero), prejuizo[grupo]);
    }

    private static ApuracaoMes MesVazio(DateOnly mes) =>
        new(mes, [], 0, 0, 0, 0, 0, 0, 0, UltimoDiaUtil(mes.AddMonths(1)));

    // shortcut: último dia útil considera só fins de semana (sem feriados nacionais).
    public static DateOnly UltimoDiaUtil(DateOnly mes)
    {
        var dia = new DateOnly(mes.Year, mes.Month, DateTime.DaysInMonth(mes.Year, mes.Month));
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            dia = dia.AddDays(-1);
        }

        return dia;
    }

    /// <summary>Resumo do ano para a declaração: bens e direitos (investimentos pelo custo, contas pelo saldo), rendimentos
    /// isentos e exclusivos e a apuração mensal.</summary>
    public static ResumoIrFinanceiro Resumir(int ano, IReadOnlyList<Ativo> ativos, IReadOnlyList<OperacaoInvestimento> operacoes,
        IReadOnlyList<ContaFinanceira> contas, IReadOnlyList<MovimentoFinanceiro> movimentos, Func<Assetly.Aplicacao.Servico.SerieIndice, IReadOnlyList<Assetly.Aplicacao.Servico.ValorIndice>> indices)
    {
        var fimAno = new DateOnly(ano, 12, 31);
        var fimAnterior = new DateOnly(ano - 1, 12, 31);
        var posicoes = ativos.Select(a => Carteira.Posicao(a, operacoes, indices, fimAno)).ToList();
        var vendas = posicoes.SelectMany(p => p.Vendas).ToList();
        var meses = Apurar(vendas, ano);

        var doAno = operacoes.Where(o => o.Data.Year == ano).ToList();
        var porId = ativos.ToDictionary(a => a.Id);
        decimal Soma(Func<OperacaoInvestimento, Ativo, bool> filtro, Func<OperacaoInvestimento, decimal> valor) =>
            doAno.Where(o => porId.ContainsKey(o.AtivoId) && filtro(o, porId[o.AtivoId])).Sum(valor);

        var vendasRendaFixa = vendas.Where(v => v.Operacao.Data.Year == ano && v.Ativo.UsaIndexador).ToList();
        var bens = new List<BemDireitoFinanceiro>();
        foreach (var ativo in ativos.Where(a => a.Moeda == "BRL"))
        {
            var atual = Carteira.Posicao(ativo, operacoes, indices, fimAno).Investido;
            var anterior = Carteira.Posicao(ativo, operacoes, indices, fimAnterior).Investido;
            if (atual > 0 || anterior > 0)
            {
                var detalhe = $"{Quantidade(Carteira.Posicao(ativo, operacoes, indices, fimAno).Quantidade)} {(ativo.Codigo.Length > 0 ? ativo.Codigo : ativo.Nome)}";
                bens.Add(new BemDireitoFinanceiro(CodigoBem(ativo), $"{ativo.Nome} — {detalhe}{(ativo.Cnpj.Length > 0 ? $" · CNPJ {ativo.Cnpj}" : string.Empty)}", anterior, atual));
            }
        }

        foreach (var conta in contas.Where(c => !c.EhCartao && c.Moeda == "BRL"))
        {
            var atual = Math.Max(0, LivroCaixa.Saldo(conta, movimentos, fimAno));
            var anterior = conta.SaldoInicialEm > fimAnterior ? 0 : Math.Max(0, LivroCaixa.Saldo(conta, movimentos, fimAnterior));
            if (atual > 0 || anterior > 0)
            {
                var codigo = conta.Tipo switch { TipoConta.ContaCorrente => "06-01", TipoConta.Poupanca => "04-01", _ => string.Empty };
                bens.Add(new BemDireitoFinanceiro(codigo, $"{NomeTipoConta(conta.Tipo)} {conta.Nome}{(conta.Instituicao.Length > 0 ? $" — {conta.Instituicao}" : string.Empty)}", anterior, atual));
            }
        }

        var ultimoMes = meses.LastOrDefault(m => m.Grupos.Count > 0);
        decimal Prejuizo(GrupoIr grupo) => ultimoMes?.Grupos.FirstOrDefault(g => g.Grupo == grupo)?.PrejuizoAcumulado ?? 0;
        return new ResumoIrFinanceiro(ano, meses, bens,
            meses.Sum(m => m.GanhoIsentoAcoes),
            Soma((o, _) => o.Tipo == TipoOperacao.Dividendo, o => o.Valor - o.ImpostoRetido),
            Soma((o, a) => o.Tipo == TipoOperacao.Rendimento && a.Classe == ClasseAtivo.Fii, o => o.Valor - o.ImpostoRetido),
            vendasRendaFixa.Where(v => v.Ativo.IsentoIr).Sum(v => Math.Max(0, v.Ganho))
                + Soma((o, a) => o.Tipo == TipoOperacao.Rendimento && a.IsentoIr && a.Classe != ClasseAtivo.Fii, o => o.Valor),
            Soma((o, _) => o.Tipo == TipoOperacao.Jcp, o => o.Valor - o.ImpostoRetido),
            vendasRendaFixa.Where(v => !v.Ativo.IsentoIr).Sum(v => Math.Max(0, v.Ganho - v.Operacao.ImpostoRetido)),
            vendasRendaFixa.Where(v => !v.Ativo.IsentoIr).Sum(v => v.Operacao.ImpostoRetido),
            Prejuizo(GrupoIr.Comum), Prejuizo(GrupoIr.DayTrade), Prejuizo(GrupoIr.Fii));
    }

    /// <summary>Código sugerido de Bens e Direitos; vazio quando depende do caso (conferir no programa da Receita).</summary>
    public static string CodigoBem(Ativo ativo) => ativo?.Classe switch
    {
        ClasseAtivo.Acao => "03-01",
        ClasseAtivo.Fii => "07-03",
        ClasseAtivo.RendaFixa => ativo.IsentoIr ? "04-03" : "04-02",
        ClasseAtivo.TesouroDireto => "04-02",
        ClasseAtivo.Cripto => ativo.Codigo.StartsWith("BTC", StringComparison.Ordinal) ? "08-01" : "08-02",
        _ => string.Empty
    };

    private static string NomeTipoConta(TipoConta tipo) => tipo switch
    {
        TipoConta.ContaCorrente => "Conta corrente",
        TipoConta.Poupanca => "Poupança",
        TipoConta.Investimento => "Conta em corretora",
        TipoConta.Carteira => "Dinheiro em espécie",
        TipoConta.Beneficio => "Benefício",
        _ => "Conta"
    };

    private static string Quantidade(decimal quantidade) => quantidade.ToString("#,##0.########", CultureInfo.GetCultureInfo("pt-BR"));
}
