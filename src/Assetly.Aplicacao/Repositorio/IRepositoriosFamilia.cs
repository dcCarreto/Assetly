using Assetly.Dominio.Bem;

namespace Assetly.Aplicacao.Repositorio;

/// <summary>Dados de uma pessoa da família (a pessoa é um bem do tipo Pessoa).</summary>
public sealed record DadosPessoa(BemId Pessoa, string Cpf, DateOnly? Nascimento, string Parentesco, bool DependenteIr)
{
    public int? IdadeEm(DateOnly data) =>
        Nascimento is { } n ? data.Year - n.Year - (data < n.AddYears(data.Year - n.Year) ? 1 : 0) : null;
}

public enum TipoCompromissoSaude
{
    Consulta,
    Exame,
    Vacina,
    Receita,
    Retorno,
    Outro
}

/// <summary>Consulta ou exame marcado, vacina (dose ou reforço) ou receita com validade (a de controlados vale 30 dias).</summary>
public sealed record CompromissoSaude(Guid Id, BemId Pessoa, TipoCompromissoSaude Tipo, string Descricao, DateOnly Data, DateOnly? ValidoAte, string Local,
    bool Concluido);

/// <summary>Uma linha do histórico de alterações.</summary>
public sealed record EntradaHistorico(string Tabela, string Registro, BemId? Bem, char Acao, DateTimeOffset Em, string Dispositivo);

public interface IRepositorioPessoas
{
    IReadOnlyList<DadosPessoa> Listar();

    void Salvar(DadosPessoa dados);
}

public interface IRepositorioCompromissosSaude
{
    IReadOnlyList<CompromissoSaude> Listar();

    void Salvar(CompromissoSaude compromisso);

    void Excluir(Guid id);
}

public interface IRepositorioHistorico
{
    /// <summary>Do mais recente para o mais antigo: de um registro (ou de um bem e do que é dele) ou, sem filtro, de tudo.</summary>
    IReadOnlyList<EntradaHistorico> Listar(string? registro = null, BemId? bem = null, int limite = 300);
}
