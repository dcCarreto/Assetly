namespace Assetly.Dominio.Garantia;

public enum TipoGarantia
{
    Fabricante,
    Estendida,
    Loja,
    Servico,
    Outra,

    /// <summary>Garantia legal do Código de Defesa do Consumidor (art. 26): 90 dias para bens duráveis, contados da entrega.</summary>
    Legal
}
