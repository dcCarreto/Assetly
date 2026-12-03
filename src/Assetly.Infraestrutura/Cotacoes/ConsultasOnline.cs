using System.Globalization;
using System.Net;
using System.Text.Json;
using Assetly.Aplicacao.Servico;

namespace Assetly.Infraestrutura.Cotacoes;

/// <summary>
/// CEP no ViaCEP, CNPJ e feriados na BrasilAPI, tabela FIPE na Parallelum e câmbio (PTAX) no Banco Central. Nenhum pede
/// cadastro. Só o necessário sai do computador: o CEP, o CNPJ, o código ou a marca/modelo do veículo, as moedas e o ano.
/// </summary>
public sealed class ConsultasOnline : IConsultasOnline
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
    private readonly HttpClient _http;

    public ConsultasOnline() : this(new HttpClient())
    {
    }

    public ConsultasOnline(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; Assetly)");
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public string Declaracao(ServicoOnline servico) => servico switch
    {
        ServicoOnline.Cep => "Busca o endereço pelo CEP no ViaCEP (viacep.com.br). Só o CEP digitado é enviado.",
        ServicoOnline.Cnpj => "Busca o nome da empresa pelo CNPJ na BrasilAPI (brasilapi.com.br), que usa os dados públicos da Receita Federal. Só o CNPJ é enviado.",
        ServicoOnline.Fipe => "Busca o valor do veículo na tabela FIPE pela Parallelum (fipe.parallelum.com.br) ou, quando ela não responde, pela BrasilAPI (brasilapi.com.br). São enviados só a marca, o modelo, o código FIPE e o ano — nenhuma placa, chassi ou dado seu.",
        ServicoOnline.Cambio => "Busca o câmbio oficial (PTAX) no Banco Central do Brasil (olinda.bcb.gov.br) para converter em reais bens, contas e investimentos em outra moeda. Só os códigos das moedas (USD, EUR...) são enviados.",
        _ => "Busca os feriados nacionais na BrasilAPI (brasilapi.com.br) para contar os dias úteis da renda fixa e o vencimento do DARF. Só o ano é enviado."
    };

    public async Task<EnderecoCep?> CepAsync(string cep, CancellationToken cancelamento) =>
        await Obter($"https://viacep.com.br/ws/{Uri.EscapeDataString(cep)}/json/", LerCep, cancelamento).ConfigureAwait(false);

    public async Task<EmpresaCnpj?> CnpjAsync(string cnpj, CancellationToken cancelamento) =>
        await Obter($"https://brasilapi.com.br/api/cnpj/v1/{Uri.EscapeDataString(cnpj)}", LerCnpj, cancelamento).ConfigureAwait(false);

    public async Task<IReadOnlyList<OpcaoFipe>> MarcasFipeAsync(TipoVeiculoFipe tipo, CancellationToken cancelamento) =>
        await Obter($"{Fipe(tipo)}/brands", LerOpcoesFipe, cancelamento).ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<OpcaoFipe>> ModelosFipeAsync(TipoVeiculoFipe tipo, string marca, CancellationToken cancelamento) =>
        await Obter($"{Fipe(tipo)}/brands/{Uri.EscapeDataString(marca)}/models", LerOpcoesFipe, cancelamento).ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<OpcaoFipe>> AnosFipeAsync(TipoVeiculoFipe tipo, string marca, string modelo, CancellationToken cancelamento) =>
        await Obter($"{Fipe(tipo)}/brands/{Uri.EscapeDataString(marca)}/models/{Uri.EscapeDataString(modelo)}/years", LerOpcoesFipe, cancelamento).ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<OpcaoFipe>> AnosPorCodigoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, CancellationToken cancelamento) =>
        await Obter($"{Fipe(tipo)}/{Uri.EscapeDataString(codigoFipe)}/years", LerOpcoesFipe, cancelamento).ConfigureAwait(false) ?? [];

    public async Task<PrecoFipe?> PrecoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, string ano, CancellationToken cancelamento)
    {
        try
        {
            return await Obter($"{Fipe(tipo)}/{Uri.EscapeDataString(codigoFipe)}/years/{Uri.EscapeDataString(ano)}", LerPrecoFipe, cancelamento).ConfigureAwait(false);
        }
        catch (Exception excecao) when (excecao is HttpRequestException or TaskCanceledException && !cancelamento.IsCancellationRequested)
        {
            // A Parallelum é um serviço comunitário: fora do ar, a BrasilAPI tem a mesma tabela pelo código.
            return await Obter($"https://brasilapi.com.br/api/fipe/preco/v1/{Uri.EscapeDataString(codigoFipe)}", json => LerPrecoFipeBrasilApi(json, ano),
                cancelamento).ConfigureAwait(false);
        }
    }

    /// <summary>A BrasilAPI devolve todos os anos do código: vale o do ano escolhido (no formato da Parallelum, "2015-1": ano e
    /// combustível — 1 gasolina, 2 álcool, 3 diesel; 32000 é zero km).</summary>
    public static PrecoFipe? LerPrecoFipeBrasilApi(string json, string ano)
    {
        using var documento = JsonDocument.Parse(json);
        if (documento.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var partes = ano.Split('-');
        if (!int.TryParse(partes[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var anoModelo))
        {
            return null;
        }

        var sigla = partes.Length > 1 ? partes[1] switch { "1" => "G", "2" => "A", "3" => "D", _ => string.Empty } : string.Empty;
        var candidatos = documento.RootElement.EnumerateArray()
            .Where(e => e.TryGetProperty("anoModelo", out var a) && a.ValueKind == JsonValueKind.Number && a.GetInt32() == anoModelo).ToList();
        var escolhido = candidatos.FirstOrDefault(e => sigla.Length > 0 && Texto(e, "siglaCombustivel") == sigla);
        if (escolhido.ValueKind == JsonValueKind.Undefined)
        {
            escolhido = candidatos.FirstOrDefault();
        }

        if (escolhido.ValueKind == JsonValueKind.Undefined
            || !decimal.TryParse(Texto(escolhido, "valor").Replace("R$", string.Empty, StringComparison.Ordinal).Trim(), NumberStyles.Number, Cultura, out var valor))
        {
            return null;
        }

        return new PrecoFipe(Texto(escolhido, "codigoFipe"), Texto(escolhido, "marca"), Texto(escolhido, "modelo"), anoModelo, Texto(escolhido, "combustivel"),
            valor, Texto(escolhido, "mesReferencia"));
    }

    public async Task<PrecoFipe?> PrecoFipeModeloAsync(TipoVeiculoFipe tipo, string marca, string modelo, string ano, CancellationToken cancelamento) =>
        await Obter($"{Fipe(tipo)}/brands/{Uri.EscapeDataString(marca)}/models/{Uri.EscapeDataString(modelo)}/years/{Uri.EscapeDataString(ano)}", LerPrecoFipe,
            cancelamento).ConfigureAwait(false);

    public async Task<IReadOnlyList<CotacaoCambio>> CambioAsync(IReadOnlyCollection<string> moedas, DateOnly ate, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(moedas);
        var cotacoes = new List<CotacaoCambio>();
        foreach (var moeda in moedas.Select(m => m.ToUpperInvariant()).Distinct())
        {
            // Os últimos 10 dias: em fim de semana e feriado não há boletim, vale o último publicado.
            var url = "https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/CotacaoMoedaPeriodo(moeda=@moeda,dataInicial=@dataInicial,dataFinalCotacao=@dataFinalCotacao)"
                      + $"?@moeda='{Uri.EscapeDataString(moeda)}'&@dataInicial='{ate.AddDays(-10).ToString("MM-dd-yyyy", CultureInfo.InvariantCulture)}'"
                      + $"&@dataFinalCotacao='{ate.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture)}'&$format=json&$select=cotacaoVenda,dataHoraCotacao,tipoBoletim";
            if (await Obter(url, json => LerPtax(moeda, json), cancelamento).ConfigureAwait(false) is { } cotacao)
            {
                cotacoes.Add(cotacao);
            }
        }

        return cotacoes;
    }

    public async Task<IReadOnlyList<Feriado>> FeriadosAsync(int ano, CancellationToken cancelamento) =>
        await Obter($"https://brasilapi.com.br/api/feriados/v1/{ano}", LerFeriados, cancelamento).ConfigureAwait(false) ?? [];

    public static EnderecoCep? LerCep(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object || raiz.TryGetProperty("erro", out _))
        {
            return null;
        }

        return new EnderecoCep(Texto(raiz, "cep"), Texto(raiz, "logradouro"), Texto(raiz, "complemento"), Texto(raiz, "bairro"), Texto(raiz, "localidade"), Texto(raiz, "uf"));
    }

    public static EmpresaCnpj? LerCnpj(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        var razao = Texto(raiz, "razao_social");
        return razao.Length == 0 ? null : new EmpresaCnpj(Texto(raiz, "cnpj"), Titulo(razao), Titulo(Texto(raiz, "nome_fantasia")));
    }

    public static IReadOnlyList<OpcaoFipe> LerOpcoesFipe(string json)
    {
        using var documento = JsonDocument.Parse(json);
        return documento.RootElement.ValueKind != JsonValueKind.Array ? []
            : documento.RootElement.EnumerateArray().Select(e => new OpcaoFipe(Texto(e, "code"), Texto(e, "name"))).Where(o => o.Codigo.Length > 0).ToList();
    }

    public static PrecoFipe? LerPrecoFipe(string json)
    {
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        var preco = Texto(raiz, "price");
        if (preco.Length == 0 || !decimal.TryParse(preco.Replace("R$", string.Empty, StringComparison.Ordinal).Trim(), NumberStyles.Number, Cultura, out var valor))
        {
            return null;
        }

        var ano = raiz.TryGetProperty("modelYear", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetInt32() : 0;
        return new PrecoFipe(Texto(raiz, "codeFipe"), Texto(raiz, "brand"), Texto(raiz, "model"), ano, Texto(raiz, "fuel"), valor, Texto(raiz, "referenceMonth"));
    }

    /// <summary>A última cotação de venda do período (o boletim de fechamento é publicado por último no dia).</summary>
    public static CotacaoCambio? LerPtax(string moeda, string json)
    {
        using var documento = JsonDocument.Parse(json);
        if (!documento.RootElement.TryGetProperty("value", out var valores) || valores.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var ultima = valores.EnumerateArray()
            .Select(v => (Valor: v.TryGetProperty("cotacaoVenda", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDecimal() : 0m,
                Quando: DateTime.TryParse(Texto(v, "dataHoraCotacao"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.MinValue))
            .Where(v => v.Valor > 0).OrderBy(v => v.Quando).LastOrDefault();
        return ultima.Valor > 0 ? new CotacaoCambio(moeda, ultima.Valor, DateOnly.FromDateTime(ultima.Quando)) : null;
    }

    public static IReadOnlyList<Feriado> LerFeriados(string json)
    {
        using var documento = JsonDocument.Parse(json);
        return documento.RootElement.ValueKind != JsonValueKind.Array ? []
            : documento.RootElement.EnumerateArray()
                .Where(e => DateOnly.TryParseExact(Texto(e, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                .Select(e => new Feriado(DateOnly.ParseExact(Texto(e, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture), Texto(e, "name"))).ToList();
    }

    private async Task<T?> Obter<T>(string url, Func<string, T?> ler, CancellationToken cancelamento) where T : class
    {
        using var resposta = await _http.GetAsync(url, cancelamento).ConfigureAwait(false);
        // Não encontrado (CEP, CNPJ ou veículo inexistente) não é falha do serviço.
        if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            return null;
        }

        resposta.EnsureSuccessStatusCode();
        return ler(await resposta.Content.ReadAsStringAsync(cancelamento).ConfigureAwait(false));
    }

    private static string Fipe(TipoVeiculoFipe tipo) => "https://fipe.parallelum.com.br/api/v2/" + tipo switch
    {
        TipoVeiculoFipe.Moto => "motorcycles",
        TipoVeiculoFipe.Caminhao => "trucks",
        _ => "cars"
    };

    private static string Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString()!.Trim() : string.Empty;

    /// <summary>"PETROLEO BRASILEIRO S A PETROBRAS" → "Petroleo Brasileiro S A Petrobras".</summary>
    private static string Titulo(string texto) => texto.Length == 0 ? texto : Cultura.TextInfo.ToTitleCase(texto.ToLower(Cultura));
}
