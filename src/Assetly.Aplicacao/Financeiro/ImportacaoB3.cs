using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Uma linha da planilha da B3 que vira operação: compra/venda (Negociação) ou provento (Movimentação).</summary>
public sealed record OperacaoB3(DateOnly Data, string Codigo, TipoOperacao Tipo, decimal Quantidade, decimal Valor, string Instituicao);

/// <summary>O que a importação faria: as operações novas (com o investimento já cadastrado ou a criar) e as repetidas.</summary>
public sealed record PlanoImportacaoB3(IReadOnlyList<(OperacaoB3 Operacao, Ativo? Ativo, ClasseAtivo Classe)> Novas, int JaRegistradas, int Ignoradas);

/// <summary>
/// Planilhas da Área do Investidor da B3 (investidor.b3.com.br, exportadas em .xlsx — lidas aqui sem biblioteca, o xlsx é um
/// zip de XML): "Negociação" traz as compras e vendas; "Movimentação" traz dividendos, JCP e rendimentos. Importar de novo não
/// duplica (mesmo investimento, data, tipo, quantidade e valor). Nada vai para a internet.
/// </summary>
public sealed class ImportacaoB3(FonteFinanceira fonte, Investimentos investimentos)
{
    private static readonly XNamespace Planilha = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relacoes = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Linhas da primeira planilha do arquivo (células vazias viram texto vazio).</summary>
    public static IReadOnlyList<string[]> LerXlsx(Stream arquivo)
    {
        using var zip = new ZipArchive(arquivo, ZipArchiveMode.Read);
        XDocument Ler(string caminho) => XDocument.Load((zip.GetEntry(caminho) ?? throw new ArgumentException($"planilha incompleta ({caminho}).")).Open());

        var compartilhados = zip.GetEntry("xl/sharedStrings.xml") is null ? []
            : Ler("xl/sharedStrings.xml").Root!.Elements(Planilha + "si").Select(si => string.Concat(si.Descendants(Planilha + "t").Select(t => t.Value))).ToList();
        var pasta = Ler("xl/workbook.xml");
        var primeira = pasta.Root!.Element(Planilha + "sheets")?.Elements(Planilha + "sheet").FirstOrDefault()
                       ?? throw new ArgumentException("a planilha não tem abas.");
        var relacao = (string?)primeira.Attribute(Relacoes + "id");
        var alvo = Ler("xl/_rels/workbook.xml.rels").Root!.Elements().FirstOrDefault(r => (string?)r.Attribute("Id") == relacao)?.Attribute("Target")?.Value
                   ?? "worksheets/sheet1.xml";
        var caminho = alvo.StartsWith('/') ? alvo.TrimStart('/') : "xl/" + alvo;

        var linhas = new List<string[]>();
        foreach (var linha in Ler(caminho).Descendants(Planilha + "row"))
        {
            var celulas = new SortedDictionary<int, string>();
            foreach (var celula in linha.Elements(Planilha + "c"))
            {
                var coluna = Coluna((string?)celula.Attribute("r") ?? string.Empty);
                var tipo = (string?)celula.Attribute("t");
                var valor = (string?)celula.Element(Planilha + "v") ?? string.Empty;
                celulas[coluna < 0 ? celulas.Count : coluna] = tipo switch
                {
                    "s" when int.TryParse(valor, out var indice) && indice < compartilhados.Count => compartilhados[indice],
                    "inlineStr" => string.Concat(celula.Descendants(Planilha + "t").Select(t => t.Value)),
                    _ => valor
                };
            }

            if (celulas.Count > 0)
            {
                var largura = celulas.Keys.Max() + 1;
                linhas.Add(Enumerable.Range(0, largura).Select(i => celulas.GetValueOrDefault(i, string.Empty).Trim()).ToArray());
            }
        }

        return linhas;
    }

    /// <summary>"B12" → 1 (coluna B).</summary>
    private static int Coluna(string referencia)
    {
        var letras = new string(referencia.TakeWhile(char.IsAsciiLetter).ToArray()).ToUpperInvariant();
        return letras.Length == 0 ? -1 : letras.Aggregate(0, (total, letra) => total * 26 + (letra - 'A' + 1)) - 1;
    }

