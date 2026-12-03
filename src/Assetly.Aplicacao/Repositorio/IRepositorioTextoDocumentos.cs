using Assetly.Dominio.Documento;

namespace Assetly.Aplicacao.Repositorio;

/// <summary>Texto extraído de cada documento e a assinatura do arquivo de quando foi extraído.</summary>
public interface IRepositorioTextoDocumentos
{
    IReadOnlyDictionary<DocumentoId, string> Assinaturas();

    IReadOnlyDictionary<DocumentoId, string> Textos();

    void Salvar(DocumentoId documento, string assinatura, string texto);
}
