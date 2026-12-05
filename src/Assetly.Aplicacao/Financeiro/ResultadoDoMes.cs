using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>O mês de hoje no Painel: o que entra e o que sai com vencimento no mês (pago ou não), e das saídas quanto já foi
/// pago e quanto ainda falta pagar. Transferências entre contas não entram.</summary>
public sealed record ResultadoDoMes(decimal Entradas, decimal SaidasPagas, decimal SaidasAPagar)
{
    public decimal Saidas => SaidasPagas + SaidasAPagar;

    public decimal Resultado => Entradas - Saidas;

    public static ResultadoDoMes Calcular(IEnumerable<MovimentoFinanceiro> movimentos, DateOnly hoje, string moeda)
    {
        var inicio = new DateOnly(hoje.Year, hoje.Month, 1);
        var fim = inicio.AddMonths(1).AddDays(-1);
        var doMes = movimentos.Where(m => m.Moeda == moeda && m.Data >= inicio && m.Data <= fim).ToList();
        var saidas = doMes.Where(m => m.Tipo == TipoLancamento.Despesa).ToList();
        return new ResultadoDoMes(
            doMes.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor),
            saidas.Where(m => m.PagoEm is not null).Sum(m => m.Valor),
            saidas.Where(m => m.PagoEm is null).Sum(m => m.Valor));
    }
}
