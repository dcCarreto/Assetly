using Assetly.Dominio.Bem;

namespace Assetly.Aplicacao.Repositorio;

public enum IndiceReajuste
{
    Igpm,
    Ipca,
    Nenhum
}

/// <summary>Contrato de locação de um imóvel alugado a alguém.</summary>
public sealed record ContratoAluguel(BemId Imovel, DateOnly Inicio, IndiceReajuste Indice, DateOnly? UltimoReajuste, bool InquilinoPessoaJuridica)
{
    /// <summary>Aniversário do contrato em que cabe o próximo reajuste (pode já ter passado: reajuste pendente).</summary>
    public DateOnly ProximoReajuste => (UltimoReajuste ?? Inicio).AddYears(1);
}

public interface IRepositorioContratosAluguel
{
    IReadOnlyList<ContratoAluguel> Listar();

    void Salvar(ContratoAluguel contrato);

    void Excluir(BemId imovel);
}
