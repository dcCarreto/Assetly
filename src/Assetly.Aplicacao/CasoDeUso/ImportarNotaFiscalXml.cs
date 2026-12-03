using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Documento;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Um produto da nota: descrição, quantidade e o valor total do item (já com desconto).</summary>
public sealed record ItemNotaXml(int Indice, string Descricao, decimal Quantidade, string Unidade, decimal Valor, string Codigo);

/// <summary>O que interessa do XML da NF-e (modelo 55) ou NFC-e (65): chave, emissão, loja e produtos.</summary>
public sealed record NotaFiscalXml(string Chave, DateOnly Emissao, string Emitente, string CnpjEmitente, decimal ValorTotal, IReadOnlyList<ItemNotaXml> Itens);

/// <summary>Um item escolhido para virar bem.</summary>
public sealed record ItemParaBem(int Indice, string Nome, TipoBem Tipo);

/// <summary>
/// Lê o XML da nota fiscal eletrônica que a loja manda por e-mail (sem internet) e cria um bem por item escolhido, com data e
/// valor de compra, a loja e o XML anexado como nota fiscal (com a chave de acesso). Cobre as compras online, que não têm QR
/// Code para fotografar.
/// </summary>
public sealed class ImportarNotaFiscalXml(CadastrarBem cadastrarBem, RegistrarDocumento registrarDocumento, IRepositorioDocumento documentos)
{
    private static readonly XNamespace Nfe = "http://www.portalfiscal.inf.br/nfe";

