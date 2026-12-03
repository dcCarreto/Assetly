using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Saude;

/// <summary>
/// O que se paga e quem está coberto num convênio: a mensalidade (que vira um gasto de saúde dedutível por mês, a partir de
/// <see cref="Desde"/>), o dia do vencimento, os beneficiários, as carências e o CNPJ da operadora (a Receita pede).
/// </summary>
public sealed record PlanoConvenio
{
    public static readonly PlanoConvenio Vazio = new(null, 10, null, null, null, null);

    public Dinheiro? Mensalidade { get; }
    public int DiaVencimento { get; }
    public DateOnly? Desde { get; }
    public string Beneficiarios { get; }
    public string Carencias { get; }
    public string CnpjOperadora { get; }

    public PlanoConvenio(Dinheiro? mensalidade, int diaVencimento, DateOnly? desde, string? beneficiarios, string? carencias, string? cnpjOperadora)
    {
        if (mensalidade is { Valor: <= 0 })
        {
            throw new ArgumentException("a mensalidade deve ser maior que zero.");
        }

        if (diaVencimento is < 1 or > 31)
        {
            throw new ArgumentException("o dia do vencimento vai de 1 a 31.");
        }

        Mensalidade = mensalidade;
        DiaVencimento = diaVencimento;
        Desde = mensalidade is null ? null : desde;
        Beneficiarios = Validacao.TextoOpcional(beneficiarios, "beneficiários", 240);
        Carencias = Validacao.TextoOpcional(carencias, "carências", 500);
        CnpjOperadora = CpfCnpj.Normalizar(cnpjOperadora, "CNPJ da operadora");
    }

    /// <summary>Vencimento da mensalidade no mês (dia 31 em fevereiro cai no último dia).</summary>
    public DateOnly VencimentoNoMes(int ano, int mes) => new(ano, mes, Math.Min(DiaVencimento, DateTime.DaysInMonth(ano, mes)));
}
