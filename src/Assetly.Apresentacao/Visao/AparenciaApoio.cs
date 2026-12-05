using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Assetly.Dominio.Preferencias;

namespace Assetly.Apresentacao.Visao;

/// <summary>Aplica cor de destaque/densidade em runtime. Boa parte do app (chrome da janela,
/// menu lateral, cabeçalhos construídos em C#) lê `Application.Current.Resources[...]` uma única vez
/// na construção — trocar só as entradas do dicionário não bastaria para reflear tudo, então quem
/// chama <see cref="Aplicar"/> depois de um lançamento inicial também precisa reconstruir a árvore
/// visual (ver App.xaml.cs, ReconstruirAparencia). AccentPrimary/AccentPrimaryHalo/SidebarIconSelected/
/// InputFocusBorder/FocusHalo resolvem sua Color via StaticResource dentro de Cores.xaml — por isso a
/// cor de destaque é aplicada sobrescrevendo os objetos de brush/effect diretamente, não a Color de
/// origem, que já foi capturada e não reagiria à mudança.</summary>
internal static class AparenciaApoio
{
    internal static void Aplicar(ConfiguracaoPreferencias preferencias)
    {
        AplicarCorDestaque(preferencias.CorDestaque);
        AplicarDensidade(preferencias.DensidadeTabela);
    }

    internal static void AplicarCorDestaque(CorDestaque corDestaque)
    {
        var paleta = ObterPaletaAccent(corDestaque);
        var recursos = Application.Current.Resources;
        recursos["AccentPrimary"] = new SolidColorBrush(paleta.Principal);
        recursos["AccentPrimaryHalo"] = new SolidColorBrush(Color.FromArgb(0x2E, paleta.Principal.R, paleta.Principal.G, paleta.Principal.B));
        recursos["AccentSoft"] = new SolidColorBrush(Color.FromArgb(0x1A, paleta.Principal.R, paleta.Principal.G, paleta.Principal.B));
        recursos["SidebarIconSelected"] = new SolidColorBrush(paleta.Principal);
        recursos["InputFocusBorder"] = new SolidColorBrush(paleta.Principal);
        recursos["FocusHalo"] = new DropShadowEffect { Color = paleta.Principal, Opacity = 0.18, BlurRadius = 6, ShadowDepth = 0 };
        recursos["ButtonPrimaryText"] = new SolidColorBrush(paleta.TextoBotao);
        recursos["PrimaryButtonGradient"] = Gradiente(paleta.Normal);
        recursos["PrimaryButtonHoverGradient"] = Gradiente(paleta.Hover);
        recursos["PrimaryButtonPressedGradient"] = Gradiente(paleta.Pressionado);
    }

    internal static void AplicarDensidade(DensidadeTabela densidadeTabela)
    {
        var recursos = Application.Current.Resources;
        recursos["TabelaAlturaLinha"] = densidadeTabela == DensidadeTabela.Compacta ? 30d : 38d;
        recursos["TabelaPaddingCelula"] = densidadeTabela == DensidadeTabela.Compacta ? new Thickness(9, 0, 9, 0) : new Thickness(12, 0, 12, 0);
    }

    /// <summary>Gradiente vertical (claro em cima) — o mesmo sentido de luz da logo.</summary>
    private static LinearGradientBrush Gradiente((string Topo, string Base) cores) =>
        new(Cor(cores.Topo), Cor(cores.Base), new Point(0, 0), new Point(0, 1));

    /// <summary>Ciano é o teal da logo (padrão). Os outros presets usam matizes distintos das cores de status
    /// (verde-lima, âmbar-laranja) para não confundir "botão de ação" com "selo de status" na mesma tela.</summary>
    private static PaletaAccent ObterPaletaAccent(CorDestaque corDestaque) => corDestaque switch
    {
        CorDestaque.Violeta => new(Cor("#A78BFA"), Cor("#1E0B4B"), ("#B9A2FB", "#9A7AF7"), ("#CDBDFD", "#B09AFA"), ("#8B6CF0", "#7656E6")),
        CorDestaque.Verde => new(Cor("#A3E635"), Cor("#1A2E05"), ("#B5EC55", "#98DB2C"), ("#C9F27F", "#AEE64A"), ("#84CC16", "#71B111")),
        CorDestaque.Ambar => new(Cor("#FB923C"), Cor("#3A1204"), ("#FCA15A", "#F98A2E"), ("#FDBA74", "#FB9C4C"), ("#EA7A1E", "#D96A12")),
        _ => new(Cor("#5CE0C6"), Cor("#04221D"), ("#5CE0C6", "#5CE0C6"), ("#90EDCD", "#90EDCD"), ("#5CE0C6", "#5CE0C6")) // Teal, OnTeal e TealHover de Tokens.xaml
    };

    private static Color Cor(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    private sealed record PaletaAccent(Color Principal, Color TextoBotao, (string, string) Normal, (string, string) Hover, (string, string) Pressionado);
}
