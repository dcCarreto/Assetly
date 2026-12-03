using System.Globalization;

namespace Assetly.Dominio.Compartilhado;

/// <summary>Valor em reais por extenso, como em recibos ("dois mil e quinhentos reais e trinta centavos").</summary>
public static class ValorPorExtenso
{
    private static readonly string[] Unidades =
        ["", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "quatorze", "quinze",
         "dezesseis", "dezessete", "dezoito", "dezenove"];

    private static readonly string[] Dezenas = ["", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa"];

    private static readonly string[] Centenas =
        ["", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos"];

    public static string Reais(decimal valor)
    {
        if (valor < 0 || valor >= 1_000_000_000_000m)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), "valor fora do intervalo do recibo.");
        }

        var arredondado = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        var inteiro = (long)Math.Truncate(arredondado);
        var centavos = (int)((arredondado - inteiro) * 100);
        if (inteiro == 0 && centavos == 0)
        {
            return "zero real";
        }

        var partes = new List<string>();
        if (inteiro > 0)
        {
            // "de reais" quando o número termina em milhão/bilhão redondo: "um milhão de reais".
            var redondo = inteiro % 1_000_000 == 0;
            partes.Add($"{Inteiro(inteiro)}{(redondo ? " de" : string.Empty)} {(inteiro == 1 ? "real" : "reais")}");
        }

        if (centavos > 0)
        {
            partes.Add($"{Inteiro(centavos)} {(centavos == 1 ? "centavo" : "centavos")}");
        }

        return string.Join(" e ", partes);
    }

    /// <summary>Número inteiro por extenso ("mil duzentos e trinta e quatro").</summary>
    public static string Inteiro(long numero)
    {
        if (numero == 0)
        {
            return "zero";
        }

        var grupos = new List<(int Valor, string Singular, string Plural)>
        {
            ((int)(numero / 1_000_000_000 % 1000), "bilhão", "bilhões"),
            ((int)(numero / 1_000_000 % 1000), "milhão", "milhões"),
            ((int)(numero / 1000 % 1000), "mil", "mil"),
            ((int)(numero % 1000), string.Empty, string.Empty)
        };
        var textos = new List<(string Texto, int Valor)>();
        foreach (var (valor, singular, plural) in grupos)
        {
            if (valor == 0)
            {
                continue;
            }

            var texto = singular == "mil" && valor == 1 ? "mil" : Centena(valor);
            if (singular.Length > 0 && singular != "mil")
            {
                texto += " " + (valor == 1 ? singular : plural);
            }
            else if (singular == "mil" && valor > 1)
            {
                texto += " mil";
            }

            textos.Add((texto, valor));
        }

        // O "e" entre grupos só aparece antes do último quando ele é menor que cem ou uma centena redonda: "mil e duzentos",
        // "mil duzentos e trinta".
        var resultado = textos[0].Texto;
        for (var i = 1; i < textos.Count; i++)
        {
            var ultimo = i == textos.Count - 1;
            var (texto, valor) = textos[i];
            resultado += ultimo && (valor < 100 || valor % 100 == 0) ? " e " + texto : (ultimo ? " " : ", ") + texto;
        }

        return resultado;
    }

    private static string Centena(int valor)
    {
        if (valor == 100)
        {
            return "cem";
        }

        var partes = new List<string>();
        if (valor >= 100)
        {
            partes.Add(Centenas[valor / 100]);
        }

        var resto = valor % 100;
        if (resto >= 20)
        {
            partes.Add(Dezenas[resto / 10]);
            if (resto % 10 > 0)
            {
                partes.Add(Unidades[resto % 10]);
            }
        }
        else if (resto > 0)
        {
            partes.Add(Unidades[resto]);
        }

        return string.Join(" e ", partes);
    }

    public static string Formatar(decimal valor) => valor.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}
