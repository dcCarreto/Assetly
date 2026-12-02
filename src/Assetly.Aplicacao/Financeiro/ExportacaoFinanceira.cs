using System.Text.Json;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Todos os repositórios do financeiro (para exportar, importar e comparar na sincronização).</summary>
public sealed record DadosFinanceiros(FonteFinanceira Fonte, IRepositorioOrcamento Orcamentos, IRepositorioMeta Metas, IRepositorioEmprestimo Emprestimos,
    IRepositorioRegraCategorizacao Regras);

/// <summary>
/// O financeiro na exportação em JSON e na impressão digital da sincronização. Cada coleção só entra quando tem algo (quem
/// não usa o financeiro continua com a mesma impressão digital de antes); das categorias do sistema, só as que o usuário
/// renomeou ou ocultou. Cotações e índices são obtidos de novo em cada computador e ficam fora da comparação.
/// </summary>
public static class ExportacaoFinanceira
{
    public static bool Vazio(DadosFinanceiros dados)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return dados.Fonte.Contas.Listar().Count == 0 && dados.Fonte.Lancamentos.Listar().Count == 0 && dados.Fonte.Ativos.Listar().Count == 0;
    }

    public static void Montar(DadosFinanceiros dados, Dictionary<string, object?> conteudo, bool paraComparacao)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(conteudo);
        var f = dados.Fonte;
        var padrao = CategoriasPadrao.Todas.ToDictionary(d => CategoriasPadrao.Id(d.Chave), d => d.Nome);

        Colecao(conteudo, "contasFinanceiras", f.Contas.Listar().OrderBy(c => c.Id.Valor).Select(c => Registro(
            ("id", c.Id.Valor), ("nome", c.Nome), ("tipo", c.Tipo.ToString()), ("instituicao", c.Instituicao), ("moeda", c.Moeda),
            ("saldoInicial", c.SaldoInicial), ("saldoInicialEm", c.SaldoInicialEm), ("titularId", c.TitularId?.Valor), ("arquivada", c.Arquivada ? true : null),
            ("limite", c.Limite), ("diaFechamento", c.DiaFechamento), ("diaVencimento", c.DiaVencimento), ("contaPagamentoId", c.ContaPagamentoId?.Valor))));
        Colecao(conteudo, "categoriasFinanceiras", f.Categorias.Listar()
            .Where(c => !c.Sistema || c.Oculta || padrao.GetValueOrDefault(c.Id) != c.Nome).OrderBy(c => c.Id.Valor).Select(c => Registro(
                ("id", c.Id.Valor), ("nome", c.Nome), ("tipo", c.Tipo.ToString()), ("paiId", c.PaiId?.Valor), ("sistema", c.Sistema ? true : null),
                ("oculta", c.Oculta ? true : null))));
        Colecao(conteudo, "lancamentos", f.Lancamentos.Listar().OrderBy(l => l.Id.Valor).Select(l => Registro(
            ("id", l.Id.Valor), ("tipo", l.Tipo.ToString()), ("contaId", l.ContaId.Valor), ("contaDestinoId", l.ContaDestinoId?.Valor),
            ("valor", new { valor = l.Valor.Valor, moeda = l.Valor.CodigoMoeda }), ("data", l.Data), ("pagoEm", l.PagoEm), ("descricao", l.Descricao),
            ("categoriaId", l.CategoriaId?.Valor), ("titularId", l.TitularId?.Valor), ("bemId", l.BemId?.Valor), ("observacoes", l.Observacoes),
            ("parcela", l.Parcela), ("totalParcelas", l.TotalParcelas), ("grupoId", l.GrupoId), ("recorrente", l.Recorrente ? true : null),
            ("idExterno", l.IdExterno), ("faturaReferencia", l.FaturaReferencia), ("origem", l.Origem?.ToString()), ("origemId", l.OrigemId))));
        Colecao(conteudo, "vinculosFinanceiros", f.Vinculos.Listar().OrderBy(v => v.Origem).ThenBy(v => v.OrigemId).Select(v => Registro(
            ("origem", v.Origem.ToString()), ("origemId", v.OrigemId), ("contaId", v.Conta?.Valor), ("categoriaId", v.Categoria?.Valor), ("titularId", v.Titular?.Valor))));
        if (f.Configuracao.Obter().ContaPadrao is { } contaPadrao)
        {
            conteudo["configuracaoFinanceira"] = new Dictionary<string, object?> { ["contaPadraoId"] = contaPadrao.Valor };
        }

        Colecao(conteudo, "orcamentos", dados.Orcamentos.Listar().OrderBy(o => o.Id.Valor).Select(o => Registro(
            ("id", o.Id.Valor), ("categoriaId", o.CategoriaId.Valor), ("titularId", o.TitularId?.Valor), ("limiteMensal", o.LimiteMensal))));
        Colecao(conteudo, "metas", dados.Metas.Listar().OrderBy(m => m.Id.Valor).Select(m => Registro(
            ("id", m.Id.Valor), ("nome", m.Nome), ("valorAlvo", m.ValorAlvo), ("prazo", m.Prazo), ("contaId", m.ContaId?.Valor),
            ("guardado", m.Guardado == 0 ? null : m.Guardado))));
        Colecao(conteudo, "ativos", f.Ativos.Listar().OrderBy(a => a.Id.Valor).Select(a =>
        {
            var registro = Registro(("id", a.Id.Valor), ("nome", a.Nome), ("codigo", a.Codigo), ("classe", a.Classe.ToString()), ("moeda", a.Moeda),
                ("contaId", a.ContaId?.Valor), ("titularId", a.TitularId?.Valor), ("indexador", a.Indexador?.ToString()), ("taxa", a.Taxa),
                ("vencimento", a.Vencimento), ("isentoIr", a.IsentoIr ? true : null), ("cnpj", a.Cnpj), ("arquivado", a.Arquivado ? true : null));
            // A cotação informada à mão é do usuário; a obtida online cada computador busca de novo.
            if (!paraComparacao || a.FonteCotacao == "manual")
            {
                Opcional(registro, "cotacao", a.Cotacao);
                Opcional(registro, "cotacaoEm", a.CotacaoEm);
                Opcional(registro, "fonteCotacao", a.FonteCotacao);
            }

            return registro;
        }));
        Colecao(conteudo, "operacoesInvestimento", f.Operacoes.Listar().OrderBy(o => o.Id.Valor).Select(o => Registro(
            ("id", o.Id.Valor), ("ativoId", o.AtivoId.Valor), ("tipo", o.Tipo.ToString()), ("data", o.Data), ("quantidade", o.Quantidade == 0 ? null : o.Quantidade),
            ("valor", o.Valor), ("custos", o.Custos == 0 ? null : o.Custos), ("impostoRetido", o.ImpostoRetido == 0 ? null : o.ImpostoRetido),
            ("dayTrade", o.DayTrade ? true : null), ("observacao", o.Observacao))));
        Colecao(conteudo, "emprestimos", dados.Emprestimos.Listar().OrderBy(e => e.Id.Valor).Select(e => Registro(
            ("id", e.Id.Valor), ("descricao", e.Descricao), ("tipo", e.Tipo.ToString()), ("credor", e.Credor), ("sistema", e.Sistema.ToString()),
            ("valorFinanciado", e.ValorFinanciado), ("taxaMensal", e.TaxaMensal), ("parcelas", e.Parcelas), ("primeiroVencimento", e.PrimeiroVencimento),
            ("contaId", e.ContaId.Valor), ("titularId", e.TitularId?.Valor), ("bemId", e.BemId?.Valor))));
        Colecao(conteudo, "regrasCategorizacao", dados.Regras.Listar().OrderBy(r => r.Id.Valor).Select(r => Registro(
            ("id", r.Id.Valor), ("contem", r.Contem), ("categoriaId", r.CategoriaId.Valor), ("titularId", r.TitularId?.Valor))));
    }

    /// <summary>O financeiro lido de uma exportação, antes de gravar.</summary>
    public sealed record Lote(List<ContaFinanceira> Contas, List<Categoria> Categorias, List<Lancamento> Lancamentos, List<VinculoFinanceiro> Vinculos,
        ContaFinanceiraId? ContaPadrao, List<Orcamento> Orcamentos, List<Meta> Metas, List<Ativo> Ativos, List<OperacaoInvestimento> Operacoes,
        List<Emprestimo> Emprestimos, List<RegraCategorizacao> Regras);

    /// <summary>Lê (e valida) o financeiro de uma exportação; nada é gravado. <paramref name="bemExiste"/> diz se a pessoa ou o
    /// bem citado existirá depois da importação (senão a referência fica vazia).</summary>
    public static Lote Ler(JsonElement conteudo, Func<BemId, bool> bemExiste)
    {
        ArgumentNullException.ThrowIfNull(bemExiste);
        BemId? Bem(JsonElement e, string campo) => GOpcional(e, campo) is { } id && bemExiste(new BemId(id)) ? new BemId(id) : null;

        var contas = Ler(conteudo, "contasFinanceiras", e => ContaFinanceira.Restaurar(new ContaFinanceiraId(G(e, "id")), S(e, "nome") ?? string.Empty,
            E<TipoConta>(e, "tipo"), S(e, "instituicao") ?? string.Empty, S(e, "moeda") ?? "BRL", Dec(e, "saldoInicial") ?? 0, Data(e, "saldoInicialEm") ?? DateOnly.MinValue,
            Bem(e, "titularId"), B(e, "arquivada"), Dec(e, "limite"), I(e, "diaFechamento"), I(e, "diaVencimento"),
            GOpcional(e, "contaPagamentoId") is { } pagamento ? new ContaFinanceiraId(pagamento) : null));
        var categorias = Ler(conteudo, "categoriasFinanceiras", e => Categoria.Restaurar(new CategoriaId(G(e, "id")), S(e, "nome") ?? string.Empty,
            E<TipoCategoria>(e, "tipo"), GOpcional(e, "paiId") is { } pai ? new CategoriaId(pai) : null, B(e, "sistema"), B(e, "oculta")));
        var lancamentos = Ler(conteudo, "lancamentos", e => Lancamento.Restaurar(new LancamentoId(G(e, "id")), E<TipoLancamento>(e, "tipo"),
            new ContaFinanceiraId(G(e, "contaId")), GOpcional(e, "contaDestinoId") is { } destino ? new ContaFinanceiraId(destino) : null, Dinheiro(e, "valor"),
            Data(e, "data") ?? throw new ArgumentException("data do lançamento é obrigatória."), Data(e, "pagoEm"), S(e, "descricao") ?? string.Empty,
            GOpcional(e, "categoriaId") is { } categoria ? new CategoriaId(categoria) : null, Bem(e, "titularId"), Bem(e, "bemId"), S(e, "observacoes") ?? string.Empty,
            I(e, "parcela"), I(e, "totalParcelas"), GOpcional(e, "grupoId"), B(e, "recorrente"), S(e, "idExterno") ?? string.Empty, Data(e, "faturaReferencia"),
            S(e, "origem") is { Length: > 0 } origem ? Enum.Parse<OrigemLancamento>(origem) : null, GOpcional(e, "origemId")));
        var vinculos = Ler(conteudo, "vinculosFinanceiros", e => new VinculoFinanceiro(E<OrigemMovimento>(e, "origem"), G(e, "origemId"),
            GOpcional(e, "contaId") is { } conta ? new ContaFinanceiraId(conta) : null, GOpcional(e, "categoriaId") is { } categoria ? new CategoriaId(categoria) : null,
            Bem(e, "titularId")));
        var orcamentos = Ler(conteudo, "orcamentos", e => Orcamento.Restaurar(new OrcamentoId(G(e, "id")), new CategoriaId(G(e, "categoriaId")), Bem(e, "titularId"),
            Dec(e, "limiteMensal") ?? 0));
        var metas = Ler(conteudo, "metas", e => Meta.Restaurar(new MetaId(G(e, "id")), S(e, "nome") ?? string.Empty, Dec(e, "valorAlvo") ?? 0, Data(e, "prazo"),
            GOpcional(e, "contaId") is { } conta ? new ContaFinanceiraId(conta) : null, Dec(e, "guardado") ?? 0));
        var ativos = Ler(conteudo, "ativos", e => Ativo.Restaurar(new AtivoId(G(e, "id")), S(e, "nome") ?? string.Empty, S(e, "codigo") ?? string.Empty,
            E<ClasseAtivo>(e, "classe"), S(e, "moeda") ?? "BRL", GOpcional(e, "contaId") is { } conta ? new ContaFinanceiraId(conta) : null, Bem(e, "titularId"),
            S(e, "indexador") is { Length: > 0 } indexador ? Enum.Parse<Indexador>(indexador) : null, Dec(e, "taxa"), Data(e, "vencimento"), B(e, "isentoIr"),
            S(e, "cnpj") ?? string.Empty, Dec(e, "cotacao"), Campo(e, "cotacaoEm")?.GetDateTimeOffset(), S(e, "fonteCotacao") ?? string.Empty, B(e, "arquivado")));
        var operacoes = Ler(conteudo, "operacoesInvestimento", e => OperacaoInvestimento.Restaurar(new OperacaoInvestimentoId(G(e, "id")), new AtivoId(G(e, "ativoId")),
            E<TipoOperacao>(e, "tipo"), Data(e, "data") ?? throw new ArgumentException("data da operação é obrigatória."), Dec(e, "quantidade") ?? 0, Dec(e, "valor") ?? 0,
            Dec(e, "custos") ?? 0, Dec(e, "impostoRetido") ?? 0, B(e, "dayTrade"), S(e, "observacao") ?? string.Empty));
        var emprestimos = Ler(conteudo, "emprestimos", e => Emprestimo.Restaurar(new EmprestimoId(G(e, "id")), S(e, "descricao") ?? string.Empty,
            E<TipoEmprestimo>(e, "tipo"), S(e, "credor") ?? string.Empty, E<SistemaAmortizacao>(e, "sistema"), Dec(e, "valorFinanciado") ?? 0, Dec(e, "taxaMensal") ?? 0,
            I(e, "parcelas") ?? 0, Data(e, "primeiroVencimento") ?? throw new ArgumentException("1º vencimento é obrigatório."), new ContaFinanceiraId(G(e, "contaId")),
            Bem(e, "titularId"), Bem(e, "bemId")));
        var regras = Ler(conteudo, "regrasCategorizacao", e => RegraCategorizacao.Restaurar(new RegraCategorizacaoId(G(e, "id")), S(e, "contem") ?? string.Empty,
            new CategoriaId(G(e, "categoriaId")), Bem(e, "titularId")));

        var padrao = Campo(conteudo, "configuracaoFinanceira") is { } configuracao && GOpcional(configuracao, "contaPadraoId") is { } contaPadrao
            ? new ContaFinanceiraId(contaPadrao) : (ContaFinanceiraId?)null;
        return new Lote(contas, categorias, lancamentos, vinculos, padrao, orcamentos, metas, ativos, operacoes, emprestimos, regras);
    }

    /// <summary>Grava o que foi lido (atualiza os registros com o mesmo id). Devolve quantos registros foram gravados.</summary>
    public static int Gravar(DadosFinanceiros dados, Lote lote)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(lote);
        var f = dados.Fonte;
        var (contas, categorias, lancamentos, vinculos) = (lote.Contas, lote.Categorias, lote.Lancamentos, lote.Vinculos);
        var (orcamentos, metas, ativos, operacoes, emprestimos, regras) = (lote.Orcamentos, lote.Metas, lote.Ativos, lote.Operacoes, lote.Emprestimos, lote.Regras);

        // Ordem das dependências: contas e categorias antes de quem aponta para elas.
        contas.ForEach(f.Contas.Salvar);
        f.Categorias.SalvarTodos(categorias.OrderBy(c => c.PaiId is null ? 0 : 1));
        var contasExistentes = f.Contas.Listar().Select(c => c.Id).ToHashSet();
        var validos = lancamentos.Where(l => contasExistentes.Contains(l.ContaId) && (l.ContaDestinoId is null || contasExistentes.Contains(l.ContaDestinoId.Value))).ToList();
        f.Lancamentos.SalvarTodos(validos);
        vinculos.ForEach(f.Vinculos.Salvar);
        if (lote.ContaPadrao is { } padrao && contasExistentes.Contains(padrao))
        {
            f.Configuracao.Salvar(f.Configuracao.Obter() with { ContaPadrao = padrao });
        }

        var categoriasExistentes = f.Categorias.Listar().Select(c => c.Id).ToHashSet();
        orcamentos.Where(o => categoriasExistentes.Contains(o.CategoriaId)).ToList().ForEach(dados.Orcamentos.Salvar);
        metas.ForEach(dados.Metas.Salvar);
        ativos.ForEach(f.Ativos.Salvar);
        var ativosExistentes = f.Ativos.Listar().Select(a => a.Id).ToHashSet();
        var operacoesValidas = operacoes.Where(o => ativosExistentes.Contains(o.AtivoId)).ToList();
        operacoesValidas.ForEach(f.Operacoes.Salvar);
        var emprestimosValidos = emprestimos.Where(e => contasExistentes.Contains(e.ContaId)).ToList();
        emprestimosValidos.ForEach(dados.Emprestimos.Salvar);
        var regrasValidas = regras.Where(r => categoriasExistentes.Contains(r.CategoriaId)).ToList();
        regrasValidas.ForEach(dados.Regras.Salvar);
        return contas.Count + categorias.Count + validos.Count + vinculos.Count + orcamentos.Count + metas.Count + ativos.Count + operacoesValidas.Count
                    + emprestimosValidos.Count + regrasValidas.Count;
    }

    private static Dictionary<string, object?> Registro(params (string Chave, object? Valor)[] campos)
    {
        var registro = new Dictionary<string, object?>();
        foreach (var (chave, valor) in campos)
        {
            Opcional(registro, chave, valor);
        }

        return registro;
    }

    private static void Opcional(Dictionary<string, object?> registro, string chave, object? valor)
    {
        if (valor is not (null or ""))
        {
            registro[chave] = valor;
        }
    }

    private static void Colecao(Dictionary<string, object?> conteudo, string chave, IEnumerable<Dictionary<string, object?>> itens)
    {
        var lista = itens.ToList();
        if (lista.Count > 0)
        {
            conteudo[chave] = lista;
        }
    }

    private static List<T> Ler<T>(JsonElement conteudo, string colecao, Func<JsonElement, T> ler)
    {
        var lista = new List<T>();
        if (!conteudo.TryGetProperty(colecao, out var itens) || itens.ValueKind != JsonValueKind.Array)
        {
            return lista;
        }

        var indice = 0;
        foreach (var item in itens.EnumerateArray())
        {
            indice++;
            try
            {
                lista.Add(ler(item));
            }
            catch (Exception excecao) when (excecao is ArgumentException or FormatException or InvalidOperationException or JsonException or KeyNotFoundException)
            {
                throw new ArgumentException($"registro {indice} de \"{colecao}\" inválido: {excecao.Message} Nada foi importado.", excecao);
            }
        }

        return lista;
    }

    private static JsonElement? Campo(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var valor) && valor.ValueKind != JsonValueKind.Null ? valor : null;

    private static string? S(JsonElement e, string nome) => Campo(e, nome)?.GetString();

    private static Guid G(JsonElement e, string nome) => GOpcional(e, nome) ?? throw new ArgumentException($"campo \"{nome}\" é obrigatório.");

    private static Guid? GOpcional(JsonElement e, string nome) => Campo(e, nome)?.GetGuid();

    private static DateOnly? Data(JsonElement e, string nome) => S(e, nome) is { Length: > 0 } texto ? DateOnly.Parse(texto, System.Globalization.CultureInfo.InvariantCulture) : null;

    private static decimal? Dec(JsonElement e, string nome) => Campo(e, nome)?.GetDecimal();

    private static int? I(JsonElement e, string nome) => Campo(e, nome)?.GetInt32();

    private static bool B(JsonElement e, string nome) => Campo(e, nome)?.ValueKind == JsonValueKind.True;

    private static TEnum E<TEnum>(JsonElement e, string nome) where TEnum : struct, Enum =>
        Enum.Parse<TEnum>(S(e, nome) ?? throw new ArgumentException($"campo \"{nome}\" é obrigatório."));

    private static Dinheiro Dinheiro(JsonElement e, string nome)
    {
        var valor = Campo(e, nome) ?? throw new ArgumentException($"campo \"{nome}\" é obrigatório.");
        return Dominio.Compartilhado.Dinheiro.De(valor.GetProperty("valor").GetDecimal(), valor.GetProperty("moeda").GetString() ?? "BRL");
    }
}
