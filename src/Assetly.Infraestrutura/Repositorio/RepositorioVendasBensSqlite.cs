using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioVendasBensSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioVendasBens
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<VendaBem> Listar() =>
        _executor.Consultar("SELECT * FROM vendas_bens", l => new VendaBem(new BemId(Guid.Parse(l.GetString(l.GetOrdinal("bem_id")))),
            ConversorSqlite.Data(l, "vendido_em")!.Value, ConversorSqlite.LerDinheiro(l, "valor", "moeda")!), "Não foi possível ler as vendas de bens");

    public void Salvar(VendaBem venda) =>
        _executor.Executar("""
            INSERT INTO vendas_bens (bem_id, vendido_em, valor, moeda) VALUES ($bem, $data, $valor, $moeda)
            ON CONFLICT(bem_id) DO UPDATE SET vendido_em = excluded.vendido_em, valor = excluded.valor, moeda = excluded.moeda
            """, "Não foi possível salvar a venda do bem",
            ("$bem", venda.Bem.Valor.ToString()), ("$data", ConversorSqlite.Texto(venda.VendidoEm)!), ("$valor", ConversorSqlite.Valor(venda.Valor)!),
            ("$moeda", ConversorSqlite.Moeda(venda.Valor)!));

    public void Excluir(BemId bem) =>
        _executor.Executar("DELETE FROM vendas_bens WHERE bem_id = $bem", "Não foi possível desfazer a venda", ("$bem", bem.Valor.ToString()));
}
