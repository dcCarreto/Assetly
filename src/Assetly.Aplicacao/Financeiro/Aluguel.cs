using System.Globalization;
using System.Text;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Reajuste calculado: o índice acumulado nos 12 meses antes do aniversário e o novo valor.</summary>
public sealed record CalculoReajuste(DateOnly Aniversario, IndiceReajuste Indice, decimal Percentual, decimal ValorAtual, decimal NovoValor, int MesesComIndice)
{
    /// <summary>Os 12 meses do índice já foram publicados (o do mês anterior ao aniversário sai no começo do mês).</summary>
    public bool Completo => MesesComIndice == 12;
}

/// <summary>Um mês do carnê-leão: aluguel recebido de pessoa física, deduções do locador, imposto e o DARF.</summary>
public sealed record MesCarneLeao(DateOnly Mes, decimal Recebido, decimal Deducoes, decimal Base, decimal ImpostoTabela, decimal Reducao, decimal Imposto,
    decimal AcumuladoDoMesAnterior, decimal Darf, DateOnly Vencimento);

/// <summary>Faixa da tabela progressiva mensal do IR.</summary>
public sealed record FaixaIr(decimal Ate, decimal Aliquota, decimal Deduzir);

/// <summary>
/// Tabelas do imposto mensal (carnê-leão) por vigência. Mudam por lei — atualize aqui a cada mudança e publique uma versão.
/// Desde 2026, a Lei 15.270/2025 reduz o imposto de quem recebe até R$ 7.350 por mês (zero até R$ 5 mil).
/// </summary>
public static class TabelaIrMensal
{
    private static readonly (DateOnly Desde, FaixaIr[] Faixas, bool Redutor2026)[] Vigencias =
    [
        (new DateOnly(2024, 2, 1), [new(2259.20m, 0, 0), new(2826.65m, 0.075m, 169.44m), new(3751.05m, 0.15m, 381.44m), new(4664.68m, 0.225m, 662.77m),
            new(decimal.MaxValue, 0.275m, 896.00m)], false),
        (new DateOnly(2025, 5, 1), [new(2428.80m, 0, 0), new(2826.65m, 0.075m, 182.16m), new(3751.05m, 0.15m, 394.16m), new(4664.68m, 0.225m, 675.49m),
            new(decimal.MaxValue, 0.275m, 908.73m)], false),
        (new DateOnly(2026, 1, 1), [new(2428.80m, 0, 0), new(2826.65m, 0.075m, 182.16m), new(3751.05m, 0.15m, 394.16m), new(4664.68m, 0.225m, 675.49m),
            new(decimal.MaxValue, 0.275m, 908.73m)], true)
    ];

    /// <summary>Dedução mensal por dependente (desde 2015).</summary>
    public const decimal DeducaoDependente = 189.59m;

    public static bool Conhecida(DateOnly mes) => mes >= Vigencias[0].Desde;

    /// <summary>Imposto pela tabela e a redução da Lei 15.270/2025 (calculada sobre os rendimentos tributáveis do mês).</summary>
    public static (decimal Imposto, decimal Reducao) Calcular(DateOnly mes, decimal baseCalculo, decimal rendimentos)
    {
        var vigencia = Vigencias.Last(v => v.Desde <= mes);
        var faixa = vigencia.Faixas.First(f => baseCalculo <= f.Ate);
        var imposto = Math.Max(0, Math.Round(baseCalculo * faixa.Aliquota - faixa.Deduzir, 2, MidpointRounding.AwayFromZero));
        if (!vigencia.Redutor2026 || imposto == 0)
        {
            return (imposto, 0);
        }

        var reducao = rendimentos <= 5000m ? 312.89m : rendimentos <= 7350m ? Math.Round(978.62m - 0.133145m * rendimentos, 2, MidpointRounding.AwayFromZero) : 0m;
        return (imposto, Math.Min(imposto, Math.Max(0, reducao)));
    }
}