    /// <summary>Reconhece o relatório pelo cabeçalho e devolve as operações e quantas linhas não viram operação.</summary>
    public static (IReadOnlyList<OperacaoB3> Operacoes, int Ignoradas) Interpretar(IReadOnlyList<string[]> linhas)
    {
        var cabecalho = linhas.Select((l, i) => (Linha: l, Indice: i)).FirstOrDefault(x => x.Linha.Any(c => c.Contains("Código de Negociação", StringComparison.OrdinalIgnoreCase)
                                                                                                               || c.Equals("Movimentação", StringComparison.OrdinalIgnoreCase)));
        if (cabecalho.Linha is null)
        {
            throw new ArgumentException("não é uma planilha da B3 (\"Negociação\" ou \"Movimentação\" da Área do Investidor).");
        }

        int Indice(params string[] nomes) => Array.FindIndex(cabecalho.Linha, c => nomes.Any(n => c.Equals(n, StringComparison.OrdinalIgnoreCase)));
        string Campo(string[] linha, int indice) => indice >= 0 && indice < linha.Length ? linha[indice] : string.Empty;
        var dados = linhas.Skip(cabecalho.Indice + 1).Where(l => l.Any(c => c.Length > 0)).ToList();
        var operacoes = new List<OperacaoB3>();
        var ignoradas = 0;
        if (Indice("Código de Negociação") is var codigo and >= 0)
        {
            var data = Indice("Data do Negócio");
            var tipo = Indice("Tipo de Movimentação");
            var quantidade = Indice("Quantidade");
            var valor = Indice("Valor");
            var instituicao = Indice("Instituição");
            foreach (var linha in dados)
            {
                var operacao = Campo(linha, tipo).ToUpperInvariant() switch { "COMPRA" => TipoOperacao.Compra, "VENDA" => TipoOperacao.Venda, _ => (TipoOperacao?)null };
                if (operacao is null || Data(Campo(linha, data)) is not { } dia)
                {
                    ignoradas++;
                    continue;
                }

                operacoes.Add(new OperacaoB3(dia, Codigo(Campo(linha, codigo)), operacao.Value, Numero(Campo(linha, quantidade)), Numero(Campo(linha, valor)),
                    Campo(linha, instituicao)));
            }
        }
        else
        {
            var sentido = Indice("Entrada/Saída");
            var data = Indice("Data");
            var movimentacao = Indice("Movimentação");
            var produto = Indice("Produto");
            var quantidade = Indice("Quantidade");
            var valor = Indice("Valor da Operação");
            var instituicao = Indice("Instituição");
            foreach (var linha in dados)
            {
                var provento = Campo(linha, movimentacao).ToUpperInvariant() switch
                {
                    "DIVIDENDO" => TipoOperacao.Dividendo,
                    "JUROS SOBRE CAPITAL PRÓPRIO" or "JUROS SOBRE CAPITAL PROPRIO" => TipoOperacao.Jcp,
                    "RENDIMENTO" => TipoOperacao.Rendimento,
                    "AMORTIZAÇÃO" or "AMORTIZACAO" => TipoOperacao.Amortizacao,
                    _ => (TipoOperacao?)null
                };
                if (provento is null || !Campo(linha, sentido).StartsWith("Cr", StringComparison.OrdinalIgnoreCase) || Data(Campo(linha, data)) is not { } dia
                    || Numero(Campo(linha, valor)) <= 0)
                {
                    ignoradas++;
                    continue;
                }

                operacoes.Add(new OperacaoB3(dia, Codigo(Campo(linha, produto).Split(" - ")[0]), provento.Value, Numero(Campo(linha, quantidade)),
                    Numero(Campo(linha, valor)), Campo(linha, instituicao)));
            }
        }

        return (operacoes, ignoradas);
    }

