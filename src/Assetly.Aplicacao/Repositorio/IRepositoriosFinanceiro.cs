using Assetly.Dominio.Bem;
using Assetly.Aplicacao.Servico;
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
    GastoSaude,
    Investimento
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
/// <param name="CotacoesAutomaticas">Obter cotações e índices online sozinho (ligado pelo usuário em Configurações).</param>
/// <param name="AvisoCotacoesAceito">O usuário já viu e aceitou o aviso do que é enviado ao obter cotações.</param>
public sealed record ConfiguracaoFinanceira(ContaFinanceiraId? ContaPadrao, bool CotacoesAutomaticas = false, bool AvisoCotacoesAceito = false,
    DateTimeOffset? CotacoesAtualizadasEm = null);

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

public interface IRepositorioAtivo
{
    IReadOnlyList<Ativo> Listar();

    Ativo? BuscarPorId(AtivoId id);

    void Salvar(Ativo ativo);

    void Excluir(AtivoId id);
}

public interface IRepositorioOperacaoInvestimento
{
    IReadOnlyList<OperacaoInvestimento> Listar();

    void Salvar(OperacaoInvestimento operacao);

    void Excluir(OperacaoInvestimentoId id);
}

/// <summary>Séries de índices (CDI, Selic, IPCA) guardadas localmente para calcular a renda fixa sem internet.</summary>
public interface IRepositorioIndice
{
    IReadOnlyList<ValorIndice> Listar(SerieIndice serie);

    void Salvar(SerieIndice serie, IEnumerable<ValorIndice> valores);
}

public interface IRepositorioEmprestimo
{
    IReadOnlyList<Emprestimo> Listar();

    void Salvar(Emprestimo emprestimo);

    void Excluir(EmprestimoId id);
}

public interface IRepositorioRegraCategorizacao
{
    IReadOnlyList<RegraCategorizacao> Listar();

    void Salvar(RegraCategorizacao regra);

    void Excluir(RegraCategorizacaoId id);
}
