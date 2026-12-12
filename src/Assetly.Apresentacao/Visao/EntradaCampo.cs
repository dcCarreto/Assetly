using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Assetly.Apresentacao.Visao;

/// <summary>O que um campo de texto aceita. Texto é livre; os demais só deixam digitar ou colar os caracteres do formato
/// e, ao sair do campo, mostram o valor como ele foi entendido (ex.: "1234,5" vira "1.234,50") ou avisam embaixo que não confere.</summary>
internal enum Entrada
{
    Texto,
    Dinheiro,
    DinheiroComSinal,
    Numero,
    Inteiro,
    Ano,
    Dia,
    CpfCnpj,
    Cep,
    Uf,
    Placa,
    Chassi,
    Renavam,
    ChaveNfe,
    Codigo,
    CodigoFipe
}

internal static partial class EntradaCampo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly HashSet<string> Ufs =
    [
        "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA", "PB",
        "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO"
    ];

    /// <summary>Aceita: caracteres permitidos. Formatar: o texto como foi entendido, ou null se não confere.</summary>
    private sealed record Regra(Func<char, bool> Aceita, int Maximo, Func<string, string?> Formatar, string Erro, bool Maiusculas = false,
        Func<string, string?>? ErroDoTexto = null);

    private static readonly Dictionary<Entrada, Regra> Regras = new()
    {
        // O "-" passa na digitação para o campo acusar o erro: barrado em silêncio, "-50" virava 50.
        [Entrada.Dinheiro] = new(c => char.IsAsciiDigit(c) || c is ',' or '.' or '-', 19, t => LerNumero(t, negativo: false) is { } v ? DialogoApoio.TextoValor(v) : null,
            "valor inválido. Exemplos: 1234,56 · 1.234,56", ErroDoTexto: t => t.Contains('-') ? "o valor não pode ser negativo" : CentavosSemVirgula(t)),
        [Entrada.DinheiroComSinal] = new(c => char.IsAsciiDigit(c) || c is ',' or '.' or '-', 19, t => LerNumero(t, negativo: true) is { } v ? DialogoApoio.TextoValor(v) : null,
            "valor inválido. Exemplos: 1234,56 · -350,00", ErroDoTexto: CentavosSemVirgula),
        [Entrada.Numero] = new(c => char.IsAsciiDigit(c) || c is ',' or '.', 18, t => LerNumero(t, negativo: false) is { } v ? v.ToString("#,##0.########", PtBr) : null,
            "número inválido. Use vírgula para os decimais (ex.: 40,5)"),
        [Entrada.Inteiro] = new(c => char.IsAsciiDigit(c) || c == '.', 11, t => long.TryParse(t.Replace(".", string.Empty), out var v) ? v.ToString("#,##0", PtBr) : null,
            "use só números inteiros"),
        [Entrada.Ano] = new(char.IsAsciiDigit, 4, t => int.TryParse(t, out var v) && v is >= 1900 and <= 2100 ? t : null, "ano com 4 dígitos (ex.: 2024)"),
        [Entrada.Dia] = new(char.IsAsciiDigit, 2, t => int.TryParse(t, out var v) && v is >= 1 and <= 31 ? v.ToString(CultureInfo.InvariantCulture) : null, "dia de 1 a 31"),
        [Entrada.CpfCnpj] = new(c => char.IsAsciiDigit(c) || c is '.' or '/' or '-', 18, CpfOuCnpj, "CPF ou CNPJ não confere (confira os números)"),
        [Entrada.Cep] = new(c => char.IsAsciiDigit(c) || c == '-', 9, t => Digitos(t) is { Length: 8 } d ? $"{d[..5]}-{d[5..]}" : null, "CEP tem 8 dígitos (00000-000)"),
        [Entrada.Uf] = new(char.IsAsciiLetter, 2, t => Ufs.Contains(t.ToUpperInvariant()) ? t.ToUpperInvariant() : null, "sigla de estado inválida (ex.: SP, RJ, MG)", Maiusculas: true),
        [Entrada.Placa] = new(c => char.IsAsciiLetterOrDigit(c) || c == '-', 8, Placa, "placa no padrão ABC-1234 ou Mercosul ABC1D23", Maiusculas: true),
        // O chassi não usa I, O e Q (confundem com 1 e 0): o campo avisa já na digitação, não só ao salvar.
        [Entrada.Chassi] = new(char.IsAsciiLetterOrDigit, 17, t => t.Length == 17 && !TemIoq(t) ? t.ToUpperInvariant() : null, "o chassi tem 17 letras e números",
            Maiusculas: true, ErroDoTexto: t => TemIoq(t) ? "o chassi não tem as letras I, O e Q: confira se não são 1 ou 0" : null),
        [Entrada.Renavam] = new(char.IsAsciiDigit, 11, t => t.Length is >= 9 and <= 11 ? t : null, "o RENAVAM tem de 9 a 11 dígitos"),
        [Entrada.ChaveNfe] = new(c => char.IsAsciiDigit(c) || c == ' ', 54, t => Dominio.Documento.ChaveAcessoNfe.TentarCriar(t)?.Formatada, "a chave da nota tem 44 dígitos e não conferiu"),
        [Entrada.Codigo] = new(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-', 12, t => t.ToUpperInvariant(), string.Empty, Maiusculas: true),
        [Entrada.CodigoFipe] = new(c => char.IsAsciiDigit(c) || c == '-', 8, t => Digitos(t) is { Length: 7 } d ? $"{d[..6]}-{d[6..]}" : null, "código FIPE no formato 000000-0")
    };

    /// <summary>A linha de ajuda embaixo de cada campo (ver DialogoApoio.AdicionarCampo): mostra a dica e, quando o valor não confere, o motivo.</summary>
    private static readonly ConditionalWeakTable<TextBox, TextBlock> Ajudas = new();

    internal static void Aplicar(TextBox campo, Entrada entrada)
    {
        if (!Regras.TryGetValue(entrada, out var regra))
        {
            return;
        }

        campo.MaxLength = regra.Maximo;
        if (regra.Maiusculas)
        {
            campo.CharacterCasing = CharacterCasing.Upper;
        }

        campo.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(regra.Aceita);
        // Espaço não passa pelo PreviewTextInput da caixa de texto.
        campo.PreviewKeyDown += (_, e) => e.Handled |= e.Key == Key.Space && !regra.Aceita(' ');
        DataObject.AddPastingHandler(campo, (_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string colado)
            {
                e.CancelCommand();
                return;
            }

            // "R$ 1.234,56", "123.456.789-09 " e afins: fica só o que o campo aceita. Num valor, letras ("12o,5O") não somem:
            // o texto entra como veio e o campo acusa o erro.
            if (entrada is Entrada.Dinheiro or Entrada.DinheiroComSinal or Entrada.Numero
                && colado.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Any(char.IsLetter))
            {
                e.CancelCommand();
                campo.SelectedText = colado.Trim();
                Conferir(campo, regra);
                return;
            }

            var limpo = new string(colado.Trim().Where(regra.Aceita).ToArray());
            if (limpo == colado)
            {
                return;
            }

            e.CancelCommand();
            var espaco = regra.Maximo - (campo.Text.Length - campo.SelectionLength);
            campo.SelectedText = limpo[..Math.Min(limpo.Length, Math.Max(0, espaco))];
            campo.CaretIndex = campo.SelectionStart + campo.SelectionLength;
        });
        campo.LostFocus += (_, _) => Conferir(campo, regra);
    }

    /// <summary>Valor que não confere: o estilo do campo (Temas/Tema.xaml) pinta a borda de vermelho.</summary>
    internal static readonly DependencyProperty ComErroProperty =
        DependencyProperty.RegisterAttached("ComErro", typeof(bool), typeof(EntradaCampo), new FrameworkPropertyMetadata(false));

    internal static bool GetComErro(DependencyObject campo) => (bool)campo.GetValue(ComErroProperty);

    internal static void SetComErro(DependencyObject campo, bool valor) => campo.SetValue(ComErroProperty, valor);

    /// <summary>Guarda a linha de ajuda do campo para os avisos de valor que não confere.</summary>
    internal static void RegistrarAjuda(TextBox campo, TextBlock ajuda) => Ajudas.AddOrUpdate(campo, ajuda);

    private static void Conferir(TextBox campo, Regra regra)
    {
        var texto = campo.Text.Trim();
        var formatado = texto.Length == 0 ? string.Empty : regra.Formatar(texto);
        if (formatado is not null && formatado != campo.Text)
        {
            campo.Text = formatado;
        }

        var errado = formatado is null;
        var erro = errado ? regra.ErroDoTexto?.Invoke(texto) ?? regra.Erro : string.Empty;
        SetComErro(campo, errado);

        if (Ajudas.TryGetValue(campo, out var ajuda))
        {
            ajuda.Tag ??= ajuda.Text; // a dica original, para voltar quando o valor for corrigido
            ajuda.Inlines.Clear();
            if (errado)
            {
                var icone = Icone.Criar("circle-alert", 13, (System.Windows.Media.Brush)Application.Current.Resources["StatusVencidoText"]);
                icone.Margin = new Thickness(0, 0, 6, -2);
                ajuda.Inlines.Add(new System.Windows.Documents.InlineUIContainer(icone));
                ajuda.Inlines.Add(char.ToUpper(erro[0], PtBr) + erro[1..]);
            }
            else
            {
                ajuda.Text = (string)ajuda.Tag;
            }

            ajuda.SetResourceReference(TextBlock.ForegroundProperty, errado ? "StatusVencidoText" : "Text2");
            ajuda.Visibility = errado || !string.IsNullOrEmpty((string)ajuda.Tag) ? Visibility.Visible : Visibility.Collapsed;
        }

        System.Windows.Automation.AutomationProperties.SetHelpText(campo, erro);
    }

    private static bool TemIoq(string chassi) => chassi.ToUpperInvariant().Any(c => c is 'I' or 'O' or 'Q');

    private static decimal? LerNumero(string texto, bool negativo)
    {
        try
        {
            var valor = Aplicacao.Dados.ValorMonetario.InterpretarOpcional(texto);
            return valor < 0 && !negativo ? null : valor;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>"4.100.00": o último separador com 2 dígitos depois é dos centavos; o aviso já diz como escrever.</summary>
    internal static string? CentavosSemVirgula(string texto)
    {
        var separador = texto.LastIndexOfAny([',', '.']);
        if (separador < 0 || texto.Length - separador - 1 != 2
            || !decimal.TryParse($"{Digitos(texto[..separador])}.{texto[(separador + 1)..]}", NumberStyles.Number, CultureInfo.InvariantCulture, out var valor))
        {
            return null;
        }

        return $"use vírgula nos centavos: {(texto.TrimStart().StartsWith('-') ? "-" : string.Empty)}{DialogoApoio.TextoValor(valor)}";
    }

    private static string Digitos(string texto) => new(texto.Where(char.IsAsciiDigit).ToArray());

    private static string? CpfOuCnpj(string texto)
    {
        try
        {
            return Dominio.Compartilhado.CpfCnpj.Formatar(Dominio.Compartilhado.CpfCnpj.Normalizar(texto, "CPF/CNPJ"));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? Placa(string texto)
    {
        var placa = texto.ToUpperInvariant().Replace("-", string.Empty);
        if (!RegexPlaca().IsMatch(placa))
        {
            return null;
        }

        // Padrão antigo (só números no fim) com hífen; Mercosul sem.
        return placa[3..].All(char.IsAsciiDigit) ? $"{placa[..3]}-{placa[3..]}" : placa;
    }

    [GeneratedRegex("^[A-Z]{3}[0-9][A-Z0-9][0-9]{2}$")]
    private static partial Regex RegexPlaca();

    /// <summary>Digitação de data no seletor: só números e "/", com as barras entrando sozinhas (dd/mm/aaaa).</summary>
    /// <summary>Texto digitado que não é uma data (31/02/2026): o DatePicker voltaria em silêncio para a data anterior.</summary>
    private static readonly ConditionalWeakTable<DatePicker, string> DatasInvalidas = new();

    internal static string? DataInvalida(DatePicker seletor) => DatasInvalidas.TryGetValue(seletor, out var texto) ? texto : null;

    internal static void AplicarData(DatePicker seletor)
    {
        seletor.DateValidationError += (_, e) =>
        {
            DatasInvalidas.AddOrUpdate(seletor, e.Text);
            SetComErro(seletor, true);
        };
        void Corrigindo()
        {
            DatasInvalidas.Remove(seletor);
            SetComErro(seletor, false);
        }

        seletor.SelectedDateChanged += (_, _) => Corrigindo();
        seletor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Back or Key.Delete)
            {
                Corrigindo();
            }
        };
        seletor.PreviewTextInput += (_, e) =>
        {
            Corrigindo();
            if (e.OriginalSource is not TextBox caixa)
            {
                return;
            }

            if (!e.Text.All(c => char.IsAsciiDigit(c) || c == '/') || caixa.Text.Length - caixa.SelectionLength >= 10)
            {
                e.Handled = true;
                return;
            }

            if (char.IsAsciiDigit(e.Text[0]) && caixa.SelectionLength == 0 && caixa.CaretIndex == caixa.Text.Length && caixa.Text.Length is 2 or 5)
            {
                caixa.AppendText("/");
                caixa.CaretIndex = caixa.Text.Length;
            }
        };
        seletor.PreviewKeyDown += (_, e) => e.Handled |= e.Key == Key.Space;
    }
}
