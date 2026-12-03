using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioFotosBensSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioFotosBens
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyDictionary<BemId, DocumentoId> Listar() =>
        _executor.Consultar("SELECT bem_id, documento_id FROM fotos_bens",
                leitor => (new BemId(Guid.Parse(leitor.GetString(0))), new DocumentoId(Guid.Parse(leitor.GetString(1)))), "Não foi possível ler as fotos dos bens")
            .ToDictionary(f => f.Item1, f => f.Item2);

    public void Definir(BemId bem, DocumentoId? documento)
    {
        if (documento is not { } id)
        {
            _executor.Executar("DELETE FROM fotos_bens WHERE bem_id = $bem", "Não foi possível tirar a foto do bem", ("$bem", bem.Valor.ToString()));
            return;
        }

        _executor.Executar("""
            INSERT INTO fotos_bens (bem_id, documento_id) VALUES ($bem, $documento)
            ON CONFLICT(bem_id) DO UPDATE SET documento_id = excluded.documento_id
            """, "Não foi possível definir a foto do bem", ("$bem", bem.Valor.ToString()), ("$documento", id.Valor.ToString()));
    }
}
