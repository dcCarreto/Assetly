using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

public enum TipoLancamento
{
    Despesa,
    Receita,
    Transferencia
}

public enum StatusLancamento
{
    Previsto,
    Atrasado,
    Pago
}

/// <summary>Quem gerou o lançamento automaticamente (nulo = digitado pelo usuário).</summary>
public enum OrigemLancamento
{
    Emprestimo,
    OperacaoInvestimento,
    Importacao
}

/// <summary>
/// Um movimento de dinheiro numa conta: receita, despesa ou transferência entre contas. "Previsto" enquanto não tem data de
/// pagamento (conta a pagar ou a receber); ao pagar, entra no saldo. Parcelas de uma compra compartilham o
/// <see cref="GrupoId"/>; uma conta recorrente (salário, assinatura) gera a do mês seguinte ao ser paga.
/// </summary>
public sealed class Lancamento
{
    public const int TamanhoMaximoDescricao = 160;

    public LancamentoId Id { get; }
    public TipoLancamento Tipo { get; private set; }
    public ContaFinanceiraId ContaId { get; private set; }
    public ContaFinanceiraId? ContaDestinoId { get; private set; }
    public Dinheiro Valor { get; private set; } = null!;

    /// <summary>Vencimento (ou data da compra, no cartão).</summary>
    public DateOnly Data { get; private set; }

    public DateOnly? PagoEm { get; private set; }
    public string Descricao { get; private set; } = string.Empty;
    public CategoriaId? CategoriaId { get; private set; }
    public BemId? TitularId { get; private set; }
    public BemId? BemId { get; private set; }
    public string Observacoes { get; private set; } = string.Empty;
    public int? Parcela { get; private set; }
    public int? TotalParcelas { get; private set; }
    public Guid? GrupoId { get; private set; }
    public bool Recorrente { get; private set; }

    /// <summary>Identificador da transação no extrato importado (OFX): importar o mesmo extrato de novo não duplica.</summary>
    public string IdExterno { get; private set; } = string.Empty;

    /// <summary>Numa transferência que paga um cartão: vencimento da fatura paga.</summary>
    public DateOnly? FaturaReferencia { get; private set; }

    public OrigemLancamento? Origem { get; private set; }
    public Guid? OrigemId { get; private set; }

    private Lancamento(LancamentoId id) => Id = id;

    public static Lancamento Criar(TipoLancamento tipo, ContaFinanceiraId conta, ContaFinanceiraId? contaDestino, Dinheiro valor, DateOnly data,
        string? descricao, CategoriaId? categoria, BemId? titular = null, BemId? bem = null, string? observacoes = null)
    {
        var lancamento = new Lancamento(LancamentoId.Novo());
        lancamento.Atualizar(tipo, conta, contaDestino, valor, data, descricao, categoria, titular, bem, observacoes);
        return lancamento;
    }

    public static Lancamento Restaurar(LancamentoId id, TipoLancamento tipo, ContaFinanceiraId conta, ContaFinanceiraId? contaDestino, Dinheiro valor,
        DateOnly data, DateOnly? pagoEm, string descricao, CategoriaId? categoria, BemId? titular, BemId? bem, string observacoes, int? parcela,
        int? totalParcelas, Guid? grupo, bool recorrente, string idExterno, DateOnly? faturaReferencia, OrigemLancamento? origem, Guid? origemId)
    {
        var lancamento = new Lancamento(id);
        lancamento.Atualizar(tipo, conta, contaDestino, valor, data, descricao, categoria, titular, bem, observacoes);
        lancamento.PagoEm = pagoEm;
        lancamento.Parcela = parcela;
        lancamento.TotalParcelas = totalParcelas;
        lancamento.GrupoId = grupo;
        lancamento.Recorrente = recorrente;
        lancamento.IdExterno = idExterno ?? string.Empty;
        lancamento.FaturaReferencia = faturaReferencia;
        lancamento.Origem = origem;
        lancamento.OrigemId = origemId;
        return lancamento;
    }

