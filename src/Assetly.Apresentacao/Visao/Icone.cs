using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Assetly.Apresentacao.Visao;

/// <summary>Ícone Lucide de Temas/Icones.xaml (chave "icon-" + nome Lucide). Só traço, de 1,5 px em qualquer tamanho:
/// a escala vai na geometria, não no traço. 16 px em listas, 18 na barra lateral, 22 em fichas; cor Text2 por padrão.</summary>
internal static class Icone
{
    internal static Path Criar(string nome, double tamanho = 16, Brush? cor = null)
    {
        var geometria = (Geometry)Application.Current.Resources["icon-" + nome];
        var escalada = new GeometryGroup { Children = { geometria }, Transform = new ScaleTransform(tamanho / 24, tamanho / 24) };
        escalada.Freeze();
        return new Path
        {
            Data = escalada,
            Width = tamanho,
            Height = tamanho,
            Stroke = cor ?? (Brush)Application.Current.Resources["Text2"],
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center
        };
    }
}