    public static NotaFiscalXml Ler(string caminho)
    {
        XDocument xml;
        try
        {
            using var leitor = XmlReader.Create(caminho, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            xml = XDocument.Load(leitor);
        }
        catch (XmlException excecao)
        {
            throw new ArgumentException("o arquivo não é um XML válido.", excecao);
        }

        var inf = xml.Descendants(Nfe + "infNFe").FirstOrDefault()
                  ?? throw new ArgumentException("não é o XML de uma nota fiscal eletrônica (falta infNFe).");
        var chave = ((string?)inf.Attribute("Id") ?? string.Empty).Replace("NFe", string.Empty, StringComparison.Ordinal);
        if (ChaveAcessoNfe.TentarCriar(chave) is null)
        {
            // Vale a chave do protocolo de autorização, quando a do infNFe faltar.
            chave = (string?)xml.Descendants(Nfe + "chNFe").FirstOrDefault() ?? chave;
        }

        var ide = inf.Element(Nfe + "ide");
        var emissaoTexto = (string?)ide?.Element(Nfe + "dhEmi") ?? (string?)ide?.Element(Nfe + "dEmi")
                           ?? throw new ArgumentException("a nota não tem a data de emissão.");
        var emissao = DateOnly.FromDateTime(DateTimeOffset.Parse(emissaoTexto, CultureInfo.InvariantCulture).DateTime);
        var emit = inf.Element(Nfe + "emit");
        var emitente = (string?)emit?.Element(Nfe + "xFant") is { Length: > 0 } fantasia ? fantasia : (string?)emit?.Element(Nfe + "xNome") ?? string.Empty;
        var itens = inf.Elements(Nfe + "det").Select((det, i) =>
        {
            var prod = det.Element(Nfe + "prod")!;
            var valor = Decimal(prod, "vProd") - Decimal(prod, "vDesc");
            return new ItemNotaXml(i, ((string?)prod.Element(Nfe + "xProd") ?? "Produto").Trim(), Decimal(prod, "qCom"),
                ((string?)prod.Element(Nfe + "uCom") ?? string.Empty).Trim(), valor, (string?)prod.Element(Nfe + "cProd") ?? string.Empty);
        }).ToList();
        if (itens.Count == 0)
        {
            throw new ArgumentException("a nota não tem produtos.");
        }

        var total = Decimal(inf.Element(Nfe + "total")?.Element(Nfe + "ICMSTot"), "vNF");
        return new NotaFiscalXml(chave, emissao, emitente.Trim(), (string?)emit?.Element(Nfe + "CNPJ") ?? string.Empty,
            total > 0 ? total : itens.Sum(i => i.Valor), itens);
    }

    /// <summary>Cria os bens escolhidos e anexa a cada um o XML como nota fiscal. Devolve os bens criados.</summary>
    public IReadOnlyList<Bem> Executar(string caminhoXml, IReadOnlyList<ItemParaBem> escolhidos, string? localizacao, BemId? responsavel)
    {
        var nota = Ler(caminhoXml);
        if (escolhidos.Count == 0)
        {
            throw new ArgumentException("escolha ao menos um produto para cadastrar.");
        }

        var chave = ChaveAcessoNfe.TentarCriar(nota.Chave);
        var criados = new List<Bem>();
        foreach (var escolhido in escolhidos)
        {
            var item = nota.Itens.FirstOrDefault(i => i.Indice == escolhido.Indice) ?? throw new ArgumentException("produto fora da nota.");
            var bem = cadastrarBem.Executar(new CadastrarBemComando(escolhido.Nome, escolhido.Tipo, nota.Emissao, item.Valor, "BRL",
                item.Quantidade > 1 ? $"{item.Quantidade.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))} {item.Unidade} na mesma nota" : null,
                responsavel, new InventarioBem(null, null, null, nota.Emitente, localizacao)));
            registrarDocumento.Executar(new RegistrarDocumentoComando(bem.Id, TipoDocumento.NotaFiscal,
                chave is null ? "Nota fiscal (XML)" : $"Nota fiscal (XML) nº {chave.Numero}", caminhoXml, nota.Emissao, chave?.Valor));
            criados.Add(bem);
        }

        return criados;
    }

    /// <summary>Tipo provável do bem pela descrição do produto (o usuário confere antes de importar).</summary>
    public static TipoBem SugerirTipo(string descricao)
    {
        var texto = descricao.ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD);
        texto = new string(texto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        bool Tem(params string[] palavras) => palavras.Any(p => texto.Contains(p, StringComparison.Ordinal));
        if (Tem("GELADEIRA", "REFRIGERADOR", "FOGAO", "MICRO-ONDAS", "MICROONDAS", "LAVADORA", "LAVA E SECA", "LAVA-LOUCA", "LAVA LOUCA", "AR CONDICIONADO",
                "AR-CONDICIONADO", "FREEZER", "COOKTOP", "FORNO", "AIRFRYER", "FRITADEIRA", "ASPIRADOR", "LIQUIDIFICADOR", "CAFETEIRA", "SECADORA"))
        {
            return TipoBem.Eletrodomestico;
        }

        if (Tem("SMART TV", "TELEVISOR", " TV ", "TV ", "NOTEBOOK", "SMARTPHONE", "CELULAR", "IPHONE", "TABLET", "MONITOR", "FONE", "CAMERA", "CONSOLE",
                "PLAYSTATION", "XBOX", "IMPRESSORA", "COMPUTADOR", "ROTEADOR", "CAIXA DE SOM", "SOUNDBAR", "SMARTWATCH", "KINDLE"))
        {
            return TipoBem.Eletronico;
        }

        if (Tem("SOFA", "CADEIRA", "MESA", "CAMA", "ARMARIO", "GUARDA-ROUPA", "GUARDA ROUPA", "RACK", "ESTANTE", "COLCHAO", "POLTRONA", "CRIADO", "COMODA",
                "PAINEL"))
        {
            return TipoBem.Movel;
        }

        return Tem("FURADEIRA", "PARAFUSADEIRA", "SERRA", "LIXADEIRA", "ESMERILHADEIRA", "COMPRESSOR", "LAVADORA DE ALTA", "FERRAMENTA", "CHAVE ")
            ? TipoBem.Ferramenta
            : TipoBem.Outro;
    }

    /// <summary>Já existe uma nota com essa chave no Assetly (importar de novo duplicaria os bens).</summary>
    public bool JaImportada(NotaFiscalXml nota) =>
        nota.Chave.Length > 0 && documentos.Listar().Any(d => string.Equals(d.ChaveAcesso, nota.Chave, StringComparison.Ordinal));

    private static decimal Decimal(XElement? pai, string nome) =>
        decimal.TryParse((string?)pai?.Element(Nfe + nome), NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) ? valor : 0m;
}
