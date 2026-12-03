using System.Globalization;
using System.Text;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Uma venda no ano com o ganho de capital e o que pode torná-la isenta.</summary>
public sealed record GanhoCapitalVenda(string Bem, TipoBem Tipo, DateOnly VendidoEm, decimal Custo, decimal Venda, decimal Ganho, bool Isento, string Observacao,
    decimal Imposto, DateOnly Vencimento);

/// <summary>
/// Venda de bens: registra a venda (o bem sai de uso) e calcula o ganho de capital do ano (venda menos o valor de aquisição).
/// Isento quando o mês tem vendas de até R$ 35 mil de bens da mesma natureza; imóveis têm outras isenções (único imóvel até
/// R$ 440 mil, reinvestimento em 180 dias) e fatores de redução, que o programa GCAP da Receita aplica — aqui ficam sinalizados.
/// Alíquotas de 15% a 22,5% sobre o ganho; DARF 4600 até o último dia útil do mês seguinte.
/// </summary>
public sealed class GanhoCapital(IRepositorioBem bens, IRepositorioVendasBens vendas)
{
    public const decimal LimitePequenoValor = 35_000m;
    public const decimal LimiteUnicoImovel = 440_000m;
    public const string CodigoDarf = "4600";

    public void RegistrarVenda(BemId id, DateOnly vendidoEm, decimal valor, DateOnly hoje)
    {
        var bem = bens.BuscarPorId(id) ?? throw new Excecao.RecursoNaoEncontradoExcecao("bem não encontrado.");
        if (bem.Tipo == TipoBem.Pessoa)
        {
            throw new InvalidOperationException("pessoas da família não são vendidas.");
        }

        Validacao.ExigirDataNaoFutura(vendidoEm, "data da venda", hoje);
        if (valor <= 0)
        {
            throw new ArgumentException("informe o valor da venda.");
        }

        bem.Descartar();
        bens.Salvar(bem);
        vendas.Salvar(new VendaBem(id, vendidoEm, Dinheiro.De(valor, bem.PrecoCompra?.CodigoMoeda ?? "BRL")));
    }

    public VendaBem? Venda(BemId bem) => vendas.Listar().FirstOrDefault(v => v.Bem == bem);

    public IReadOnlyList<GanhoCapitalVenda> DoAno(int ano)
    {
        var todos = bens.Listar().ToDictionary(b => b.Id);
        var doAno = vendas.Listar().Where(v => v.VendidoEm.Year == ano && v.Valor.CodigoMoeda == "BRL" && todos.ContainsKey(v.Bem)).ToList();
        var imoveisVendidos = vendas.Listar().Where(v => todos.TryGetValue(v.Bem, out var b) && b.Tipo == TipoBem.Imovel).ToList();
        return doAno.OrderBy(v => v.VendidoEm).Select(v =>
        {
            var bem = todos[v.Bem];
            var custo = bem.PrecoCompra?.CodigoMoeda == "BRL" ? bem.PrecoCompra.Valor : 0m;
            var ganho = v.Valor.Valor - custo;
            string observacao;
            bool isento;
            if (ganho <= 0)
            {
                (isento, observacao) = (true, "sem ganho (vendido por menos do que custou)");
            }
            else if (bem.Tipo == TipoBem.Imovel)
            {
                var outro = imoveisVendidos.Any(o => o.Bem != v.Bem && o.VendidoEm <= v.VendidoEm && o.VendidoEm > v.VendidoEm.AddYears(-5));
                isento = false;
                observacao = v.Valor.Valor <= LimiteUnicoImovel && !outro
                    ? "pode ser isento se for o seu único imóvel (venda até R$ 440 mil, sem outra venda de imóvel em 5 anos); aplique os fatores de redução no GCAP"
                    : "isento se o dinheiro comprar outro imóvel residencial em até 180 dias; aplique os fatores de redução no GCAP";
            }
            else
            {
                // Pequeno valor: vendas, no mês, de bens da mesma natureza somando até R$ 35 mil.
                var mesmoMes = doAno.Where(o => o.VendidoEm.Year == v.VendidoEm.Year && o.VendidoEm.Month == v.VendidoEm.Month
                                                && todos[o.Bem].Tipo == bem.Tipo).Sum(o => o.Valor.Valor);
                isento = mesmoMes <= LimitePequenoValor;
                observacao = isento ? "isento: vendas do mês de bens desse tipo até R$ 35 mil" : "vendas do mês acima de R$ 35 mil: ganho tributável";
            }

            var imposto = isento || bem.Tipo == TipoBem.Imovel ? 0m : Imposto(ganho);
            var seguinte = new DateOnly(v.VendidoEm.Year, v.VendidoEm.Month, 1).AddMonths(1);
            return new GanhoCapitalVenda(bem.Nome.Valor, bem.Tipo, v.VendidoEm, custo, v.Valor.Valor, ganho, isento, observacao, imposto, DiasUteis.UltimoDoMes(seguinte));
        }).ToList();
    }

    /// <summary>Alíquotas progressivas do ganho de capital (Lei 13.259/2016).</summary>
    public static decimal Imposto(decimal ganho)
    {
        if (ganho <= 0)
        {
            return 0;
        }

        var faixas = new (decimal Ate, decimal Aliquota)[] { (5_000_000m, 0.15m), (10_000_000m, 0.175m), (30_000_000m, 0.20m), (decimal.MaxValue, 0.225m) };
        var imposto = 0m;
        var anterior = 0m;
        foreach (var (ate, aliquota) in faixas)
        {
            imposto += (Math.Min(ganho, ate) - anterior) * aliquota;
            if (ganho <= ate)
            {
                break;
            }

            anterior = ate;
        }

        return Math.Round(imposto, 2, MidpointRounding.AwayFromZero);
    }

    public static string ParaTexto(IReadOnlyList<GanhoCapitalVenda> vendas)
    {
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        string R(decimal v) => v.ToString("C", cultura);
        var texto = new StringBuilder();
        texto.AppendLine();
        texto.AppendLine("GANHO DE CAPITAL — VENDA DE BENS (apoio ao programa GCAP da Receita)");
        texto.AppendLine(new string('-', 78));
        if (vendas.Count == 0)
        {
            texto.AppendLine("Nenhuma venda de bem registrada no ano.");
            return texto.ToString();
        }

        foreach (var v in vendas)
        {
            texto.AppendLine($"{v.Bem} — vendido em {v.VendidoEm.ToString("dd/MM/yyyy", cultura)} por {R(v.Venda)} (custo {R(v.Custo)}; ganho {R(v.Ganho)})");
            texto.AppendLine($"    {v.Observacao}" + (v.Imposto > 0 ? $" · imposto estimado {R(v.Imposto)} — DARF {CodigoDarf} até {v.Vencimento.ToString("dd/MM/yyyy", cultura)}" : string.Empty));
        }

        return texto.ToString();
    }
}
