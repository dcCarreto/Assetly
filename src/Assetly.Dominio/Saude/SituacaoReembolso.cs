namespace Assetly.Dominio.Saude;

/// <summary>Pedido de reembolso de um gasto de saúde ao plano.</summary>
public enum SituacaoReembolso
{
    NaoPedido,
    Aguardando,
    Recebido,
    Negado
}
