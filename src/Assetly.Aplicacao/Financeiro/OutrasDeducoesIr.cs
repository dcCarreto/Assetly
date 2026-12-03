using System.Globalization;
using System.Text;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Educação de uma pessoa no ano: o pago e o que pode ser deduzido (limite anual por pessoa).</summary>
public sealed record EducacaoIr(string Pessoa, decimal Pago, decimal Dedutivel);

/// <summary>
/// As outras deduções da declaração completa a partir das categorias do financeiro: instrução (escola e faculdade, até
/// R$ 3.561,50 por pessoa), previdência oficial (INSS), previdência privada PGBL (até 12% da renda tributável), pensão
/// alimentícia judicial e doações incentivadas. Só despesas pagas no ano, em reais.
/// </summary>
public sealed record OutrasDeducoesIr(int Ano, IReadOnlyList<EducacaoIr> Educacao, decimal Inss, decimal Pgbl, decimal RendaTributavel, decimal Pensao,
    decimal Doacoes)
{
    public const decimal LimiteEducacao = 3561.50m;
    public const decimal PercentualPgbl = 0.12m;

    public decimal PgblDedutivel => RendaTributavel > 0 ? Math.Min(Pgbl, Math.Round(RendaTributavel * PercentualPgbl, 2)) : Pgbl;

    public static OutrasDeducoesIr Calcular(int ano, IReadOnlyList<MovimentoFinanceiro> movimentos, Func<BemId, string> nome)
    {
        bool Pago(MovimentoFinanceiro m) => m.PagoEm?.Year == ano && m.Moeda == "BRL";
        decimal Soma(TipoLancamento tipo, params string[] chaves)
        {
            var ids = chaves.Select(CategoriasPadrao.Id).ToHashSet();
            return movimentos.Where(m => Pago(m) && m.Tipo == tipo && m.Categoria is { } c && ids.Contains(c)).Sum(m => m.Valor);
        }

        var escola = CategoriasPadrao.Id(CategoriasPadrao.Escola);
        var educacao = movimentos.Where(m => Pago(m) && m.Tipo == TipoLancamento.Despesa && m.Categoria == escola)
            .GroupBy(m => m.Titular is { } t ? nome(t) : "(sem pessoa: informe a pessoa no lançamento)")
            .Select(g => new EducacaoIr(g.Key, g.Sum(m => m.Valor), Math.Min(g.Sum(m => m.Valor), LimiteEducacao)))
            .OrderBy(e => e.Pessoa, StringComparer.CurrentCulture).ToList();
        var renda = Soma(TipoLancamento.Receita, CategoriasPadrao.Salario, "receita/13-ferias", "receita/autonomo", CategoriasPadrao.AluguelRecebido);
        return new OutrasDeducoesIr(ano, educacao, Soma(TipoLancamento.Despesa, CategoriasPadrao.PrevidenciaOficial),
            Soma(TipoLancamento.Despesa, CategoriasPadrao.PrevidenciaPgbl), renda, Soma(TipoLancamento.Despesa, CategoriasPadrao.Pensao),
            Soma(TipoLancamento.Despesa, CategoriasPadrao.Doacoes));
    }

    public string ParaTexto()
    {
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        string R(decimal v) => v.ToString("C", cultura);
        var texto = new StringBuilder();
        texto.AppendLine();
        texto.AppendLine("OUTRAS DEDUÇÕES (declaração completa) — das categorias do financeiro, pagas no ano");
        texto.AppendLine(new string('-', 78));
        foreach (var e in Educacao)
        {
            texto.AppendLine($"Instrução — {e.Pessoa}: pago {R(e.Pago)} · dedutível {R(e.Dedutivel)} (limite {R(LimiteEducacao)} por pessoa)");
        }

        if (Educacao.Count == 0)
        {
            texto.AppendLine("Instrução: nada lançado na categoria \"Escola e faculdade\" (cursos livres, idiomas e livros não são dedutíveis).");
        }

        texto.AppendLine($"Previdência oficial (INSS pago como autônomo ou doméstico): {R(Inss)}");
        texto.AppendLine($"Previdência privada PGBL: pago {R(Pgbl)} · dedutível {R(PgblDedutivel)} (até 12% da renda tributável lançada: {R(RendaTributavel)}; " +
                         "VGBL não deduz; só vale para quem também contribui ao INSS)");
        texto.AppendLine($"Pensão alimentícia (judicial ou por escritura): {R(Pensao)}");
        texto.AppendLine($"Doações incentivadas (fundos da criança, do idoso...): {R(Doacoes)} — o limite (6% do imposto) é calculado pelo programa da Receita.");
        return texto.ToString();
    }
}