/// <summary>
/// Imóvel alugado: contrato, reajuste anual pelo IGP-M ou IPCA (índices do Banco Central, obtidos com as cotações) e o
/// carnê-leão do aluguel recebido de pessoa física — com as deduções do locador (IPTU, condomínio e administração pagos por
/// ele) e o DARF 0190. É um cálculo de apoio: confira no Carnê-Leão Web da Receita.
/// </summary>
public sealed class AluguelImovel(FonteFinanceira fonte, IRepositorioContratosAluguel contratos, IRepositorioIndice indices, IRepositorioImovel imoveis)
{
    public const string CodigoDarfCarneLeao = "0190";

    /// <summary>DARF abaixo disto não é pago: o valor passa para o mês seguinte.</summary>
    public const decimal DarfMinimo = 10m;

    public ContratoAluguel? Contrato(BemId imovel) => contratos.Listar().FirstOrDefault(c => c.Imovel == imovel);

    public IReadOnlyList<ContratoAluguel> Contratos() => contratos.Listar();

    public void SalvarContrato(ContratoAluguel contrato)
    {
        _ = imoveis.BuscarPorBem(contrato.Imovel) ?? throw new Excecao.RecursoNaoEncontradoExcecao("o imóvel não tem ficha.");
        var hoje = DateOnly.FromDateTime(DateTime.Now);
        if (contrato.Inicio > hoje.AddYears(1))
        {
            throw new ArgumentException($"confira o ano do início do contrato ({contrato.Inicio:dd/MM/yyyy}): ele está a mais de um ano no futuro.");
        }

        if (contrato.UltimoReajuste is { } ultimo && (ultimo < contrato.Inicio || ultimo > hoje))
        {
            throw new ArgumentException(ultimo > hoje
                ? "o último reajuste aplicado não pode estar no futuro."
                : "o último reajuste aplicado não pode ser antes do início do contrato.");
        }

        contratos.Salvar(contrato);
    }

    /// <summary>O aniversário mais recente até hoje (nulo se o contrato ainda não fez um ano): com "último reajuste" em branco num
    /// contrato antigo, o reajuste pendente seria o do 1º ano, sobre um valor que provavelmente já foi reajustado.</summary>
    public static DateOnly? UltimoAniversario(ContratoAluguel contrato, DateOnly hoje)
    {
        var anos = hoje.Year - contrato.Inicio.Year - (hoje < contrato.Inicio.AddYears(hoje.Year - contrato.Inicio.Year) ? 1 : 0);
        return anos >= 1 ? contrato.Inicio.AddYears(anos) : null;
    }

    public void ExcluirContrato(BemId imovel) => contratos.Excluir(imovel);

    /// <summary>Índices a buscar (com as cotações) para calcular os reajustes: desde 13 meses antes do próximo aniversário.</summary>
    public IReadOnlyList<(SerieIndice Serie, DateOnly Desde)> SeriesNecessarias() =>
        contratos.Listar().Where(c => c.Indice != IndiceReajuste.Nenhum)
            .GroupBy(c => Serie(c.Indice))
            .Select(g => (g.Key, g.Min(c => c.ProximoReajuste).AddMonths(-13)))
            .ToList();

    public CalculoReajuste? CalcularReajuste(BemId imovel)
    {
        var contrato = Contrato(imovel);
        var valor = imoveis.BuscarPorBem(imovel)?.ValorAluguel?.Valor;
        if (contrato is null || contrato.Indice == IndiceReajuste.Nenhum || valor is null)
        {
            return null;
        }

        var aniversario = contrato.ProximoReajuste;
        var primeiro = new DateOnly(aniversario.Year, aniversario.Month, 1).AddMonths(-12);
        var mensais = indices.Listar(Serie(contrato.Indice)).Where(v => v.Data >= primeiro && v.Data < primeiro.AddMonths(12))
            .GroupBy(v => (v.Data.Year, v.Data.Month)).Select(g => g.First().Valor).ToList();
        var fator = mensais.Aggregate(1m, (acumulado, mes) => acumulado * (1 + mes / 100m));
        var percentual = Math.Round((fator - 1) * 100, 4, MidpointRounding.AwayFromZero);
        // IGP-M negativo: a maioria dos contratos (e a jurisprudência) mantém o valor; o usuário decide ao aplicar.
        var novo = Math.Round(valor.Value * fator, 2, MidpointRounding.AwayFromZero);
        return new CalculoReajuste(aniversario, contrato.Indice, percentual, valor.Value, novo, mensais.Count);
    }

