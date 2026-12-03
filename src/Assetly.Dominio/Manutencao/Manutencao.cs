using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Manutencao;

public sealed class Manutencao
{
    public ManutencaoId Id { get; }
    public BemId BemId { get; }
    public TipoManutencao Tipo { get; private set; }
    public string Descricao { get; private set; }
    public DateOnly AgendadaPara { get; private set; }
    public DateOnly? ConcluidaEm { get; private set; }
    public Dinheiro? Custo { get; private set; }
    public StatusManutencao Status { get; private set; }

    public const int MaximoMesesRecorrencia = 120;

    /// <summary>Repetir a cada tantos meses (troca de óleo, filtro, dedetização, limpeza do ar-condicionado): concluir agenda a
    /// próxima. Nulo = não se repete.</summary>
    public int? RepetirACadaMeses { get; private set; }

    public void DefinirRecorrencia(int? meses)
    {
        if (meses is < 1 or > MaximoMesesRecorrencia)
        {
            throw new ArgumentException($"a repetição deve ser de 1 a {MaximoMesesRecorrencia} meses.");
        }

        RepetirACadaMeses = meses;
    }

    /// <summary>A próxima manutenção da série, a partir da data em que esta foi concluída (nula se não se repete ou não foi concluída).</summary>
    public Manutencao? ProximaRecorrencia()
    {
        if (RepetirACadaMeses is not { } meses || Status != StatusManutencao.Concluida || ConcluidaEm is not { } concluida)
        {
            return null;
        }

        var proxima = Agendar(BemId, Tipo, Descricao, concluida.AddMonths(meses));
        proxima.RepetirACadaMeses = meses;
        return proxima;
    }

    private Manutencao(
        ManutencaoId id,
        BemId bemId,
        TipoManutencao tipo,
        string? descricao,
        DateOnly agendadaPara)
    {
        Id = id;
        BemId = bemId;
        Tipo = tipo;
        Descricao = Validacao.ExigirTexto(descricao, "descrição da manutenção", 240);
        AgendadaPara = agendadaPara;
        Status = StatusManutencao.Agendada;
    }

    public static Manutencao Agendar(BemId bemId, TipoManutencao tipo, string? descricao, DateOnly agendadaPara) =>
        new(ManutencaoId.Novo(), bemId, tipo, descricao, agendadaPara);

    public static Manutencao Restaurar(
        ManutencaoId id,
        BemId bemId,
        TipoManutencao tipo,
        string? descricao,
        DateOnly agendadaPara,
        DateOnly? concluidaEm,
        Dinheiro? custo,
        StatusManutencao status)
    {
        var manutencao = new Manutencao(id, bemId, tipo, descricao, agendadaPara)
        {
            ConcluidaEm = concluidaEm,
            Custo = custo,
            Status = status
        };
        return manutencao;
    }

    public StatusManutencao StatusEm(DateOnly data)
    {
        if (Status is StatusManutencao.Concluida or StatusManutencao.Cancelada)
        {
            return Status;
        }

        return AgendadaPara < data ? StatusManutencao.Atrasada : StatusManutencao.Agendada;
    }

    public void Reagendar(DateOnly agendadaPara)
    {
        ExigirAberta();
        AgendadaPara = agendadaPara;
        Status = StatusManutencao.Agendada;
    }

    public void AtualizarDescricao(string? descricao)
    {
        Descricao = Validacao.ExigirTexto(descricao, "descrição da manutenção", 240);
    }

    public void AlterarTipo(TipoManutencao tipo)
    {
        Tipo = tipo;
    }

    public void Concluir(DateOnly concluidaEm, Dinheiro? custo)
    {
        ExigirAberta();
        ConcluidaEm = concluidaEm;
        Custo = custo;
        Status = StatusManutencao.Concluida;
    }

    public void Cancelar()
    {
        ExigirAberta();
        Status = StatusManutencao.Cancelada;
    }

    private void ExigirAberta()
    {
        if (Status is StatusManutencao.Concluida or StatusManutencao.Cancelada)
        {
            throw new InvalidOperationException("manutenção já está encerrada");
        }
    }
}
