using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Repositorio;

public interface IRepositorioContaFinanceira
{
    IReadOnlyList<ContaFinanceira> Listar();

    ContaFinanceira? BuscarPorId(ContaFinanceiraId id);

    void Salvar(ContaFinanceira conta);

    void Excluir(ContaFinanceiraId id);
}

public interface IRepositorioCategoria
{
    IReadOnlyList<Categoria> Listar();

    void Salvar(Categoria categoria);

    void SalvarTodos(IEnumerable<Categoria> categorias)
    {
        foreach (var categoria in categorias)
        {
            Salvar(categoria);
        }
    }

    void Excluir(CategoriaId id);
}

public interface IRepositorioLancamento
{
    IReadOnlyList<Lancamento> Listar();

    Lancamento? BuscarPorId(LancamentoId id);

    void Salvar(Lancamento lancamento);

    /// <summary>Várias de uma vez (parcelas, importação) — no banco, numa única transação.</summary>
    void SalvarTodos(IEnumerable<Lancamento> lancamentos)
    {
        foreach (var lancamento in lancamentos)
        {
            Salvar(lancamento);
        }
    }

    void Excluir(LancamentoId id);

    void ExcluirTodos(IEnumerable<LancamentoId> ids)
    {
        foreach (var id in ids)
        {
            Excluir(id);
        }
    }
}

/// <summary>De onde vem um movimento do livro-caixa: um lançamento do financeiro ou um registro de outro módulo, que entra
/// como lançamento sem ser digitado de novo.</summary>
public enum OrigemMovimento
{
    Lancamento,
    DespesaBem,
    Manutencao,
    Abastecimento,
    GastoSaude
}

/// <summary>Conta, categoria e titular escolhidos para um registro de outro módulo (conta de veículo, abastecimento...) no
/// financeiro. O valor e a data continuam no registro original.</summary>
public sealed record VinculoFinanceiro(OrigemMovimento Origem, Guid OrigemId, ContaFinanceiraId? Conta, CategoriaId? Categoria, BemId? Titular);

public interface IRepositorioVinculoFinanceiro
{
    IReadOnlyList<VinculoFinanceiro> Listar();

    void Salvar(VinculoFinanceiro vinculo);
}

/// <summary>Conta usada para os registros de outros módulos que não têm conta escolhida.</summary>
public sealed record ConfiguracaoFinanceira(ContaFinanceiraId? ContaPadrao);

public interface IRepositorioConfiguracaoFinanceira
{
    ConfiguracaoFinanceira Obter();

    void Salvar(ConfiguracaoFinanceira configuracao);
}

public interface IRepositorioOrcamento
{
    IReadOnlyList<Orcamento> Listar();

    void Salvar(Orcamento orcamento);

    void Excluir(OrcamentoId id);
}

public interface IRepositorioMeta
{
    IReadOnlyList<Meta> Listar();

    void Salvar(Meta meta);

    void Excluir(MetaId id);
}
