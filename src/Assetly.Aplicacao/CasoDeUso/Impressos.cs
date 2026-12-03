using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Garantia;
using Assetly.Dominio.Manutencao;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Um bem no inventário impresso: o que a seguradora, a polícia (boletim de ocorrência) e a garantia pedem.</summary>
public sealed record ItemInventario(BemId Id, string Nome, TipoBem Tipo, string MarcaModelo, string NumeroSerie, string Loja, DateOnly? CompradoEm,
    Dinheiro? PrecoCompra, Dinheiro? ValorHoje, bool TemNotaFiscal, DateOnly? GarantiaAte, string? Foto, string Responsavel);

public sealed record ComodoInventario(string Comodo, IReadOnlyList<ItemInventario> Itens)
{
    public decimal TotalHoje => Itens.Where(i => i.ValorHoje?.CodigoMoeda == "BRL").Sum(i => i.ValorHoje!.Valor);
}

public sealed record InventarioCasa(DateOnly Data, IReadOnlyList<ComodoInventario> Comodos)
{
    public int Quantidade => Comodos.Sum(c => c.Itens.Count);

    public decimal TotalCompra => Comodos.SelectMany(c => c.Itens).Where(i => i.PrecoCompra?.CodigoMoeda == "BRL").Sum(i => i.PrecoCompra!.Valor);

    public decimal TotalHoje => Comodos.Sum(c => c.TotalHoje);

    public int SemNotaFiscal => Comodos.SelectMany(c => c.Itens).Count(i => !i.TemNotaFiscal);
}

/// <summary>Dossiê de um bem (seguro, boletim de ocorrência, pedido de garantia): dados, foto, garantias, manutenções e documentos.</summary>
public sealed record FichaBem(ItemInventario Item, string Observacoes, string Localizacao, IReadOnlyList<Garantia> Garantias,
    IReadOnlyList<Manutencao> Manutencoes, IReadOnlyList<Documento> Documentos);

/// <summary>Recibo de aluguel para o inquilino, com o valor por extenso.</summary>
public sealed record ReciboAluguel(string Locador, string Inquilino, string Endereco, decimal Valor, DateOnly Referencia, DateOnly PagoEm, string Cidade)
{
    public string Texto() =>
        $"Recebi de {Inquilino} a importância de {ValorPorExtenso.Formatar(Valor)} ({ValorPorExtenso.Reais(Valor)}), referente ao aluguel do imóvel " +
        $"situado em {Endereco}, relativo ao mês de {Referencia.ToString("MMMM 'de' yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}, " +
        "dando por este plena quitação do valor recebido.";

    public string LocalEData() =>
        $"{(Cidade.Length > 0 ? Cidade + ", " : string.Empty)}{PagoEm.ToString("d 'de' MMMM 'de' yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.";
}

/// <summary>Inventário da casa por cômodo, ficha de um bem e foto principal.</summary>
public sealed class Impressos(FonteDados dados, IRepositorioFotosBens fotos)
{
    private static readonly string[] ExtensoesImagem = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic"];

    /// <summary>Código curto impresso na etiqueta (8 caracteres do identificador); a busca geral o encontra.</summary>
    public static string CodigoEtiqueta(BemId id) => id.Valor.ToString("N")[..8].ToUpperInvariant();

    public static bool EhImagem(string caminho) => ExtensoesImagem.Contains(Path.GetExtension(caminho).ToLowerInvariant());