    /// <summary>Aplica o novo valor: na ficha do imóvel e no aluguel programado em Finanças (o recorrente em aberto).</summary>
    public void AplicarReajuste(BemId imovel, decimal novoValor, DateOnly aniversario)
    {
        var contrato = Contrato(imovel) ?? throw new InvalidOperationException("cadastre o contrato de aluguel primeiro.");
        var ficha = imoveis.BuscarPorBem(imovel) ?? throw new Excecao.RecursoNaoEncontradoExcecao("o imóvel não tem ficha.");
        var moeda = ficha.ValorAluguel?.CodigoMoeda ?? "BRL";
        ficha.Atualizar(ficha.Dados() with { ValorAluguel = Dinheiro.De(novoValor, moeda) });
        imoveis.Salvar(ficha);
        var categoria = CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido);
        foreach (var lancamento in fonte.Lancamentos.Listar().Where(l => l.BemId == imovel && l.CategoriaId == categoria && l.Recorrente && l.PagoEm is null))
        {
            lancamento.Atualizar(lancamento.Tipo, lancamento.ContaId, lancamento.ContaDestinoId, Dinheiro.De(novoValor, lancamento.Valor.CodigoMoeda),
                lancamento.Data, lancamento.Descricao, lancamento.CategoriaId, lancamento.TitularId, lancamento.BemId, lancamento.Observacoes);
            fonte.Lancamentos.Salvar(lancamento);
        }