    public PlanoImportacaoB3 Planejar(IReadOnlyList<OperacaoB3> operacoes, int ignoradas)
    {
        var ativos = fonte.Ativos.Listar().Where(a => a.Codigo.Length > 0).GroupBy(a => a.Codigo.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
        var existentes = fonte.Operacoes.Listar().Select(o => (o.AtivoId, o.Data, o.Tipo, o.Quantidade, Math.Round(o.Valor, 2))).ToHashSet();
        var novas = new List<(OperacaoB3, Ativo?, ClasseAtivo)>();
        var repetidas = 0;
        foreach (var operacao in operacoes.OrderBy(o => o.Data).ThenBy(o => o.Tipo != TipoOperacao.Compra))
        {
            var ativo = ativos.GetValueOrDefault(operacao.Codigo);
            var quantidade = operacao.Tipo is TipoOperacao.Compra or TipoOperacao.Venda ? Math.Round(operacao.Quantidade, 8) : 0;
            if (ativo is not null && existentes.Contains((ativo.Id, operacao.Data, operacao.Tipo, quantidade, Math.Round(operacao.Valor, 2))))
            {
                repetidas++;
                continue;
            }

            novas.Add((operacao, ativo, ativo?.Classe ?? Classe(operacao.Codigo)));
        }

        return new PlanoImportacaoB3(novas, repetidas, ignoradas);
    }

    /// <summary>Cria os investimentos que faltam (na conta da corretora escolhida) e registra as operações, na ordem das datas.</summary>
    public int Executar(PlanoImportacaoB3 plano, ContaFinanceiraId conta, BemId? titular)
    {
        Validar(plano);
        var criados = new Dictionary<string, Ativo>(StringComparer.OrdinalIgnoreCase);
        var registradas = 0;
        foreach (var (operacao, existente, classe) in plano.Novas)
        {
            var ativo = existente ?? (criados.TryGetValue(operacao.Codigo, out var novo) ? novo
                : criados[operacao.Codigo] = investimentos.CriarAtivo(new AtivoComando(operacao.Codigo, operacao.Codigo, classe, "BRL", conta, titular)));
            investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, operacao.Tipo, operacao.Data,
                operacao.Tipo is TipoOperacao.Compra or TipoOperacao.Venda ? operacao.Quantidade : 0, operacao.Valor,
                Observacao: operacao.Instituicao.Length > 0 ? $"Importado da B3 ({operacao.Instituicao})" : "Importado da B3"));
            registradas++;
        }

        return registradas;
    }

    /// <summary>Confere o plano inteiro antes de gravar qualquer coisa: dados de cada operação e nenhuma venda sem a compra antes
    /// (planilha exportada a partir de uma data, sem as compras anteriores). Um erro no meio deixaria a importação pela metade.</summary>
    public void Validar(PlanoImportacaoB3 plano)
    {
        var existentes = fonte.Operacoes.Listar();
        foreach (var grupo in plano.Novas.GroupBy(n => n.Ativo?.Id.Valor.ToString() ?? n.Operacao.Codigo))
        {
            var ativo = grupo.First().Ativo;
            var id = ativo?.Id ?? new AtivoId(Guid.Empty);
            var novas = grupo.Select(n => OperacaoInvestimento.Criar(id, n.Operacao.Tipo, n.Operacao.Data,
                n.Operacao.Tipo is TipoOperacao.Compra or TipoOperacao.Venda ? n.Operacao.Quantidade : 0, n.Operacao.Valor)).ToList();
            Investimentos.ChecarQuantidade(ativo?.Nome ?? grupo.First().Operacao.Codigo,
                existentes.Where(o => ativo is not null && o.AtivoId == ativo.Id).Concat(novas),
                "a planilha não tem a compra. Exporte da B3 desde a primeira compra ou registre a posição inicial antes. Nada foi importado.");
        }
    }

    /// <summary>Classe provável pelo código: final 11 é FII (ou ETF/unit — o usuário confere), 32 a 35 é BDR, o resto ação.</summary>
    public static ClasseAtivo Classe(string codigo) => codigo.Length switch
    {
        >= 6 when codigo.EndsWith("11", StringComparison.Ordinal) => ClasseAtivo.Fii,
        >= 6 when codigo[^2..] is "32" or "33" or "34" or "35" => ClasseAtivo.Bdr,
        _ => ClasseAtivo.Acao
    };

    /// <summary>"PETR4F" (mercado fracionário) é o mesmo papel que "PETR4".</summary>
    private static string Codigo(string texto)
    {
        var codigo = texto.Trim().ToUpperInvariant();
        return codigo.Length is 6 or 7 && codigo.EndsWith('F') && char.IsAsciiDigit(codigo[^2]) ? codigo[..^1] : codigo;
    }

    private static DateOnly? Data(string texto)
    {
        if (DateOnly.TryParseExact(texto, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            return data;
        }

        // Data gravada como número de série do Excel.
        return double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serie) && serie is > 20000 and < 80000
            ? DateOnly.FromDateTime(DateTime.FromOADate(serie))
            : null;
    }

    private static decimal Numero(string texto)
    {
        var limpo = texto.Replace("R$", string.Empty, StringComparison.Ordinal).Trim();
        if (limpo is "" or "-")
        {
            return 0;
        }

        // Número do Excel (ponto decimal) ou texto em formato brasileiro (1.234,56).
        var lido = limpo.Contains(',', StringComparison.Ordinal)
            ? decimal.TryParse(limpo, NumberStyles.Number, Brasil, out var numero)
            : decimal.TryParse(limpo, NumberStyles.Float, CultureInfo.InvariantCulture, out numero);
        return lido ? numero : throw new ArgumentException($"a planilha tem um número que não reconheci: \"{texto}\". Nada foi importado.");
    }
}
