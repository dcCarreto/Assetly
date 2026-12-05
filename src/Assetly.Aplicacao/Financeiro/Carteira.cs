using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Uma venda com o ganho apurado pelo preço médio (base do imposto de renda).</summary>
public sealed record VendaApurada(OperacaoInvestimento Operacao, Ativo Ativo, decimal CustoMedio, decimal ValorLiquido)
{
    public decimal Ganho => ValorLiquido - CustoMedio;
}

public sealed record PosicaoAtivo(
    Ativo Ativo,
    decimal Quantidade,
    decimal PrecoMedio,
    decimal ValorAtual,
    string OrigemValor,
    decimal ResultadoRealizado,
    decimal Proventos,
    IReadOnlyList<VendaApurada> Vendas)
{
    /// <summary>Custo do que ainda está na carteira (quantidade × preço médio).</summary>
    public decimal Investido => Math.Round(Quantidade * PrecoMedio, 2, MidpointRounding.AwayFromZero);

    public decimal ResultadoAberto => ValorAtual - Investido;

    public decimal? Rentabilidade => Investido > 0 ? ResultadoAberto / Investido : null;

    public bool Encerrada => Quantidade <= 0;
}

/// <summary>Uma fatia da carteira: a classe, quanto vale e o peso dela no total.</summary>
public sealed record FatiaCarteira(ClasseAtivo Classe, decimal Valor, decimal Peso);

/// <summary>
/// Posição de cada investimento a partir das operações: quantidade, preço médio (compras somam quantidade e custo; vendas
/// tiram quantidade pelo preço médio, sem mudá-lo — a regra da Receita), resultado das vendas, proventos e valor atual.
/// O valor atual vem da cotação (online ou informada); sem ela, a renda fixa e o Tesouro são calculados pelo indexador
/// (CDI, Selic, IPCA ou taxa fixa) com os índices guardados; sem nada disso, vale o custo.
/// </summary>
public static class Carteira
{
    /// <summary>Peso de cada posição aberta no valor da carteira, só na moeda dada (não soma reais com dólares).</summary>
    public static IReadOnlyDictionary<AtivoId, decimal> Pesos(IEnumerable<PosicaoAtivo> posicoes, string moeda)
    {
        var abertas = Abertas(posicoes, moeda);
        var total = abertas.Sum(p => p.ValorAtual);
        return abertas.ToDictionary(p => p.Ativo.Id, p => p.ValorAtual / total);
    }

    /// <summary>Quanto vale cada classe e o peso dela na carteira, da maior para a menor (a rosca da carteira).</summary>
    public static IReadOnlyList<FatiaCarteira> Composicao(IEnumerable<PosicaoAtivo> posicoes, string moeda)
    {
        var abertas = Abertas(posicoes, moeda);
        var total = abertas.Sum(p => p.ValorAtual);
        return abertas.GroupBy(p => p.Ativo.Classe)
            .Select(g => new FatiaCarteira(g.Key, g.Sum(p => p.ValorAtual), g.Sum(p => p.ValorAtual) / total))
            .OrderByDescending(f => f.Valor).ToList();
    }

    // Só valores positivos: o total nunca é zero quando há alguma posição.
    private static List<PosicaoAtivo> Abertas(IEnumerable<PosicaoAtivo> posicoes, string moeda) =>
        posicoes.Where(p => !p.Encerrada && p.Ativo.Moeda == moeda && p.ValorAtual > 0).ToList();

    public static PosicaoAtivo Posicao(Ativo ativo, IEnumerable<OperacaoInvestimento> operacoes, Func<SerieIndice, IReadOnlyList<ValorIndice>> indices, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(ativo);
        var lista = operacoes.Where(o => o.AtivoId == ativo.Id && o.Data <= hoje).OrderBy(o => o.Data).ThenBy(o => o.Tipo == TipoOperacao.Venda ? 1 : 0).ToList();
        decimal quantidade = 0, custo = 0, realizado = 0, proventos = 0;
        var vendas = new List<VendaApurada>();
        foreach (var operacao in lista)
        {
            switch (operacao.Tipo)
            {
                case TipoOperacao.Compra:
                    quantidade += operacao.Quantidade;
                    custo += operacao.Valor + operacao.Custos;
                    break;
                case TipoOperacao.Venda:
                    var vendida = Math.Min(operacao.Quantidade, quantidade);
                    var custoMedio = quantidade > 0 ? Math.Round(custo * vendida / quantidade, 2, MidpointRounding.AwayFromZero) : 0;
                    var venda = new VendaApurada(operacao, ativo, custoMedio, operacao.Valor - operacao.Custos);
                    vendas.Add(venda);
                    realizado += venda.Ganho;
                    custo -= custoMedio;
                    quantidade -= vendida;
                    if (quantidade <= 0)
                    {
                        quantidade = 0;
                        custo = 0;
                    }

                    break;
                case TipoOperacao.Amortizacao:
                    // Devolução de parte do capital: reduz o custo, não a quantidade.
                    custo = Math.Max(0, custo - operacao.Valor);
                    break;
                default:
                    proventos += operacao.Valor - operacao.ImpostoRetido;
                    break;
            }
        }

        var precoMedio = quantidade > 0 ? custo / quantidade : 0;
        var (valor, origem) = ValorAtual(ativo, lista, quantidade, custo, indices, hoje);
        return new PosicaoAtivo(ativo, quantidade, precoMedio, valor, origem, realizado, proventos, vendas);
    }

