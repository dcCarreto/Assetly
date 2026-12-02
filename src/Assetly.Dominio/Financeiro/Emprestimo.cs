using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

public enum TipoEmprestimo
{
    Emprestimo,
    Financiamento,
    Consignado,
    Outro
}

/// <summary>Price: parcelas iguais (juros caem e amortização sobe). SAC: amortização igual (parcelas caem).</summary>
public enum SistemaAmortizacao
{
    Price,
    Sac
}

public sealed record ParcelaEmprestimo(int Numero, DateOnly Vencimento, decimal Valor, decimal Juros, decimal Amortizacao, decimal SaldoDevedor);

/// <summary>Empréstimo ou financiamento: as parcelas viram lançamentos a pagar na conta escolhida, uma por mês.</summary>
public sealed class Emprestimo
{
    public const int TamanhoMaximoTexto = 80;
    public const int MaximoParcelas = 420;

    public EmprestimoId Id { get; }
    public string Descricao { get; private set; } = string.Empty;
    public TipoEmprestimo Tipo { get; private set; }
    public string Credor { get; private set; } = string.Empty;
    public SistemaAmortizacao Sistema { get; private set; }
    public decimal ValorFinanciado { get; private set; }

    /// <summary>Juros ao mês, em % (1,5 = 1,5% a.m.).</summary>
    public decimal TaxaMensal { get; private set; }

    public int Parcelas { get; private set; }
    public DateOnly PrimeiroVencimento { get; private set; }
    public ContaFinanceiraId ContaId { get; private set; }
    public BemId? TitularId { get; private set; }

    /// <summary>O bem financiado (carro, imóvel), se houver.</summary>
    public BemId? BemId { get; private set; }

    private Emprestimo(EmprestimoId id) => Id = id;

    public static Emprestimo Criar(string? descricao, TipoEmprestimo tipo, string? credor, SistemaAmortizacao sistema, decimal valorFinanciado,
        decimal taxaMensal, int parcelas, DateOnly primeiroVencimento, ContaFinanceiraId conta, BemId? titular, BemId? bem)
    {
        var emprestimo = new Emprestimo(EmprestimoId.Novo());
        emprestimo.Atualizar(descricao, tipo, credor, sistema, valorFinanciado, taxaMensal, parcelas, primeiroVencimento, conta, titular, bem);
        return emprestimo;
    }

    public static Emprestimo Restaurar(EmprestimoId id, string descricao, TipoEmprestimo tipo, string credor, SistemaAmortizacao sistema,
        decimal valorFinanciado, decimal taxaMensal, int parcelas, DateOnly primeiroVencimento, ContaFinanceiraId conta, BemId? titular, BemId? bem)
    {
        var emprestimo = new Emprestimo(id);
        emprestimo.Atualizar(descricao, tipo, credor, sistema, valorFinanciado, taxaMensal, parcelas, primeiroVencimento, conta, titular, bem);
        return emprestimo;
    }

    public void Atualizar(string? descricao, TipoEmprestimo tipo, string? credor, SistemaAmortizacao sistema, decimal valorFinanciado, decimal taxaMensal,
        int parcelas, DateOnly primeiroVencimento, ContaFinanceiraId conta, BemId? titular, BemId? bem)
    {
        if (valorFinanciado <= 0)
        {
            throw new ArgumentException("informe o valor emprestado ou financiado.");
        }

        if (taxaMensal is < 0 or > 30)
        {
            throw new ArgumentException("a taxa de juros deve ser de 0% a 30% ao mês.");
        }

        if (parcelas is < 1 or > MaximoParcelas)
        {
            throw new ArgumentException($"o número de parcelas deve ser de 1 a {MaximoParcelas}.");
        }

        Descricao = Validacao.ExigirTexto(descricao, "descrição", TamanhoMaximoTexto);
        Tipo = tipo;
        Credor = Validacao.TextoOpcional(credor, "credor", TamanhoMaximoTexto);
        Sistema = sistema;
        ValorFinanciado = Math.Round(valorFinanciado, 2, MidpointRounding.AwayFromZero);
        TaxaMensal = taxaMensal;
        Parcelas = parcelas;
        PrimeiroVencimento = primeiroVencimento;
        ContaId = conta;
        TitularId = titular;
        BemId = bem;
    }

    /// <summary>As parcelas com juros, amortização e saldo devedor depois de cada uma. A última acerta os centavos.</summary>
    public IReadOnlyList<ParcelaEmprestimo> Cronograma()
    {
        var taxa = TaxaMensal / 100;
        var saldo = ValorFinanciado;
        var prestacao = taxa == 0
            ? Math.Round(ValorFinanciado / Parcelas, 2, MidpointRounding.AwayFromZero)
            : Math.Round(ValorFinanciado * taxa / (1 - (decimal)Math.Pow(1 + (double)taxa, -Parcelas)), 2, MidpointRounding.AwayFromZero);
        var amortizacaoSac = Math.Round(ValorFinanciado / Parcelas, 2, MidpointRounding.AwayFromZero);
        var parcelas = new List<ParcelaEmprestimo>(Parcelas);
        for (var numero = 1; numero <= Parcelas; numero++)
        {
            var juros = Math.Round(saldo * taxa, 2, MidpointRounding.AwayFromZero);
            var amortizacao = numero == Parcelas ? saldo : Sistema == SistemaAmortizacao.Price ? prestacao - juros : amortizacaoSac;
            amortizacao = Math.Min(amortizacao, saldo);
            saldo -= amortizacao;
            parcelas.Add(new ParcelaEmprestimo(numero, PrimeiroVencimento.AddMonths(numero - 1), amortizacao + juros, juros, amortizacao, saldo));
        }

        return parcelas;
    }
}
