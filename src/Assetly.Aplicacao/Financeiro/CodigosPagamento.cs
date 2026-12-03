using System.Globalization;
using System.Text;

namespace Assetly.Aplicacao.Financeiro;

public enum TipoBoleto
{
    /// <summary>Boleto de cobrança bancária (47 números na linha digitável).</summary>
    Bancario,

    /// <summary>Conta de consumo, tributo ou convênio (48 números, começa com 8).</summary>
    Arrecadacao
}

/// <summary>O que um boleto diz: valor e vencimento (quando o código os traz) e o banco.</summary>
public sealed record DadosBoleto(TipoBoleto Tipo, string CodigoBarras, string LinhaDigitavel, decimal? Valor, DateOnly? Vencimento, string Emissor);

/// <summary>Um Pix "copia e cola" (BR Code do Banco Central): quem recebe, a chave e o valor (quando é fixo).</summary>
public sealed record DadosPix(string Recebedor, string Cidade, string? Chave, decimal? Valor, string? Descricao, string? Identificador, bool Dinamico);

/// <summary>
/// Leitura local (sem internet) do código de um boleto ou de um Pix, para lançar a conta a pagar sem digitar: o boleto pela
/// linha digitável ou pelo código de barras (44 números), com os dígitos verificadores conferidos; o Pix pelo texto
/// "copia e cola", com o CRC conferido.
/// </summary>
public static class CodigosPagamento
{
    /// <summary>Data-base do fator de vencimento: fator 1000 = 03/07/2000. Em 22/02/2025 o fator chegou a 9999 e recomeçou em
    /// 1000 (Febraban): o mesmo fator vale para dois ciclos, e vale o mais perto de hoje.</summary>
    private static readonly DateOnly BaseVencimento = new(1997, 10, 7);
    private static readonly DateOnly BaseVencimentoNovoCiclo = new DateOnly(2025, 2, 22).AddDays(-1000);

    private static readonly Dictionary<string, string> Bancos = new()
    {
        ["001"] = "Banco do Brasil", ["033"] = "Santander", ["041"] = "Banrisul", ["070"] = "BRB", ["077"] = "Inter", ["104"] = "Caixa",
        ["208"] = "BTG Pactual", ["212"] = "Banco Original", ["237"] = "Bradesco", ["260"] = "Nubank", ["290"] = "PagBank", ["323"] = "Mercado Pago",
        ["336"] = "C6 Bank", ["341"] = "Itaú", ["380"] = "PicPay", ["422"] = "Safra", ["623"] = "Pan", ["655"] = "Votorantim", ["748"] = "Sicredi",
        ["756"] = "Sicoob"
    };

    private static readonly Dictionary<char, string> Segmentos = new()
    {
        ['1'] = "Prefeitura", ['2'] = "Saneamento", ['3'] = "Energia elétrica e gás", ['4'] = "Telecomunicações", ['5'] = "Órgão governamental",
        ['6'] = "Empresa ou órgão (CNPJ)", ['7'] = "Multa de trânsito", ['9'] = "Uso exclusivo do banco"
    };

    /// <summary>Só os números do texto colado; espaços, pontos e traços da linha digitável são ignorados.</summary>
    public static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>Reconhece boleto ou Pix no texto colado (ou lido de uma foto). Nulo = não é nenhum dos dois.</summary>
    public static object? Reconhecer(string? texto, DateOnly hoje)
    {
        var limpo = (texto ?? string.Empty).Trim();
        if (limpo.StartsWith("000201", StringComparison.Ordinal))
        {
            return LerPix(limpo);
        }

        var digitos = Digitos(limpo);
        return digitos.Length is 44 or 47 or 48 ? LerBoleto(digitos, hoje) : null;
    }

