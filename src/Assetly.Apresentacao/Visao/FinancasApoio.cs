using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Apresentacao.Visao;

/// <summary>Listas de escolha e rótulos comuns às páginas do módulo Finanças.</summary>
internal static class FinancasApoio
{
    internal const string TituloModulo = "Finanças";
    private const string Nenhum = "(nenhum)";

    /// <summary>Contas ativas (e a já escolhida, mesmo arquivada). <paramref name="textoNenhuma"/>: inclui a opção vazia.</summary>
    internal static ComboBox ComboContas(ContextoAplicacao contexto, ContaFinanceiraId? selecionada, string? textoNenhuma = null,
        Func<ContaFinanceira, bool>? filtro = null)
    {
        var contas = contexto.RepositorioContaFinanceira.Listar()
            .Where(c => (!c.Arquivada && (filtro?.Invoke(c) ?? true)) || c.Id == selecionada)
            .Select(c => new ItemValor<ContaFinanceiraId?>(c.Id, NomeConta(c)))
            .ToList();
        if (textoNenhuma is not null)
        {
            contas.Insert(0, new ItemValor<ContaFinanceiraId?>(null, textoNenhuma));
        }

        if (contas.Count == 0)
        {
            throw new InvalidOperationException("cadastre primeiro uma conta ou cartão na aba Contas.");
        }

        return ApoioFichas.ComboItens(contas, id => id == selecionada);
    }

    internal static ContaFinanceiraId? ContaEscolhida(ComboBox combo) => ApoioFichas.ValorItem<ContaFinanceiraId?>(combo, "escolha a conta");

    internal static ContaFinanceiraId ContaObrigatoria(ComboBox combo, string mensagem) =>
        ContaEscolhida(combo) ?? throw new ArgumentException(mensagem);

    /// <summary>Categorias do tipo, principais seguidas das subcategorias ("Moradia › Aluguel"); ocultas só se já escolhidas.</summary>
    internal static void PreencherCategorias(ComboBox combo, ContextoAplicacao contexto, TipoCategoria tipo, CategoriaId? selecionada)
    {
        var todas = contexto.RepositorioCategoria.Listar();
        var nomes = NomesCategorias(todas);
        var itens = todas.Where(c => c.Tipo == tipo && (!c.Oculta || c.Id == selecionada))
            .Select(c => new ItemValor<CategoriaId?>(c.Id, nomes(c.Id)))
            .OrderBy(i => i.Texto, StringComparer.CurrentCulture)
            .Prepend(new ItemValor<CategoriaId?>(null, "(sem categoria)"))
            .ToList();
        combo.ItemsSource = itens;
        combo.SelectedItem = itens.FirstOrDefault(i => i.Valor == selecionada) ?? itens[0];
    }

    internal static ComboBox ComboCategorias(ContextoAplicacao contexto, TipoCategoria tipo, CategoriaId? selecionada)
    {
        var combo = ApoioFichas.ComboItens(new List<ItemValor<CategoriaId?>>());
        PreencherCategorias(combo, contexto, tipo, selecionada);
        return combo;
    }

    internal static CategoriaId? CategoriaEscolhida(ComboBox combo) => (combo.SelectedItem as ItemValor<CategoriaId?>)?.Valor;

    /// <summary>Pessoas cadastradas (bens do tipo Pessoa): o titular de contas e lançamentos.</summary>
    internal static ComboBox ComboTitulares(ContextoAplicacao contexto, BemId? selecionado) =>
        ComboDeBens(contexto, selecionado, b => b.Tipo == TipoBem.Pessoa);

    /// <summary>Imóveis, veículos e outros bens em uso (e o já escolhido): o bem de que o lançamento trata (IPTU, IPVA, seguro).</summary>
    internal static ComboBox ComboBensDoLancamento(ContextoAplicacao contexto, BemId? selecionado) =>
        ComboDeBens(contexto, selecionado, b => b.Tipo != TipoBem.Pessoa && b.Status is StatusBem.Ativo or StatusBem.EmManutencao);

    private static ComboBox ComboDeBens(ContextoAplicacao contexto, BemId? selecionado, Func<Bem, bool> filtro)
    {
        var bens = contexto.RepositorioBem.Listar()
            .Where(b => filtro(b) || b.Id == selecionado)
            .OrderBy(b => b.Nome.Valor, StringComparer.CurrentCulture)
            .Select(b => new ItemValor<BemId?>(b.Id, b.Nome.Valor))
            .Prepend(new ItemValor<BemId?>(null, Nenhum))
            .ToList();
        return ApoioFichas.ComboItens(bens, id => id == selecionado);
    }

