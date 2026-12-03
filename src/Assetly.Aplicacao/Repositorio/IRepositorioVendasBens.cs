using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Aplicacao.Repositorio;

public sealed record VendaBem(BemId Bem, DateOnly VendidoEm, Dinheiro Valor);

public interface IRepositorioVendasBens
{
    IReadOnlyList<VendaBem> Listar();

    void Salvar(VendaBem venda);

    void Excluir(BemId bem);
}
