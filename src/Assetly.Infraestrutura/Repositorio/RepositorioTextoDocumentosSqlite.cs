using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Documento;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioTextoDocumentosSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioTextoDocumentos
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyDictionary<DocumentoId, string> Assinaturas() =>
        _executor.Consultar("SELECT documento_id, assinatura FROM documentos_texto", l => (new DocumentoId(Guid.Parse(l.GetString(0))), l.GetString(1)),
            "Não foi possível ler o índice dos documentos").ToDictionary(x => x.Item1, x => x.Item2);

    public IReadOnlyDictionary<DocumentoId, string> Textos() =>
        _executor.Consultar("SELECT documento_id, texto FROM documentos_texto WHERE texto <> ''", l => (new DocumentoId(Guid.Parse(l.GetString(0))), l.GetString(1)),
            "Não foi possível ler o índice dos documentos").ToDictionary(x => x.Item1, x => x.Item2);

    public void Salvar(DocumentoId documento, string assinatura, string texto) =>
        _executor.Executar("""
            INSERT INTO documentos_texto (documento_id, assinatura, texto) VALUES ($id, $assinatura, $texto)
            ON CONFLICT(documento_id) DO UPDATE SET assinatura = excluded.assinatura, texto = excluded.texto
            """, "Não foi possível guardar o texto do documento",
            ("$id", documento.Valor.ToString()), ("$assinatura", assinatura), ("$texto", texto));
}