    public InventarioCasa Inventario(DateOnly hoje, BemId? soDaPessoa = null)
    {
        var itens = Itens(hoje).Where(i => soDaPessoa is null || dados.Bens.BuscarPorId(i.Id)?.ResponsavelId == soDaPessoa).ToList();
        var bens = dados.Bens.Listar().ToDictionary(b => b.Id);
        var comodos = itens
            .GroupBy(i => bens[i.Id].Inventario.Localizacao is { Length: > 0 } local ? local : "Sem cômodo informado")
            .OrderBy(g => g.Key == "Sem cômodo informado").ThenBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g => new ComodoInventario(g.Key, g.OrderByDescending(i => i.ValorHoje?.Valor ?? 0).ToList()))
            .ToList();
        return new InventarioCasa(hoje, comodos);
    }

    public FichaBem Ficha(BemId id, DateOnly hoje)
    {
        var bem = dados.Bens.BuscarPorId(id) ?? throw new Excecao.RecursoNaoEncontradoExcecao("bem não encontrado.");
        var item = Item(bem, hoje, dados.Documentos.Listar(), dados.Garantias.Listar(), Fotos(), Nomes());
        return new FichaBem(item, bem.Observacoes, bem.Inventario.Localizacao,
            dados.Garantias.Listar().Where(g => g.BemId == id).OrderByDescending(g => g.Periodo.TerminaEm).ToList(),
            dados.Manutencoes.Listar().Where(m => m.BemId == id).OrderByDescending(m => m.AgendadaPara).ToList(),
            dados.Documentos.Listar().Where(d => d.BemId == id && d.Status != StatusDocumento.Ausente).OrderBy(d => d.Tipo).ToList());
    }

    /// <summary>Usa uma imagem já anexada ao bem como a foto dele (nulo tira a foto).</summary>
    public void DefinirFoto(BemId bem, DocumentoId? documento)
    {
        if (documento is { } id)
        {
            var anexo = dados.Documentos.BuscarPorId(id) ?? throw new Excecao.RecursoNaoEncontradoExcecao("documento não encontrado.");
            if (anexo.BemId != bem || !EhImagem(anexo.CaminhoLocal.Valor))
            {
                throw new ArgumentException("a foto precisa ser uma imagem (JPG, PNG...) anexada a este bem.");
            }
        }

        fotos.Definir(bem, documento);
    }

    /// <summary>Caminho do arquivo da foto de cada bem que tem uma.</summary>
    public IReadOnlyDictionary<BemId, string> Fotos()
    {
        var documentos = dados.Documentos.Listar().Where(d => d.Status != StatusDocumento.Ausente).ToDictionary(d => d.Id);
        return fotos.Listar().Where(f => documentos.ContainsKey(f.Value)).ToDictionary(f => f.Key, f => documentos[f.Value].CaminhoLocal.Valor);
    }

    private IEnumerable<ItemInventario> Itens(DateOnly hoje)
    {
        var documentos = dados.Documentos.Listar();
        var garantias = dados.Garantias.Listar();
        var caminhos = Fotos();
        var nomes = Nomes();
        return dados.Bens.Listar()
            // O inventário é do que está dentro de casa: imóveis e veículos têm seguro e documentos próprios.
            .Where(b => b.Tipo is not (TipoBem.Pessoa or TipoBem.Imovel or TipoBem.Veiculo) && b.Status != StatusBem.Descartado)
            .Select(b => Item(b, hoje, documentos, garantias, caminhos, nomes));
    }

    private Dictionary<BemId, string> Nomes() => dados.Bens.Listar().ToDictionary(b => b.Id, b => b.Nome.Valor);

    private static ItemInventario Item(Bem bem, DateOnly hoje, IReadOnlyList<Documento> documentos, IReadOnlyList<Garantia> garantias,
        IReadOnlyDictionary<BemId, string> fotos, IReadOnlyDictionary<BemId, string> nomes)
    {
        var marcaModelo = $"{bem.Inventario.Marca} {bem.Inventario.Modelo}".Trim();
        var notaFiscal = documentos.Any(d => d.BemId == bem.Id && d.Tipo == TipoDocumento.NotaFiscal && d.Status != StatusDocumento.Ausente);
        var garantiaAte = garantias.Where(g => g.BemId == bem.Id).Select(g => (DateOnly?)g.Periodo.TerminaEm).Max();
        return new ItemInventario(bem.Id, bem.Nome.Valor, bem.Tipo, marcaModelo, bem.Inventario.NumeroSerie, bem.Inventario.Loja, bem.CompradoEm,
            bem.PrecoCompra, Depreciacao.ValorEstimado(bem, hoje), notaFiscal, garantiaAte, fotos.GetValueOrDefault(bem.Id),
            bem.ResponsavelId is { } r ? nomes.GetValueOrDefault(r, string.Empty) : string.Empty);
    }
}
