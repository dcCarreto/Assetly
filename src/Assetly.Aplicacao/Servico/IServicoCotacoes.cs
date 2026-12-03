namespace Assetly.Aplicacao.Servico;

/// <summary>Séries do Banco Central (SGS) usadas na renda fixa. O número é o código da série.</summary>
public enum SerieIndice
{
    Selic = 11,
    Cdi = 12,
    Ipca = 433,

    /// <summary>IGP-M (FGV), % no mês — o índice mais comum de reajuste de aluguel.</summary>
    Igpm = 189
}

/// <summary>Um valor de índice: % ao dia (CDI, Selic) ou % no mês (IPCA, datado no dia 1º).</summary>
public sealed record ValorIndice(DateOnly Data, decimal Valor);

public sealed record CotacaoOnline(string Codigo, decimal Preco, string Moeda, DateTimeOffset Em);

/// <summary>Cotações e índices obtidos na internet. Só os códigos dos ativos (ex.: PETR4) e os números das séries são
/// enviados — nenhum valor, quantidade ou dado pessoal.</summary>
public interface IServicoCotacoes
{
    /// <summary>Texto mostrado ao usuário: quais serviços são consultados e o que é enviado.</summary>
    string Declaracao { get; }

    /// <summary>Cotação de cada código (no formato do serviço: PETR4.SA, BTC-BRL...). Os que falharem ficam de fora.</summary>
    Task<IReadOnlyList<CotacaoOnline>> CotacoesAsync(IReadOnlyCollection<string> codigos, CancellationToken cancelamento);

    Task<IReadOnlyList<ValorIndice>> IndiceAsync(SerieIndice serie, DateOnly desde, DateOnly ate, CancellationToken cancelamento);
}
