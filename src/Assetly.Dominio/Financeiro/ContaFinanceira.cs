using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

public enum TipoConta
{
    ContaCorrente,
    Poupanca,
    Carteira,
    Investimento,
    CartaoCredito,
    Beneficio,
    Outra
}

/// <summary>
/// Onde o dinheiro está: conta corrente, poupança, carteira (dinheiro vivo), conta da corretora, vale-refeição ou cartão de
/// crédito. O saldo é o saldo inicial (informado numa data) mais os lançamentos pagos a partir dessa data. No cartão, o
/// saldo é a dívida (negativo); as compras entram na fatura conforme o dia de fechamento.
/// </summary>
public sealed class ContaFinanceira
{
    public const int TamanhoMaximoNome = 80;

    public ContaFinanceiraId Id { get; }
    public string Nome { get; private set; } = string.Empty;
    public TipoConta Tipo { get; private set; }
    public string Instituicao { get; private set; } = string.Empty;
    public string Moeda { get; private set; } = "BRL";

    /// <summary>Saldo na data <see cref="SaldoInicialEm"/> (pode ser negativo: cheque especial, fatura em aberto).</summary>
    public decimal SaldoInicial { get; private set; }

    /// <summary>Lançamentos pagos antes desta data já estão no saldo inicial e não são somados de novo.</summary>
    public DateOnly SaldoInicialEm { get; private set; }

    /// <summary>Modo família: pessoa titular da conta (nulo = da casa).</summary>
    public BemId? TitularId { get; private set; }

    public bool Arquivada { get; private set; }

    public decimal? Limite { get; private set; }
    public int? DiaFechamento { get; private set; }
    public int? DiaVencimento { get; private set; }

    /// <summary>Conta de onde a fatura do cartão costuma ser paga.</summary>
    public ContaFinanceiraId? ContaPagamentoId { get; private set; }

    public bool EhCartao => Tipo == TipoConta.CartaoCredito;

    private ContaFinanceira(ContaFinanceiraId id) => Id = id;

    public static ContaFinanceira Criar(string? nome, TipoConta tipo, string? instituicao, string? moeda, decimal saldoInicial, DateOnly saldoInicialEm,
        BemId? titular = null)
    {
        var conta = new ContaFinanceira(ContaFinanceiraId.Nova());
        conta.Atualizar(nome, tipo, instituicao, moeda, saldoInicial, saldoInicialEm, titular);
        return conta;
    }

    public static ContaFinanceira Restaurar(ContaFinanceiraId id, string nome, TipoConta tipo, string instituicao, string moeda, decimal saldoInicial,
        DateOnly saldoInicialEm, BemId? titular, bool arquivada, decimal? limite, int? diaFechamento, int? diaVencimento, ContaFinanceiraId? contaPagamento)
    {
        var conta = new ContaFinanceira(id);
        conta.Atualizar(nome, tipo, instituicao, moeda, saldoInicial, saldoInicialEm, titular);
        conta.Arquivada = arquivada;
        conta.Limite = limite;
        conta.DiaFechamento = diaFechamento;
        conta.DiaVencimento = diaVencimento;
        conta.ContaPagamentoId = contaPagamento;
        return conta;
    }

    public void Atualizar(string? nome, TipoConta tipo, string? instituicao, string? moeda, decimal saldoInicial, DateOnly saldoInicialEm, BemId? titular)
    {
        Nome = Validacao.ExigirTexto(nome, "nome da conta", TamanhoMaximoNome);
        Tipo = tipo;
        Instituicao = Validacao.TextoOpcional(instituicao, "instituição", TamanhoMaximoNome);
        Moeda = Dinheiro.Zero(string.IsNullOrWhiteSpace(moeda) ? "BRL" : moeda).CodigoMoeda;
        SaldoInicial = Math.Round(saldoInicial, 2, MidpointRounding.AwayFromZero);
        SaldoInicialEm = saldoInicialEm;
        TitularId = titular;
    }

    /// <summary>Limite, fechamento e vencimento do cartão de crédito (obrigatórios para cartão).</summary>
    public void DefinirCartao(decimal? limite, int? diaFechamento, int? diaVencimento, ContaFinanceiraId? contaPagamento)
    {
        if (!EhCartao)
        {
            Limite = null;
            DiaFechamento = DiaVencimento = null;
            ContaPagamentoId = null;
            return;
        }

        if (diaFechamento is not (>= 1 and <= 31) || diaVencimento is not (>= 1 and <= 31))
        {
            throw new ArgumentException("informe o dia de fechamento e o dia de vencimento da fatura (de 1 a 31).");
        }

        if (limite is < 0)
        {
            throw new ArgumentException("o limite do cartão não pode ser negativo.");
        }

        if (contaPagamento is not null && contaPagamento.Value.Equals(Id))
        {
            throw new ArgumentException("o cartão não pode pagar a própria fatura.");
        }

        Limite = limite;
        DiaFechamento = diaFechamento;
        DiaVencimento = diaVencimento;
        ContaPagamentoId = contaPagamento;
    }

    public void Arquivar() => Arquivada = true;

    public void Reativar() => Arquivada = false;

    /// <summary>Vencimento da fatura em que entra uma compra feita em <paramref name="dataCompra"/>: compras antes do dia de
    /// fechamento entram na fatura que fecha naquele mês; do dia do fechamento em diante, na do mês seguinte. O vencimento
    /// cai no mesmo mês do fechamento se o dia de vencimento for depois dele, senão no mês seguinte. Identifica a fatura.</summary>
    public DateOnly VencimentoFatura(DateOnly dataCompra)
    {
        if (!EhCartao || DiaFechamento is not { } fechamento || DiaVencimento is not { } vencimento)
        {
            throw new InvalidOperationException("esta conta não é um cartão de crédito com fechamento e vencimento definidos.");
        }

        var mesFechamento = new DateOnly(dataCompra.Year, dataCompra.Month, 1);
        if (dataCompra.Day >= Dia(mesFechamento, fechamento))
        {
            mesFechamento = mesFechamento.AddMonths(1);
        }

        var mesVencimento = vencimento > fechamento ? mesFechamento : mesFechamento.AddMonths(1);
        return new DateOnly(mesVencimento.Year, mesVencimento.Month, Dia(mesVencimento, vencimento));
    }

    /// <summary>Dia de fechamento da fatura que vence em <paramref name="vencimentoFatura"/>.</summary>
    public DateOnly FechamentoDaFatura(DateOnly vencimentoFatura)
    {
        var mesFechamento = DiaVencimento > DiaFechamento ? vencimentoFatura : vencimentoFatura.AddMonths(-1);
        var inicio = new DateOnly(mesFechamento.Year, mesFechamento.Month, 1);
        return new DateOnly(inicio.Year, inicio.Month, Dia(inicio, DiaFechamento!.Value));
    }

    private static int Dia(DateOnly mes, int dia) => Math.Min(dia, DateTime.DaysInMonth(mes.Year, mes.Month));
}