    public static DadosBoleto LerBoleto(string codigo, DateOnly hoje)
    {
        var digitos = Digitos(codigo);
        if (digitos.Length == 48 || digitos.Length == 44 && digitos[0] == '8')
        {
            return Arrecadacao(digitos);
        }

        string barras;
        if (digitos.Length == 47)
        {
            // Campos 1 a 3 têm dígito próprio (módulo 10); o código de barras é montado de volta a partir deles.
            foreach (var (inicio, tamanho) in new[] { (0, 9), (10, 10), (21, 10) })
            {
                if (Modulo10(digitos.Substring(inicio, tamanho)) != digitos[inicio + tamanho] - '0')
                {
                    throw new ArgumentException("a linha digitável tem um número errado (confira o que foi digitado).");
                }
            }

            barras = digitos[..4] + digitos[32] + digitos[33..47] + digitos[4..9] + digitos[10..20] + digitos[21..31];
        }
        else if (digitos.Length == 44)
        {
            barras = digitos;
        }
        else
        {
            throw new ArgumentException("um boleto tem 47 números na linha digitável (48 nas contas de consumo) ou 44 no código de barras.");
        }

        if (Modulo11Bancario(barras[..4] + barras[5..]) != barras[4] - '0')
        {
            throw new ArgumentException("o código do boleto não confere (dígito verificador). Confira o que foi digitado ou lido.");
        }

        var fator = int.Parse(barras[5..9], CultureInfo.InvariantCulture);
        var valor = decimal.Parse(barras[9..19], CultureInfo.InvariantCulture) / 100m;
        var linha = digitos.Length == 47 ? digitos : LinhaDigitavelBancaria(barras);
        return new DadosBoleto(TipoBoleto.Bancario, barras, linha, valor > 0 ? valor : null, Vencimento(fator, hoje),
            Bancos.GetValueOrDefault(barras[..3], $"banco {barras[..3]}"));
    }

    /// <summary>Data do fator de vencimento, no ciclo mais perto de hoje (fator 0 = sem vencimento).</summary>
    public static DateOnly? Vencimento(int fator, DateOnly hoje)
    {
        if (fator < 1000)
        {
            return null;
        }

        var antigo = BaseVencimento.AddDays(fator);
        var novo = BaseVencimentoNovoCiclo.AddDays(fator);
        return Math.Abs(novo.DayNumber - hoje.DayNumber) <= Math.Abs(antigo.DayNumber - hoje.DayNumber) ? novo : antigo;
    }

    private static DadosBoleto Arrecadacao(string digitos)
    {
        if (digitos[0] != '8')
        {
            throw new ArgumentException("contas de consumo e tributos começam com 8.");
        }

        var moduloDez = digitos[2] is '6' or '7';
        string barras;
        if (digitos.Length == 48)
        {
            var blocos = Enumerable.Range(0, 4).Select(i => digitos.Substring(i * 12, 12)).ToList();
            foreach (var bloco in blocos)
            {
                var esperado = moduloDez ? Modulo10(bloco[..11]) : Modulo11Arrecadacao(bloco[..11]);
                if (esperado != bloco[11] - '0')
                {
                    throw new ArgumentException("a linha digitável da conta tem um número errado (confira o que foi digitado).");
                }
            }

            barras = string.Concat(blocos.Select(b => b[..11]));
        }
        else
        {
            barras = digitos;
        }

        var geral = moduloDez ? Modulo10(barras[..3] + barras[4..]) : Modulo11Arrecadacao(barras[..3] + barras[4..]);
        if (geral != barras[3] - '0')
        {
            throw new ArgumentException("o código da conta não confere (dígito verificador). Confira o que foi digitado ou lido.");
        }

        // O valor é efetivo (em reais) quando o 3º número é 6 ou 8; 7 e 9 são "valor de referência" (índice), que não vale como reais.
        var valor = digitos[2] is '6' or '8' ? decimal.Parse(barras[4..15], CultureInfo.InvariantCulture) / 100m : 0m;
        var linha = digitos.Length == 48 ? digitos
            : string.Concat(Enumerable.Range(0, 4).Select(i => barras.Substring(i * 11, 11)).Select(b => b + (moduloDez ? Modulo10(b) : Modulo11Arrecadacao(b))));
        return new DadosBoleto(TipoBoleto.Arrecadacao, barras, linha, valor > 0 ? valor : null, null,
            Segmentos.GetValueOrDefault(barras[1], "conta de consumo ou tributo"));
    }

    private static string LinhaDigitavelBancaria(string barras)
    {
        var livre = barras[19..];
        var campo1 = barras[..4] + livre[..5];
        var campo2 = livre[5..15];
        var campo3 = livre[15..25];
        return $"{campo1}{Modulo10(campo1)}{campo2}{Modulo10(campo2)}{campo3}{Modulo10(campo3)}{barras[4]}{barras[5..19]}";
    }

