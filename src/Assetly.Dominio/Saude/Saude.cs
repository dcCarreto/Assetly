using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Saude;

public sealed class Saude
{
    public static int DiasPadraoPertoDoVencimento => Compartilhado.Antecedencias.Atual.Convenios;

    public SaudeId Id { get; }
    public BemId BemId { get; }
    public TipoSaude Tipo { get; private set; }
    public string Fornecedor { get; private set; }
    public string Contato { get; private set; }
    public PeriodoSaude Periodo { get; private set; }
    public DateOnly? DataCancelamento { get; private set; }

    public PlanoConvenio Plano { get; private set; } = PlanoConvenio.Vazio;

    /// <summary>Mês (dia 1) da última mensalidade já lançada como gasto de saúde; as seguintes são lançadas quando vencem.
    /// Excluir uma mensalidade lançada não a faz voltar.</summary>
    public DateOnly? MensalidadesLancadasAte { get; private set; }

    private Saude(
        SaudeId id,
        BemId bemId,
        TipoSaude tipo,
        string? fornecedor,
        PeriodoSaude periodo,
        string? contato)
    {
        Id = id;
        BemId = bemId;
        Tipo = tipo;
        Fornecedor = Validacao.TextoOpcional(fornecedor, "fornecedor do convênio", 120);
        Periodo = periodo ?? throw new ArgumentNullException(nameof(periodo), "período de saúde é obrigatório");
        Contato = Validacao.TextoOpcional(contato, "contatos de emergência", 160);
    }

    public static Saude Criar(
        BemId bemId,
        TipoSaude tipo,
        string? fornecedor,
        DateOnly iniciaEm,
        DateOnly terminaEm,
        string? contato) =>
        new(SaudeId.Novo(), bemId, tipo, fornecedor, new PeriodoSaude(iniciaEm, terminaEm), contato);

    public static Saude Restaurar(
        SaudeId id,
        BemId bemId,
        TipoSaude tipo,
        string? fornecedor,
        DateOnly iniciaEm,
        DateOnly terminaEm,
        string? contato,
        DateOnly? dataCancelamento,
        PlanoConvenio? plano = null,
        DateOnly? mensalidadesLancadasAte = null)
    {
        var saude = new Saude(id, bemId, tipo, fornecedor, new PeriodoSaude(iniciaEm, terminaEm), contato)
        {
            DataCancelamento = dataCancelamento,
            Plano = plano ?? PlanoConvenio.Vazio,
            MensalidadesLancadasAte = mensalidadesLancadasAte
        };
        return saude;
    }

    public void DefinirPlano(PlanoConvenio plano)
    {
        ArgumentNullException.ThrowIfNull(plano);
        Plano = plano;
    }

    /// <summary>Vencimentos das mensalidades ainda não lançadas até <paramref name="hoje"/>: a partir de
    /// <see cref="PlanoConvenio.Desde"/> (ou do início da vigência), dentro da vigência e antes do cancelamento.</summary>
    public IReadOnlyList<DateOnly> MensalidadesDevidas(DateOnly hoje)
    {
        if (Plano.Mensalidade is null)
        {
            return [];
        }

        var inicio = Plano.Desde is { } desde && desde > Periodo.IniciaEm ? desde : Periodo.IniciaEm;
        var mes = new DateOnly(inicio.Year, inicio.Month, 1);
        if (MensalidadesLancadasAte is { } lancadas && lancadas >= mes)
        {
            mes = lancadas.AddMonths(1);
        }

        var fim = DataCancelamento is { } cancelamento && cancelamento < Periodo.TerminaEm ? cancelamento : Periodo.TerminaEm;
        var devidas = new List<DateOnly>();
        for (; devidas.Count < 120; mes = mes.AddMonths(1))
        {
            var vencimento = Plano.VencimentoNoMes(mes.Year, mes.Month);
            if (vencimento > hoje || vencimento > fim)
            {
                break;
            }

            if (vencimento >= inicio)
            {
                devidas.Add(vencimento);
            }
        }

        return devidas;
    }

    public void RegistrarMensalidadeLancada(DateOnly vencimento)
    {
        var mes = new DateOnly(vencimento.Year, vencimento.Month, 1);
        if (MensalidadesLancadasAte is null || mes > MensalidadesLancadasAte)
        {
            MensalidadesLancadasAte = mes;
        }
    }

    public StatusSaude StatusEm(DateOnly data)
    {
        if (DataCancelamento.HasValue)
        {
            return StatusSaude.Cancelada;
        }

        if (data < Periodo.IniciaEm)
        {
            return StatusSaude.NaoIniciada;
        }

        if (Periodo.EstaVencidaEm(data))
        {
            return StatusSaude.Vencida;
        }

        if (Periodo.VenceEmAte(data, DiasPadraoPertoDoVencimento))
        {
            return StatusSaude.PertoDoVencimento;
        }

        return StatusSaude.Ativa;
    }

    public void AlterarTipo(TipoSaude tipo)
    {
        ExigirNaoCancelada();
        Tipo = tipo;
    }

    public void AlterarFornecedor(string? fornecedor)
    {
        ExigirNaoCancelada();
        Fornecedor = Validacao.TextoOpcional(fornecedor, "fornecedor do convênio", 120);
    }

    public void AlterarPeriodo(DateOnly iniciaEm, DateOnly terminaEm)
    {
        ExigirNaoCancelada();
        Periodo = new PeriodoSaude(iniciaEm, terminaEm);
    }

    public void AtualizarContato(string? contato)
    {
        ExigirNaoCancelada();
        Contato = Validacao.TextoOpcional(contato, "contatos de emergência", 160);
    }

    public void Cancelar(DateOnly dataCancelamento)
    {
        ExigirNaoCancelada();
        DataCancelamento = dataCancelamento;
    }

    private void ExigirNaoCancelada()
    {
        if (DataCancelamento.HasValue)
        {
            throw new InvalidOperationException("registro de saúde já está cancelado");
        }
    }
}
