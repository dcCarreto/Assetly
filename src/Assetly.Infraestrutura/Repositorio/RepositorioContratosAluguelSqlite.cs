using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioContratosAluguelSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioContratosAluguel
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<ContratoAluguel> Listar() =>
        _executor.Consultar("SELECT * FROM contratos_aluguel", l => new ContratoAluguel(new BemId(Guid.Parse(l.GetString(l.GetOrdinal("bem_id")))),
            ConversorSqlite.Data(l, "inicio")!.Value, Enum.Parse<IndiceReajuste>(l.GetString(l.GetOrdinal("indice"))), ConversorSqlite.Data(l, "ultimo_reajuste"),
            l.GetInt64(l.GetOrdinal("inquilino_pj")) != 0), "Não foi possível ler os contratos de aluguel");

    public void Salvar(ContratoAluguel contrato) =>
        _executor.Executar("""
            INSERT INTO contratos_aluguel (bem_id, inicio, indice, ultimo_reajuste, inquilino_pj) VALUES ($bem, $inicio, $indice, $ultimo, $pj)
            ON CONFLICT(bem_id) DO UPDATE SET inicio = excluded.inicio, indice = excluded.indice, ultimo_reajuste = excluded.ultimo_reajuste,
                inquilino_pj = excluded.inquilino_pj
            """, "Não foi possível salvar o contrato de aluguel",
            ("$bem", contrato.Imovel.Valor.ToString()), ("$inicio", ConversorSqlite.Texto(contrato.Inicio)!), ("$indice", contrato.Indice.ToString()),
            ("$ultimo", ConversorSqlite.Nulo(ConversorSqlite.Texto(contrato.UltimoReajuste))), ("$pj", contrato.InquilinoPessoaJuridica ? 1 : 0));

    public void Excluir(BemId imovel) =>
        _executor.Executar("DELETE FROM contratos_aluguel WHERE bem_id = $bem", "Não foi possível excluir o contrato de aluguel", ("$bem", imovel.Valor.ToString()));
}
