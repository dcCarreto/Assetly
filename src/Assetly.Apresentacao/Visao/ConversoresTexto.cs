using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace Assetly.Apresentacao.Visao;

/// <summary>Cabeçalho de coluna numérica alinhado à direita, sobre os números; os demais à esquerda.</summary>
internal sealed class AlinhamentoCabecalhoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is System.Windows.Controls.DataGridColumn coluna && TabelaApoio.ColunasNumericas.TryGetValue(coluna, out _)
            ? System.Windows.HorizontalAlignment.Right
            : System.Windows.HorizontalAlignment.Left;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Extrai só o nome do arquivo de um caminho completo — usado na coluna "Arquivo local",
/// que mostra o nome e deixa o caminho completo só no ToolTip (caminhos longos ficavam ilegíveis truncados no meio).</summary>
internal sealed class NomeArquivoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string caminho ? Path.GetFileName(caminho) : string.Empty;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Esconde o elemento quando o texto ligado é vazio (selo de status só nas exceções).</summary>
internal sealed class VisivelSeTemTextoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
