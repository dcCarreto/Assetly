using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Os cinco status, o único uso de cor com significado (Temas/Tokens.xaml, "Status*"): Ok = em dia,
/// Informativo = previsto/agendado/em manutenção, Aviso = vence em breve, Perigo = vencido, Neutro = arquivado.
/// </summary>
internal enum StatusSemantica
{
    Ok,
    Informativo,
    Aviso,
    Perigo,
    Neutro
}

internal static class EtiquetaApoio
{
    /// <summary>Fundo (a cor a 12%) e cor do selo, do ponto e do texto.</summary>
    internal static (Brush Fundo, Brush Cor) Cores(string classeEtiqueta)
    {
        var recursos = Application.Current.Resources;
        var prefixo = ClassificarEtiqueta(classeEtiqueta) switch
        {
            StatusSemantica.Ok => "StatusEmDia",
            StatusSemantica.Informativo => "StatusInfo",
            StatusSemantica.Aviso => "StatusEmBreve",
            StatusSemantica.Perigo => "StatusVencido",
            _ => "StatusNeutro"
        };
        return ((Brush)recursos[prefixo + "Bg"], (Brush)recursos[prefixo]);
    }

    /// <summary>Arquivado, descartado ou cancelado: a linha inteira fica a 62% (as demais linhas não têm cor).</summary>
    internal static double OpacidadeLinha(string? classeLinha) =>
        classeLinha == "linha-arquivada" ? (double)Application.Current.Resources["OpacidadeArquivado"] : 1;

    private static StatusSemantica ClassificarEtiqueta(string classeEtiqueta) => classeEtiqueta switch
    {
        "etiqueta-ativo" or "etiqueta-ativa" or "etiqueta-disponivel" or "etiqueta-concluida" or "etiqueta-resolvido"
            or "etiqueta-paga" or "etiqueta-em-dia" or "etiqueta-moradia-propria"
            => StatusSemantica.Ok,
        "etiqueta-informativo" or "etiqueta-aberto" or "etiqueta-agendada" or "etiqueta-pendente"
            or "etiqueta-alugado-para-terceiros" or "etiqueta-uso-comercial" or "etiqueta-em-manutencao"
            => StatusSemantica.Informativo,
        "etiqueta-aviso" or "etiqueta-ciente" or "etiqueta-nao-iniciada" or "etiqueta-perto-do-vencimento"
            or "etiqueta-a-vencer" or "etiqueta-atencao" or "etiqueta-em-construcao" or "etiqueta-ausente"
            => StatusSemantica.Aviso,
        "etiqueta-vencida" or "etiqueta-atrasada" or "etiqueta-critico" or "etiqueta-pendencia"
            => StatusSemantica.Perigo,
        // Cancelar ou descartar é uma decisão do usuário, não um problema: cinza, como arquivado.
        _ => StatusSemantica.Neutro
    };

    /// <summary>Selo de status: fundo suave, ponto de 6 px e texto na cor do status.</summary>
    internal static Border CriarEtiqueta(string texto, string classeCss)
    {
        var (fundo, cor) = Cores(classeCss);
        var conteudo = new StackPanel { Orientation = Orientation.Horizontal };
        conteudo.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 6, Height = 6, Fill = cor, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center
        });
        conteudo.Children.Add(new TextBlock
        {
            Text = texto,
            Style = (Style)Application.Current.Resources["BadgeTextoStyle"],
            Foreground = cor
        });
        return new Border
        {
            Style = (Style)Application.Current.Resources["BadgeStyle"],
            Background = fundo,
            Child = conteudo
        };
    }
}
