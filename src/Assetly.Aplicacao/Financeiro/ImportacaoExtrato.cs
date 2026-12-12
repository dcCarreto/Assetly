using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

/// <summary>Uma linha do extrato: valor negativo é saída (despesa), positivo é entrada.</summary>
public sealed record LinhaExtrato(DateOnly Data, string Descricao, decimal Valor, string IdExterno);

/// <summary>Lê extratos OFX (o formato que todo banco exporta) e CSV (planilha com data, descrição e valor).</summary>
public static partial class LeitorExtrato
{
    /// <param name="descartadas">Recebe o texto das linhas com data ou valor que não reconheci, para a prévia mostrar o que ficou de fora.</param>
    public static IReadOnlyList<LinhaExtrato> Ler(string nomeArquivo, byte[] conteudo, ICollection<string>? descartadas = null)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        var texto = Decodificar(conteudo);
        var extensao = Path.GetExtension(nomeArquivo).ToUpperInvariant();
        var linhas = extensao is ".OFX" or ".QFX" || texto.Contains("<OFX>", StringComparison.OrdinalIgnoreCase) ? LerOfx(texto, descartadas) : LerCsv(texto, descartadas);
        return linhas.Count > 0 ? linhas : throw new ArgumentException("nenhum lançamento encontrado no arquivo. Use o extrato em OFX ou um CSV com colunas de data, descrição e valor.");
    }

    /// <summary>UTF-8 (com ou sem BOM) quando o arquivo é UTF-8 válido; senão Windows-1252, o padrão dos bancos brasileiros.</summary>
    public static string Decodificar(byte[] conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(conteudo).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252).GetString(conteudo);
        }
    }

    public static IReadOnlyList<LinhaExtrato> LerOfx(string texto, ICollection<string>? descartadas = null)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var linhas = new List<LinhaExtrato>();
        foreach (Match bloco in RegexTransacaoOfx().Matches(texto))
        {
            string Campo(string tag) => Regex.Match(bloco.Groups[1].Value, $"<{tag}>([^<\\r\\n]*)", RegexOptions.IgnoreCase) is { Success: true } m
                ? WebUtilityDecode(m.Groups[1].Value.Trim()) : string.Empty;

            var dataTexto = Campo("DTPOSTED");
            var valorTexto = Campo("TRNAMT");
            if (dataTexto.Length < 8 || !DateOnly.TryParseExact(dataTexto[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                || !TentarValorOfx(valorTexto, out var valor))
            {
                descartadas?.Add($"{dataTexto} {Campo("MEMO")} {valorTexto}".Trim());
                continue;
            }

            if (valor == 0)
            {
                continue;
            }

            var memo = Campo("MEMO");
            var nome = Campo("NAME");
            var descricao = memo.Length == 0 ? nome : nome.Length == 0 || memo.Contains(nome, StringComparison.OrdinalIgnoreCase) ? memo : $"{nome} — {memo}";
            var fitid = Campo("FITID");
            linhas.Add(new LinhaExtrato(data, Limitar(descricao.Length > 0 ? descricao : "Lançamento importado"), valor,
                fitid.Length > 0 ? $"ofx:{fitid}" : Impressao("ofx", data, descricao, valor, 0)));
        }

        return linhas;
    }

    public static IReadOnlyList<LinhaExtrato> LerCsv(string texto, ICollection<string>? descartadas = null)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var linhasTexto = texto.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
        // O cabeçalho é a 1ª linha com uma coluna de data e uma de valor: "Data de emissão: 05/11/2026" antes dele não serve.
        for (var indiceCabecalho = 0; indiceCabecalho < linhasTexto.Count; indiceCabecalho++)
        {
            var cabecalhoBruto = linhasTexto[indiceCabecalho];
            if (!TextoNormalizado.De(cabecalhoBruto).Contains("DATA", StringComparison.Ordinal))
            {
                continue;
            }

            var separador = new[] { ';', '\t', ',' }.OrderByDescending(s => cabecalhoBruto.Count(c => c == s)).First();
            var cabecalho = Campos(cabecalhoBruto, separador).Select(TextoNormalizado.De).ToList();
            var colunaData = cabecalho.FindIndex(c => c.Contains("DATA", StringComparison.Ordinal));
            // A coluna da data fica de fora das outras: "Data Lançamento" (Inter) não é a descrição.
            var semData = cabecalho.Select((c, i) => i == colunaData ? string.Empty : c).ToList();
            int Coluna(params string[] nomes) => semData.FindIndex(c => nomes.Any(n => c.Contains(n, StringComparison.Ordinal)));
            var colunaDescricao = Coluna("DESCRI", "HISTORICO", "LANCAMENTO", "ESTABELECIMENTO", "TITULO", "MEMO", "DETALHE");
            var colunaValor = Coluna("VALOR", "QUANTIA", "MONTANTE", "AMOUNT");
            var colunaCredito = Coluna("CREDITO", "ENTRADA");
            var colunaDebito = Coluna("DEBITO", "SAIDA");
            if (colunaValor >= 0 || colunaCredito >= 0 || colunaDebito >= 0)
            {
                return LerLinhasCsv(linhasTexto.Skip(indiceCabecalho + 1), separador, colunaData, colunaDescricao, colunaValor, colunaCredito, colunaDebito,
                    descartadas);
            }
        }

        return [];
    }

    private static List<LinhaExtrato> LerLinhasCsv(IEnumerable<string> linhasTexto, char separador, int colunaData, int colunaDescricao, int colunaValor,
        int colunaCredito, int colunaDebito, ICollection<string>? descartadas)
    {

        var linhas = new List<LinhaExtrato>();
        var ocorrencias = new Dictionary<string, int>();
        foreach (var linhaTexto in linhasTexto)
        {
            var campos = Campos(linhaTexto, separador);
            string Celula(int indice) => indice >= 0 && indice < campos.Count ? campos[indice].Trim() : string.Empty;
            var descricao = Celula(colunaDescricao);
            if (TextoNormalizado.De(descricao).StartsWith("SALDO", StringComparison.Ordinal))
            {
                continue;
            }

            var valor = colunaValor >= 0 ? Valor(Celula(colunaValor)) : (Valor(Celula(colunaCredito)) ?? 0) - Math.Abs(Valor(Celula(colunaDebito)) ?? 0);
            if (!TentarData(Celula(colunaData), out var data) || valor is null)
            {
                descartadas?.Add(linhaTexto.Trim());
                continue;
            }

            if (valor is not { } v || v == 0)
            {
                continue;
            }

            var chave = $"{data:yyyyMMdd}|{TextoNormalizado.De(descricao)}|{v.ToString(CultureInfo.InvariantCulture)}";
            ocorrencias[chave] = ocorrencias.GetValueOrDefault(chave) + 1;
            linhas.Add(new LinhaExtrato(data, Limitar(descricao.Length > 0 ? descricao : "Lançamento importado"), v, Impressao("csv", data, descricao, v, ocorrencias[chave])));
        }

        return linhas;
    }

    private static decimal? Valor(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpo = texto.Trim();
        // "80,00 D", "(80,00)" e "80,00-" (sinal no fim, comum em extrato de banco) são saídas.
        var negativo = limpo.EndsWith('D') || limpo.EndsWith('-') || (limpo.StartsWith('(') && limpo.EndsWith(')'));
        try
        {
            var valor = ValorMonetario.InterpretarOpcional(limpo.TrimEnd('C', 'D', '-', ' ').Trim('(', ')'));
            return negativo && valor > 0 ? -valor : valor;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool TentarData(string texto, out DateOnly data) =>
        DateOnly.TryParseExact(texto.Length > 10 ? texto[..10] : texto,
            ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "yyyy-MM-dd", "yyyy/MM/dd", "dd-MM-yyyy", "dd.MM.yyyy"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out data);

    /// <summary>TRNAMT costuma vir "-12.50", mas há banco que manda "-1.234,56": o separador decimal é o último que aparece.</summary>
    private static bool TentarValorOfx(string texto, out decimal valor)
    {
        var normal = texto.LastIndexOf(',') > texto.LastIndexOf('.') ? texto.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.')
            : texto.Replace(",", string.Empty, StringComparison.Ordinal);
        return decimal.TryParse(normal, NumberStyles.Number, CultureInfo.InvariantCulture, out valor);
    }

    private static List<string> Campos(string linha, char separador)
    {
        var campos = new List<string>();
        var atual = new StringBuilder();
        var entreAspas = false;
        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];
            if (c == '"')
            {
                if (entreAspas && i + 1 < linha.Length && linha[i + 1] == '"')
                {
                    atual.Append('"');
                    i++;
                }
                else
                {
                    entreAspas = !entreAspas;
                }
            }
            else if (c == separador && !entreAspas)
            {
                campos.Add(atual.ToString());
                atual.Clear();
            }
            else
            {
                atual.Append(c);
            }
        }

        campos.Add(atual.ToString());
        return campos;
    }

    private static string Impressao(string prefixo, DateOnly data, string descricao, decimal valor, int ocorrencia)
    {
        var chave = $"{data:yyyyMMdd}|{TextoNormalizado.De(descricao)}|{valor.ToString(CultureInfo.InvariantCulture)}|{ocorrencia}";
        return $"{prefixo}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chave)))[..20]}";
    }

    private static string Limitar(string texto) => texto.Length > Lancamento.TamanhoMaximoDescricao ? texto[..Lancamento.TamanhoMaximoDescricao] : texto;

    private static string WebUtilityDecode(string texto) => System.Net.WebUtility.HtmlDecode(texto);

    [GeneratedRegex(@"<STMTTRN>(.*?)(?=</STMTTRN>|<STMTTRN>|</BANKTRANLIST>)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RegexTransacaoOfx();
}

public enum SituacaoImportacao
{
    Nova,
    JaImportada,
    PossivelDuplicada
}

public sealed record ItemImportacao(LinhaExtrato Linha, SituacaoImportacao Situacao, CategoriaId? Categoria, BemId? Titular);

public sealed record ItemParaImportar(LinhaExtrato Linha, CategoriaId? Categoria, BemId? Titular = null);

/// <summary>Importa extratos numa conta: mostra antes o que é novo, o que já foi importado e o que parece já ter sido
/// digitado; sugere a categoria pelas regras do usuário ou pelo histórico (a mesma descrição já lançada antes).</summary>
public sealed class ImportarExtrato(FonteFinanceira fonte, IRepositorioRegraCategorizacao regras)
{
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    private readonly IRepositorioRegraCategorizacao _regras = regras ?? throw new ArgumentNullException(nameof(regras));

    public IReadOnlyList<ItemImportacao> Previa(ContaFinanceiraId conta, IReadOnlyList<LinhaExtrato> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        Exigir(conta);
        var lancamentos = _fonte.Lancamentos.Listar();
        var importados = lancamentos.Where(l => l.ContaId == conta && l.IdExterno.Length > 0).Select(l => l.IdExterno).ToHashSet();
        var movimentos = new LivroCaixa(_fonte).Movimentos().Where(m => m.Conta == conta || m.ContaDestino == conta).ToList();
        var digitados = lancamentos.Where(l => l.IdExterno.Length == 0).Select(l => l.Id.Valor).ToHashSet();
        var sugestor = Sugestor(lancamentos);
        var usados = new HashSet<Guid>();
        return linhas.Select(linha =>
        {
            var situacao = SituacaoImportacao.Nova;
            if (importados.Contains(linha.IdExterno))
            {
                situacao = SituacaoImportacao.JaImportada;
            }
            else
            {
                // Já digitado à mão (ou vindo de outro módulo) com o mesmo valor e data próxima: provável repetição.
                var parecido = movimentos.FirstOrDefault(m => !usados.Contains(m.Id) && (m.Origem != OrigemMovimento.Lancamento || digitados.Contains(m.Id))
                    && Math.Abs(m.EfeitoEm(conta) - linha.Valor) < 0.005m && Math.Abs(m.DataEfetiva.DayNumber - linha.Data.DayNumber) <= 3);
                if (parecido is not null)
                {
                    usados.Add(parecido.Id);
                    situacao = SituacaoImportacao.PossivelDuplicada;
                }
            }

            var (categoria, titular) = sugestor(linha);
            return new ItemImportacao(linha, situacao, categoria, titular);
        }).ToList();
    }

    public int Importar(ContaFinanceiraId conta, IEnumerable<ItemParaImportar> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var destino = Exigir(conta);
        var categorias = _fonte.Categorias.Listar().ToDictionary(c => c.Id);
        var lote = Guid.NewGuid();
        var novos = itens.Where(i => i.Linha.Valor != 0).Select(item =>
        {
            var tipo = item.Linha.Valor > 0 ? TipoLancamento.Receita : TipoLancamento.Despesa;
            var esperado = tipo == TipoLancamento.Receita ? TipoCategoria.Receita : TipoCategoria.Despesa;
            var categoria = item.Categoria is { } id && categorias.TryGetValue(id, out var c) && c.Tipo == esperado ? item.Categoria : null;
            var lancamento = Lancamento.Criar(tipo, conta, null, Dinheiro.De(Math.Abs(item.Linha.Valor), destino.Moeda), item.Linha.Data, item.Linha.Descricao,
                categoria, item.Titular ?? destino.TitularId);
            lancamento.Pagar(item.Linha.Data);
            lancamento.DefinirIdExterno(item.Linha.IdExterno);
            lancamento.DefinirOrigem(OrigemLancamento.Importacao, lote);
            return lancamento;
        }).ToList();
        _fonte.Lancamentos.SalvarTodos(novos);
        return novos.Count;
    }

    public IReadOnlyList<RegraCategorizacao> Regras() => _regras.Listar();

    public RegraCategorizacao CriarRegra(string? contem, CategoriaId categoria, BemId? titular)
    {
        if (_fonte.Categorias.Listar().All(c => c.Id != categoria))
        {
            throw new RecursoNaoEncontradoExcecao("categoria não encontrada.");
        }

        var regra = RegraCategorizacao.Criar(contem, categoria, titular);
        if (_regras.Listar().Any(r => TextoNormalizado.De(r.Contem) == TextoNormalizado.De(regra.Contem)))
        {
            throw new InvalidOperationException($"já existe uma regra para \"{regra.Contem}\".");
        }

        _regras.Salvar(regra);
        return regra;
    }

    public void ExcluirRegra(RegraCategorizacaoId id) => _regras.Excluir(id);

    /// <summary>1º as regras (a de texto mais longo vence); 2º a categoria da última vez que a mesma descrição foi lançada.
    /// A categoria precisa ser do tipo certo (receita para entradas, despesa para saídas).</summary>
    private Func<LinhaExtrato, (CategoriaId?, BemId?)> Sugestor(IReadOnlyList<Lancamento> lancamentos)
    {
        var categorias = _fonte.Categorias.Listar().ToDictionary(c => c.Id, c => c.Tipo);
        var regras = _regras.Listar().OrderByDescending(r => r.Contem.Length).ToList();
        var historico = lancamentos.Where(l => l.CategoriaId is not null && l.Tipo != TipoLancamento.Transferencia)
            .OrderByDescending(l => l.Data)
            .GroupBy(l => (TextoNormalizado.De(l.Descricao), l.Tipo))
            .ToDictionary(g => g.Key, g => g.First().CategoriaId!.Value);
        return linha =>
        {
            var tipo = linha.Valor > 0 ? TipoLancamento.Receita : TipoLancamento.Despesa;
            var esperado = tipo == TipoLancamento.Receita ? TipoCategoria.Receita : TipoCategoria.Despesa;
            var normalizada = TextoNormalizado.De(linha.Descricao);
            var regra = regras.FirstOrDefault(r => r.Aplica(normalizada) && categorias.GetValueOrDefault(r.CategoriaId) == esperado);
            if (regra is not null)
            {
                return (regra.CategoriaId, regra.TitularId);
            }

            return historico.TryGetValue((normalizada, tipo), out var anterior) ? (anterior, null) : (null, null);
        };
    }

    private ContaFinanceira Exigir(ContaFinanceiraId conta)
    {
        var encontrada = _fonte.Contas.BuscarPorId(conta) ?? throw new RecursoNaoEncontradoExcecao("conta não encontrada.");
        return encontrada.Arquivada ? throw new InvalidOperationException($"a conta \"{encontrada.Nome}\" está arquivada.") : encontrada;
    }
}
