using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Documento;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>
/// Mantém o texto de dentro dos documentos para a busca geral (Ctrl+K): aos poucos, em segundo plano, lê os documentos novos
/// ou cujo arquivo mudou. A leitura em si (OCR do Windows, PDF) fica com quem chama; aqui só o que ler e o que guardar.
/// </summary>
public sealed class IndiceDocumentos(IRepositorioDocumento documentos, IRepositorioTextoDocumentos textos, Func<string, string?> extrair)
{
    /// <summary>Texto guardado por documento (o bastante para achar palavras numa nota ou contrato).</summary>
    public const int TamanhoMaximo = 20_000;

    /// <summary>Documentos ainda não lidos ou cujo arquivo mudou desde a última leitura.</summary>
    public IReadOnlyList<Documento> Pendentes()
    {
        var assinaturas = textos.Assinaturas();
        return documentos.Listar()
            .Where(d => d.Status != StatusDocumento.Ausente && Assinatura(d) is { } assinatura && assinaturas.GetValueOrDefault(d.Id) != assinatura)
            .ToList();
    }

    /// <summary>Lê até <paramref name="maximo"/> documentos pendentes. Um arquivo que não dá para ler fica com texto vazio
    /// (não é tentado de novo até mudar).</summary>
    public int IndexarProximos(int maximo)
    {
        var lidos = 0;
        foreach (var documento in Pendentes().Take(maximo))
        {
            var assinatura = Assinatura(documento);
            if (assinatura is null)
            {
                continue;
            }

            var texto = extrair(documento.CaminhoLocal.Valor) ?? string.Empty;
            texto = string.Join(' ', texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            textos.Salvar(documento.Id, assinatura, texto.Length > TamanhoMaximo ? texto[..TamanhoMaximo] : texto);
            lidos++;
        }

        return lidos;
    }

    private static string? Assinatura(Documento documento)
    {
        var arquivo = new FileInfo(documento.CaminhoLocal.Valor);
        return arquivo.Exists ? $"{arquivo.Length}|{arquivo.LastWriteTimeUtc.Ticks}" : null;
    }
}