        contratos.Salvar(contrato with { UltimoReajuste = aniversario });
    }

    /// <summary>Carnê-leão do ano: aluguéis recebidos (pagos) de inquilinos pessoa física, menos o que o locador pagou do imóvel
    /// alugado (IPTU, condomínio, administração) e os dependentes; DARF abaixo de R$ 10 passa para o mês seguinte.
    /// Todo imóvel alugado (ou que recebeu aluguel) entra; só fica de fora o que tem contrato com inquilino pessoa jurídica —
    /// o contrato é opcional, e sem ele o aluguel sumia do cálculo.</summary>
    public IReadOnlyList<MesCarneLeao> CarneLeao(int ano, IReadOnlyList<MovimentoFinanceiro> movimentos, int dependentes = 0)
    {
        var aluguel = CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido);
        var pessoaJuridica = contratos.Listar().Where(c => c.InquilinoPessoaJuridica).Select(c => c.Imovel).ToHashSet();
        var contratosPf = imoveis.Listar().Where(i => i.Alugado).Select(i => i.BemId)
            .Concat(contratos.Listar().Select(c => c.Imovel))
            .Concat(movimentos.Where(m => m.Tipo == TipoLancamento.Receita && m.Categoria == aluguel && m.Bem is not null).Select(m => m.Bem!.Value))
            .Where(b => !pessoaJuridica.Contains(b)).ToHashSet();
        var dedutiveis = new[] { CategoriasPadrao.Iptu, CategoriasPadrao.Condominio, CategoriasPadrao.AdministracaoImovel }.Select(CategoriasPadrao.Id).ToHashSet();
        var meses = new List<MesCarneLeao>();
        var acumulado = 0m;
        for (var mes = 1; mes <= 12; mes++)
        {
            var inicio = new DateOnly(ano, mes, 1);
            if (!TabelaIrMensal.Conhecida(inicio))
            {
                continue;
            }

            bool NoMes(MovimentoFinanceiro m) => m.PagoEm is { } pago && pago.Year == ano && pago.Month == mes && m.Bem is { } bem && contratosPf.Contains(bem)
                                                 && m.Moeda == "BRL";
            var recebido = movimentos.Where(m => NoMes(m) && m.Tipo == TipoLancamento.Receita && m.Categoria == aluguel).Sum(m => m.Valor);
            var deducoes = movimentos.Where(m => NoMes(m) && m.Tipo == TipoLancamento.Despesa && m.Categoria is { } c && dedutiveis.Contains(c)).Sum(m => m.Valor);
            var tributavel = Math.Max(0, recebido - deducoes);
            var baseCalculo = Math.Max(0, tributavel - (recebido > 0 ? dependentes * TabelaIrMensal.DeducaoDependente : 0));
            var (tabela, reducao) = TabelaIrMensal.Calcular(inicio, baseCalculo, tributavel);
            var imposto = tabela - reducao;
            var aPagar = imposto + acumulado;
            var darf = aPagar >= DarfMinimo ? aPagar : 0;
            meses.Add(new MesCarneLeao(inicio, recebido, deducoes, baseCalculo, tabela, reducao, imposto, acumulado, darf,
                DiasUteis.UltimoDoMes(inicio.AddMonths(1))));
            acumulado = darf > 0 ? 0 : aPagar;
        }

        return meses;
    }

    public static string CarneLeaoParaTexto(int ano, IReadOnlyList<MesCarneLeao> meses)
    {
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        string R(decimal v) => v.ToString("C", cultura);
        var texto = new StringBuilder();
        texto.AppendLine($"CARNÊ-LEÃO DO ALUGUEL RECEBIDO DE PESSOA FÍSICA — {ano}");
        texto.AppendLine("Mês      Recebido      Deduções      Base          Imposto       Redução       DARF 0190     Vence");
        foreach (var m in meses)
        {
            texto.AppendLine($"{m.Mes:MM/yyyy}  {R(m.Recebido),-12}  {R(m.Deducoes),-12}  {R(m.Base),-12}  {R(m.ImpostoTabela),-12}  {R(m.Reducao),-12}  " +
                             $"{(m.Darf > 0 ? R(m.Darf) : "—"),-12}  {(m.Darf > 0 ? m.Vencimento.ToString("dd/MM/yyyy", cultura) : string.Empty)}");
        }

        texto.AppendLine($"Total de DARF no ano: {R(meses.Sum(m => m.Darf))}.");
        if (meses.LastOrDefault() is { Darf: 0 } ultimo && ultimo.Imposto + ultimo.AcumuladoDoMesAnterior > 0)
        {
            texto.AppendLine($"{R(ultimo.Imposto + ultimo.AcumuladoDoMesAnterior)} ficaram abaixo do DARF mínimo de {R(DarfMinimo)} no fim do ano: " +
                             "esse imposto é acertado na declaração anual.");
        }

        if (meses.Count < 12)
        {
            texto.AppendLine(meses.Count == 0
                ? "A tabela do IR deste ano não está no Assetly: nada foi calculado. Use o Carnê-Leão Web da Receita."
                : $"Os meses antes de {meses[0].Mes:MM/yyyy} ficaram de fora: a tabela do IR deles não está no Assetly.");
        }

        texto.AppendLine("Deduções: IPTU, condomínio e taxa de administração pagos pelo locador e lançados nas Finanças com o imóvel. " +
                         "Aluguel pago por pessoa jurídica tem o imposto retido na fonte e não entra aqui. Confira no Carnê-Leão Web da Receita.");
        return texto.ToString();
    }

    private static SerieIndice Serie(IndiceReajuste indice) => indice == IndiceReajuste.Ipca ? SerieIndice.Ipca : SerieIndice.Igpm;
}
