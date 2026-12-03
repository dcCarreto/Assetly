using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;

namespace Assetly.Aplicacao.Repositorio;

/// <summary>Foto principal de cada bem (um documento de imagem do próprio bem).</summary>
public interface IRepositorioFotosBens
{
    IReadOnlyDictionary<BemId, DocumentoId> Listar();

    void Definir(BemId bem, DocumentoId? documento);
}