    /// <summary>A pessoa ou o bem escolhido num combo de <see cref="ComboTitulares"/> ou <see cref="ComboBensDoLancamento"/>.</summary>
    internal static BemId? TitularEscolhido(ComboBox combo) => (combo.SelectedItem as ItemValor<BemId?>)?.Valor;

    internal static string NomeConta(ContaFinanceira conta) =>
        conta.Arquivada ? $"{conta.Nome} (arquivada)" : conta.Moeda == ApoioFichas.MoedaPadrao ? conta.Nome : $"{conta.Nome} ({conta.Moeda})";

    internal static Func<CategoriaId?, string> NomesCategorias(IReadOnlyList<Categoria> todas)
    {
        var porId = todas.ToDictionary(c => c.Id);
        return id => id is { } valor && porId.TryGetValue(valor, out var categoria)
            ? categoria.PaiId is { } pai && porId.TryGetValue(pai, out var principal) ? $"{principal.Nome} › {categoria.Nome}" : categoria.Nome
            : Formatador.TextoOuTraco(null);
    }

    /// <summary>Efeito do movimento visto de fora (receita +, despesa −, transferência sem sinal).</summary>
    internal static decimal ValorComSinal(MovimentoFinanceiro movimento) => movimento.Tipo switch
    {
        TipoLancamento.Receita => movimento.Valor,
        TipoLancamento.Despesa => -movimento.Valor,
        _ => movimento.Valor
    };

    /// <summary>"+ R$ 6.500,00" e "− R$ 160,22" em reais; em outra moeda, o formato da moeda com o sinal.</summary>
    internal static string ValorComSinalTexto(decimal valor, string moeda) =>
        moeda == ApoioFichas.MoedaPadrao ? (valor > 0 ? "+ " : string.Empty) + CartaoApoio.Centavos(valor) : Formatador.Valor(valor, moeda);

    internal static string ClasseEtiqueta(StatusLancamento status) => status switch
    {
        StatusLancamento.Pago => "etiqueta-paga",
        StatusLancamento.Atrasado => "etiqueta-atrasada",
        _ => "etiqueta-pendente"
    };

    internal static string ClasseLinha(StatusLancamento status) => status switch
    {
        StatusLancamento.Pago => "linha-ok",
        StatusLancamento.Atrasado => "linha-perigo",
        _ => "linha-informativa"
    };

    internal static (string Texto, string Classe, string Linha) Status(StatusFatura status) => status switch
    {
        StatusFatura.Paga => ("Paga", "etiqueta-paga", "linha-ok"),
        StatusFatura.Vencida => ("Vencida", "etiqueta-vencida", "linha-perigo"),
        StatusFatura.Fechada => ("Fechada", "etiqueta-a-vencer", "linha-aviso"),
        _ => ("Aberta", "etiqueta-aberto", "linha-informativa")
    };

    internal static string Origem(OrigemMovimento origem) => origem switch
    {
        OrigemMovimento.DespesaBem => "Conta de bem",
        OrigemMovimento.Manutencao => "Manutenção",
        OrigemMovimento.Abastecimento => "Abastecimento",
        OrigemMovimento.GastoSaude => "Gasto de saúde",
        OrigemMovimento.Investimento => "Investimento",
        _ => "Lançamento"
    };

    /// <summary>Onde o valor e a data de um registro de outro módulo são editados.</summary>
    internal static string ModuloDeOrigem(OrigemMovimento origem) => origem switch
    {
        OrigemMovimento.Manutencao => "Manutenções",
        OrigemMovimento.Abastecimento => "Automóveis › Abastecimentos",
        OrigemMovimento.GastoSaude => "Gastos de saúde",
        OrigemMovimento.Investimento => "Investimentos › Operações",
        _ => "Automóveis ou Imóveis (aba de contas)"
    };

    internal static DateOnly InicioMes(DateOnly dia) => new(dia.Year, dia.Month, 1);

    /// <summary>Lançamentos do mês na moeda padrão — base da Visão geral de Finanças e do resultado do mês no Painel.</summary>
    internal static List<MovimentoFinanceiro> MovimentosDoMes(IEnumerable<MovimentoFinanceiro> movimentos, DateOnly hoje) =>
        movimentos.Where(m => m.Data >= InicioMes(hoje) && m.Data <= FimMes(hoje) && m.Moeda == ApoioFichas.MoedaPadrao).ToList();

    internal static DateOnly FimMes(DateOnly dia) => InicioMes(dia).AddMonths(1).AddDays(-1);
}