    public static string FormatarLinha(DadosBoleto boleto) => boleto.Tipo == TipoBoleto.Bancario && boleto.LinhaDigitavel.Length == 47
        ? $"{boleto.LinhaDigitavel[..5]}.{boleto.LinhaDigitavel[5..10]} {boleto.LinhaDigitavel[10..15]}.{boleto.LinhaDigitavel[15..21]} " +
          $"{boleto.LinhaDigitavel[21..26]}.{boleto.LinhaDigitavel[26..32]} {boleto.LinhaDigitavel[32]} {boleto.LinhaDigitavel[33..]}"
        : string.Join(' ', Enumerable.Range(0, boleto.LinhaDigitavel.Length / 12).Select(i => boleto.LinhaDigitavel.Substring(i * 12, 12)));

    internal static int Modulo10(string numeros)
    {
        var soma = 0;
        var peso = 2;
        for (var i = numeros.Length - 1; i >= 0; i--)
        {
            var produto = (numeros[i] - '0') * peso;
            soma += produto / 10 + produto % 10;
            peso = peso == 2 ? 1 : 2;
        }

        return (10 - soma % 10) % 10;
    }

    private static int SomaModulo11(string numeros)
    {
        var soma = 0;
        var peso = 2;
        for (var i = numeros.Length - 1; i >= 0; i--)
        {
            soma += (numeros[i] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        return soma;
    }

    /// <summary>Dígito geral do boleto bancário: 0, 10 e 11 viram 1.</summary>
    internal static int Modulo11Bancario(string numeros)
    {
        var digito = 11 - SomaModulo11(numeros) % 11;
        return digito is 0 or 10 or 11 ? 1 : digito;
    }

    /// <summary>Dígito das contas de consumo em módulo 11: resto 0 ou 1 vira 0.</summary>
    internal static int Modulo11Arrecadacao(string numeros)
    {
        var resto = SomaModulo11(numeros) % 11;
        return resto is 0 or 1 ? 0 : 11 - resto;
    }

    // ------------------------------------------------------------------------------------------------ Pix

    public static DadosPix LerPix(string texto)
    {
        var codigo = texto.Trim();
        if (codigo.Length < 12 || !codigo.StartsWith("000201", StringComparison.Ordinal))
        {
            throw new ArgumentException("não é um Pix copia e cola (deve começar com 000201).");
        }

        var crcInformado = codigo[^4..];
        var crcCalculado = Crc16(codigo[..^4]).ToString("X4", CultureInfo.InvariantCulture);
        if (!string.Equals(crcInformado, crcCalculado, StringComparison.OrdinalIgnoreCase) || codigo[^8..^4] != "6304")
        {
            throw new ArgumentException("o Pix copia e cola está incompleto ou foi alterado (o código de conferência não bate).");
        }

        var campos = LerCampos(codigo[..^8]);
        var conta = campos.TryGetValue("26", out var contaTexto) ? LerCampos(contaTexto) : [];
        if (!conta.TryGetValue("00", out var gui) || !gui.Equals("br.gov.bcb.pix", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("o código não é um Pix (BR Code de outro tipo).");
        }

        var adicional = campos.TryGetValue("62", out var adicionalTexto) ? LerCampos(adicionalTexto) : [];
        decimal? valor = campos.TryGetValue("54", out var valorTexto) && decimal.TryParse(valorTexto, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
            ? v : null;
        var txid = adicional.GetValueOrDefault("05");
        return new DadosPix(campos.GetValueOrDefault("59", string.Empty), campos.GetValueOrDefault("60", string.Empty), conta.GetValueOrDefault("01"),
            valor, conta.GetValueOrDefault("02"), txid is null or "***" ? null : txid, conta.ContainsKey("25"));
    }

    /// <summary>Campos do formato EMV: 2 números de identificação, 2 de tamanho e o valor.</summary>
    private static Dictionary<string, string> LerCampos(string texto)
    {
        var campos = new Dictionary<string, string>();
        var posicao = 0;
        while (posicao + 4 <= texto.Length)
        {
            var id = texto.Substring(posicao, 2);
            if (!int.TryParse(texto.AsSpan(posicao + 2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var tamanho) || posicao + 4 + tamanho > texto.Length)
            {
                throw new ArgumentException("o Pix copia e cola está mal formado.");
            }

            campos[id] = texto.Substring(posicao + 4, tamanho);
            posicao += 4 + tamanho;
        }

        return campos;
    }

    /// <summary>CRC16-CCITT (polinômio 0x1021, início 0xFFFF), como o Banco Central define para o BR Code.</summary>
    internal static ushort Crc16(string texto)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(texto))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc;
    }
}
