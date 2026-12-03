using System.Globalization;
using System.Text.Json;
using Assetly.Aplicacao.Servico;

namespace Assetly.Infraestrutura.Cotacoes;

/// <summary>
/// Cotações no Yahoo Finance (ações, FIIs, ETFs e BDRs da B3, ações de fora, cripto e câmbio) e índices no Banco Central do
/// Brasil (SGS: CDI, Selic, IPCA). Nenhum dos dois pede cadastro. Só os códigos e os números das séries saem do computador.
/// </summary>
public sealed class ServicoCotacoesOnline : IServicoCotacoes
{
    private const int ConsultasSimultaneas = 4;
    private readonly HttpClient _http;

    public ServicoCotacoesOnline() : this(new HttpClient())
    {
    }

    public ServicoCotacoesOnline(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Assetly)");
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public string Declaracao =>
        "Para obter cotações, o Assetly consulta na internet o Yahoo Finance (ações, FIIs, ETFs, BDRs e cripto) e o Banco Central "
        + "do Brasil (CDI, Selic e IPCA para calcular a renda fixa; IGP-M e IPCA para o reajuste de aluguel). Só são enviados os códigos dos investimentos (ex.: PETR4) e os "
        + "números das séries do Banco Central — nenhum valor, quantidade, nome ou outro dado seu sai do computador.";

    public async Task<IReadOnlyList<CotacaoOnline>> CotacoesAsync(IReadOnlyCollection<string> codigos, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        using var limite = new SemaphoreSlim(ConsultasSimultaneas);
        var tarefas = codigos.Distinct(StringComparer.OrdinalIgnoreCase).Select(async codigo =>
        {
            await limite.WaitAsync(cancelamento).ConfigureAwait(false);
            try
            {
                var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(codigo)}?range=1d&interval=1d";
                using var resposta = await _http.GetAsync(url, cancelamento).ConfigureAwait(false);
                return resposta.IsSuccessStatusCode ? LerYahoo(codigo, await resposta.Content.ReadAsStringAsync(cancelamento).ConfigureAwait(false)) : null;
            }
            catch (Exception excecao) when (excecao is HttpRequestException or TaskCanceledException or JsonException && !cancelamento.IsCancellationRequested)
            {
                // Um código que falha (inexistente, serviço fora) não impede os outros.
                return null;
            }
            finally
            {
                limite.Release();
            }
        });
        return (await Task.WhenAll(tarefas).ConfigureAwait(false)).OfType<CotacaoOnline>().ToList();
    }

    public async Task<IReadOnlyList<ValorIndice>> IndiceAsync(SerieIndice serie, DateOnly desde, DateOnly ate, CancellationToken cancelamento)
    {
        // O SGS limita consultas de séries diárias a 10 anos.
        var valores = new List<ValorIndice>();
        for (var inicio = desde; inicio <= ate; inicio = inicio.AddYears(10))
        {
            var fim = inicio.AddYears(10).AddDays(-1) < ate ? inicio.AddYears(10).AddDays(-1) : ate;
            var url = $"https://api.bcb.gov.br/dados/serie/bcdata.sgs.{(int)serie}/dados?formato=json"
                      + $"&dataInicial={inicio.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}&dataFinal={fim.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
            using var resposta = await _http.GetAsync(url, cancelamento).ConfigureAwait(false);
            // Sem dados no período o SGS responde 404: não é erro, só não há valor novo ainda.
            if (resposta.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                continue;
            }

            resposta.EnsureSuccessStatusCode();
            valores.AddRange(LerSgs(await resposta.Content.ReadAsStringAsync(cancelamento).ConfigureAwait(false)));
        }

        return valores;
    }

    /// <summary>Lê a resposta do gráfico do Yahoo (chart.result[0].meta). Nulo sem preço.</summary>
    public static CotacaoOnline? LerYahoo(string codigo, string json)
    {
        using var documento = JsonDocument.Parse(json);
        if (!documento.RootElement.TryGetProperty("chart", out var chart) || !chart.TryGetProperty("result", out var resultado)
            || resultado.ValueKind != JsonValueKind.Array || resultado.GetArrayLength() == 0 || !resultado[0].TryGetProperty("meta", out var meta)
            || !meta.TryGetProperty("regularMarketPrice", out var preco) || preco.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        var moeda = meta.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()!.ToUpperInvariant() : string.Empty;
        var em = meta.TryGetProperty("regularMarketTime", out var t) && t.ValueKind == JsonValueKind.Number
            ? DateTimeOffset.FromUnixTimeSeconds(t.GetInt64())
            : DateTimeOffset.Now;
        var valor = preco.GetDecimal();
        return valor > 0 ? new CotacaoOnline(codigo, valor, moeda, em) : null;
    }

    /// <summary>Lê a resposta do SGS: [{"data":"02/01/2024","valor":"0.043739"}, ...].</summary>
    public static IReadOnlyList<ValorIndice> LerSgs(string json)
    {
        using var documento = JsonDocument.Parse(json);
        if (documento.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return documento.RootElement.EnumerateArray()
            .Select(item => (
                Data: item.TryGetProperty("data", out var d) ? d.GetString() : null,
                Valor: item.TryGetProperty("valor", out var v) ? v.GetString() : null))
            .Where(x => DateOnly.TryParseExact(x.Data, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                        && decimal.TryParse(x.Valor, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            .Select(x => new ValorIndice(DateOnly.ParseExact(x.Data!, "dd/MM/yyyy", CultureInfo.InvariantCulture),
                decimal.Parse(x.Valor!, NumberStyles.Number, CultureInfo.InvariantCulture)))
            .ToList();
    }
}