    public void Atualizar(TipoLancamento tipo, ContaFinanceiraId conta, ContaFinanceiraId? contaDestino, Dinheiro valor, DateOnly data,
        string? descricao, CategoriaId? categoria, BemId? titular, BemId? bem, string? observacoes)
    {
        if (tipo == TipoLancamento.Transferencia)
        {
            if (contaDestino is null)
            {
                throw new ArgumentException("escolha a conta de destino da transferência.");
            }

            if (contaDestino.Value.Equals(conta))
            {
                throw new ArgumentException("a conta de destino precisa ser diferente da conta de origem.");
            }

            categoria = null;
        }
        else
        {
            contaDestino = null;
        }

        Valor = valor ?? throw new ArgumentNullException(nameof(valor), "valor do lançamento é obrigatório");
        if (valor.Valor == 0)
        {
            throw new ArgumentException("o valor do lançamento precisa ser maior que zero.");
        }

        Tipo = tipo;
        ContaId = conta;
        ContaDestinoId = contaDestino;
        Data = data;
        Descricao = Validacao.ExigirTexto(descricao, "descrição do lançamento", TamanhoMaximoDescricao);
        CategoriaId = categoria;
        TitularId = titular;
        BemId = bem;
        Observacoes = Validacao.TextoOpcional(observacoes, "observações do lançamento", 500);
    }

    /// <summary>O imóvel, veículo ou outro bem de que o lançamento trata (IPTU, IPVA, seguro); nulo solta.</summary>
    public void DefinirBem(BemId? bem) => BemId = bem;

    public void DefinirParcela(int parcela, int total, Guid grupo)
    {
        if (total < 1 || parcela < 1 || parcela > total)
        {
            throw new ArgumentException("parcela inválida.");
        }

        Parcela = parcela;
        TotalParcelas = total;
        GrupoId = grupo;
    }

    public void DefinirRecorrencia(bool recorrente) => Recorrente = recorrente;

    public void DefinirIdExterno(string? idExterno) => IdExterno = Validacao.TextoOpcional(idExterno, "identificador do extrato", 200);

    public void DefinirFatura(DateOnly? vencimentoFatura) => FaturaReferencia = Tipo == TipoLancamento.Transferencia ? vencimentoFatura : null;

    public void DefinirOrigem(OrigemLancamento origem, Guid origemId)
    {
        Origem = origem;
        OrigemId = origemId;
    }

    public void Pagar(DateOnly pagoEm)
    {
        if (PagoEm is not null)
        {
            throw new InvalidOperationException("este lançamento já está pago.");
        }

        PagoEm = pagoEm;
    }

    public void DesfazerPagamento()
    {
        if (PagoEm is null)
        {
            throw new InvalidOperationException("este lançamento não está pago.");
        }

        PagoEm = null;
    }

    public StatusLancamento StatusEm(DateOnly hoje) =>
        PagoEm is not null ? StatusLancamento.Pago : Data < hoje ? StatusLancamento.Atrasado : StatusLancamento.Previsto;

    /// <summary>O mesmo lançamento no mês seguinte (previsto), para um recorrente.</summary>
    public Lancamento ProximaRecorrencia()
    {
        if (!Recorrente)
        {
            throw new InvalidOperationException("este lançamento não é recorrente.");
        }

        var proximo = Criar(Tipo, ContaId, ContaDestinoId, Valor, Data.AddMonths(1), Descricao, CategoriaId, TitularId, BemId, Observacoes);
        proximo.Recorrente = true;
        return proximo;
    }

    public bool EhProximaRecorrencia(Lancamento outro) =>
        outro.Recorrente && outro.Tipo == Tipo && outro.ContaId.Equals(ContaId) && outro.Descricao == Descricao && outro.Data == Data.AddMonths(1);
}
