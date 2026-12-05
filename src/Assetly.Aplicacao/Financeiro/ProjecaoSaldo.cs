namespace Assetly.Aplicacao.Financeiro;

/// <summary>Um degrau do saldo: o saldo depois do que entra e sai naquele dia.</summary>
public sealed record DegrauSaldo(DateOnly Data, decimal Saldo, IReadOnlyList<MovimentoFinanceiro> Movimentos);

/// <summary>
/// Projeção do saldo das contas (sem cartões nem arquivadas, numa moeda) de hoje ao fim do mês, um degrau por dia com
/// movimento. Mesma regra do previsto de <see cref="LivroCaixa.Saldos"/>: o que ainda vence no mês (o atrasado conta hoje)
/// e o que já foi pago com data futura (conta no dia do pagamento); por isso o último degrau é o previsto no fim do mês.
/// </summary>
public static class ProjecaoSaldo
{
    public static IReadOnlyList<DegrauSaldo> Calcular(IEnumerable<SaldoConta> saldos, IEnumerable<MovimentoFinanceiro> movimentos, DateOnly hoje, string moeda)
    {
        var contas = saldos.Where(s => !s.Conta.EhCartao && !s.Conta.Arquivada && s.Conta.Moeda == moeda).Select(s => s.Conta).ToList();
        var fimDoMes = new DateOnly(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month));
        var saldo = saldos.Where(s => contas.Contains(s.Conta)).Sum(s => s.Atual);
        var degraus = new List<DegrauSaldo> { new(hoje, saldo, []) };
        var porDia = movimentos
            .Select(m => (Movimento: m, Quando: m.PagoEm is { } pago
                ? (pago > hoje && pago <= fimDoMes ? pago : (DateOnly?)null)
                : m.Data <= fimDoMes ? (m.Data < hoje ? hoje : m.Data) : null))
            .Where(x => x.Quando is not null)
            .Select(x => (x.Movimento, Quando: x.Quando!.Value,
                Efeito: contas.Sum(c => x.Movimento.PagoEm is null && x.Movimento.Data < c.SaldoInicialEm ? 0 : x.Movimento.EfeitoEm(c.Id))))
            .Where(x => x.Efeito != 0)
            .GroupBy(x => x.Quando)
            .OrderBy(g => g.Key);
        foreach (var dia in porDia)
        {
            saldo += dia.Sum(x => x.Efeito);
            degraus.Add(new DegrauSaldo(dia.Key, saldo, dia.Select(x => x.Movimento).ToList()));
        }

        return degraus;
    }
}