    private static (decimal Valor, string Origem) ValorAtual(Ativo ativo, IReadOnlyList<OperacaoInvestimento> operacoes, decimal quantidade, decimal custo,
        Func<SerieIndice, IReadOnlyList<ValorIndice>> indices, DateOnly hoje)
    {
        if (quantidade <= 0)
        {
            return (0, "encerrada");
        }

        if (ativo.Cotacao is { } cotacao)
        {
            return (Math.Round(quantidade * cotacao, 2, MidpointRounding.AwayFromZero), ativo.FonteCotacao == "manual" ? "cotação informada" : "cotação online");
        }

        if (ativo.UsaIndexador && ativo.Indexador is { } indexador && ativo.Taxa is { } taxa
            && ValorRendaFixa(operacoes, indexador, taxa, indices, hoje) is { } calculado)
        {
            return (calculado, NomeIndexador(indexador));
        }

        return (Math.Round(custo, 2, MidpointRounding.AwayFromZero), "custo");
    }

    /// <summary>Cada aplicação rende pelo indexador desde a sua data; um resgate tira a mesma fração de todas. Nulo quando
    /// faltam os índices (CDI, Selic ou IPCA ainda não obtidos).</summary>
    public static decimal? ValorRendaFixa(IReadOnlyList<OperacaoInvestimento> operacoes, Indexador indexador, decimal taxa,
        Func<SerieIndice, IReadOnlyList<ValorIndice>> indices, DateOnly hoje)
    {
        var serie = indexador switch
        {
            Indexador.Cdi => indices(SerieIndice.Cdi),
            Indexador.Selic => indices(SerieIndice.Selic),
            Indexador.Ipca => indices(SerieIndice.Ipca),
            _ => []
        };
        if (indexador != Indexador.Prefixado && serie.Count == 0)
        {
            return null;
        }

        var lotes = new List<(DateOnly Data, decimal Principal)>();
        decimal ValorEm(DateOnly data) => lotes.Sum(l => l.Principal * Fator(indexador, taxa, serie, l.Data, data));
        foreach (var operacao in operacoes.OrderBy(o => o.Data))
        {
            if (operacao.Tipo == TipoOperacao.Compra)
            {
                lotes.Add((operacao.Data, operacao.Valor + operacao.Custos));
            }
            else if (operacao.Tipo is TipoOperacao.Venda or TipoOperacao.Amortizacao)
            {
                var total = ValorEm(operacao.Data);
                var fracao = total <= 0 ? 1 : Math.Min(1, operacao.Valor / total);
                lotes = lotes.Select(l => (l.Data, l.Principal * (1 - fracao))).ToList();
            }
        }

        return Math.Round(ValorEm(hoje), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Quanto R$ 1 aplicado em <paramref name="de"/> vale em <paramref name="ate"/>.</summary>
    public static decimal Fator(Indexador indexador, decimal taxa, IReadOnlyList<ValorIndice> serie, DateOnly de, DateOnly ate)
    {
        if (ate <= de)
        {
            return 1;
        }

        switch (indexador)
        {
            case Indexador.Cdi:
            case Indexador.Selic:
                // Série diária (% ao dia, só dias úteis): acumula os dias depois da aplicação até a data.
                return serie.Where(v => v.Data > de && v.Data <= ate)
                    .Aggregate(1m, (fator, v) => fator * (1 + v.Valor / 100 * taxa / 100));
            case Indexador.Ipca:
                // IPCA do mês (datado no dia 1º) a partir do mês seguinte ao da aplicação, mais a taxa ao ano.
                var primeiroMes = new DateOnly(de.Year, de.Month, 1).AddMonths(1);
                var ipca = serie.Where(v => v.Data >= primeiroMes && v.Data <= ate).Aggregate(1m, (fator, v) => fator * (1 + v.Valor / 100));
                return ipca * TaxaAoAno(taxa, de, ate);
            default:
                return TaxaAoAno(taxa, de, ate);
        }
    }

    // Dias úteis sem os feriados nacionais quando o usuário os obteve (Configurações → Serviços online).
    private static decimal TaxaAoAno(decimal taxa, DateOnly de, DateOnly ate) =>
        (decimal)Math.Pow(1 + (double)taxa / 100, Dominio.Compartilhado.DiasUteis.Entre(de, ate) / 252.0);

    public static string NomeIndexador(Indexador indexador) => indexador switch
    {
        Indexador.Cdi => "calculado pelo CDI",
        Indexador.Selic => "calculado pela Selic",
        Indexador.Ipca => "calculado pelo IPCA",
        _ => "calculado pela taxa"
    };
}
