using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Converte a classe do selo (ex.: "etiqueta-vencida") no fundo suave ou, com ConverterParameter "Texto",
/// na cor do status (texto e ponto). Usado pela coluna de selo da tabela (TabelaApoio.ColunaEtiqueta).
/// </summary>
internal sealed class ConversorStatusPincel : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var (fundo, cor) = EtiquetaApoio.Cores((string?)value ?? string.Empty);
        return parameter as string == "Texto" ? cor : fundo;
    }

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
