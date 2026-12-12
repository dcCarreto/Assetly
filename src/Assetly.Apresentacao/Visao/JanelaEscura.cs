using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Shell = System.Windows.Shell;

namespace Assetly.Apresentacao.Visao;

internal static class JanelaEscura
{
    private const double AlturaBarraTitulo = 38;
    private const double AlturaBarraDialogo = 48;

    /// <summary>
    /// Alterna o scrim (esmaecimento) da janela principal enquanto um dialogo modal esta aberto.
    /// Definido pela tela principal em sua construcao; PrepararDialogo o aciona automaticamente
    /// em todo dialogo (contador interno em TelaPrincipal cobre dialogos aninhados).
    /// </summary>
    internal static Action<bool>? AlternarScrim;

    internal static void Decorar(Window janela, string titulo, UIElement conteudo, UIElement? extraNaBarra = null)
    {
        Shell.WindowChrome.SetWindowChrome(janela, new Shell.WindowChrome
        {
            CaptionHeight = AlturaBarraTitulo,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });

        AplicarMoldura(janela);
        CorrigirLimitesMaximizados(janela);

        var raiz = new DockPanel();
        var barra = CriarBarraTitulo(janela, titulo, comMaximizar: true, extraNaBarra);
        DockPanel.SetDock(barra, Dock.Top);
        raiz.Children.Add(barra);
        raiz.Children.Add(conteudo);
        janela.Content = raiz;
    }

    /// <summary>
    /// Sem chrome nativo (WindowStyle.None), o WPF nao encolhe automaticamente os
    /// limites da janela maximizada para excluir a barra de tarefas — ela cobre a
    /// barra de tarefas por padrao. Este e o hook padrao (WM_GETMINMAXINFO) usado
    /// para corrigir isso, restringindo a maximizacao a area de trabalho do monitor.
    /// </summary>
    private static void CorrigirLimitesMaximizados(Window janela)
    {
        janela.SourceInitialized += (_, _) =>
        {
            var identificador = new WindowInteropHelper(janela).Handle;
            HwndSource.FromHwnd(identificador)?.AddHook(AoReceberMensagem);
        };
    }

    private static IntPtr AoReceberMensagem(IntPtr hwnd, int mensagem, IntPtr wParam, IntPtr lParam, ref bool tratado)
    {
        const int wmGetMinMaxInfo = 0x0024;
        if (mensagem == wmGetMinMaxInfo)
        {
            AjustarMinMaxInfo(hwnd, lParam);
            tratado = true;
        }

        return IntPtr.Zero;
    }

    private static void AjustarMinMaxInfo(IntPtr hwnd, IntPtr lParam)
    {
        var minMaxInfo = Marshal.PtrToStructure<MinMaxInfo>(lParam);

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero)
        {
            var infoMonitor = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            GetMonitorInfo(monitor, ref infoMonitor);

            var areaTrabalho = infoMonitor.rcWork;
            var areaMonitor = infoMonitor.rcMonitor;

            minMaxInfo.ptMaxPosition.X = areaTrabalho.Left - areaMonitor.Left;
            minMaxInfo.ptMaxPosition.Y = areaTrabalho.Top - areaMonitor.Top;
            minMaxInfo.ptMaxSize.X = areaTrabalho.Right - areaTrabalho.Left;
            minMaxInfo.ptMaxSize.Y = areaTrabalho.Bottom - areaTrabalho.Top;
        }

        Marshal.StructureToPtr(minMaxInfo, lParam, true);
    }

    private const int MonitorDefaultToNearest = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, int flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo infoMonitor);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNativo
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public RectNativo rcMonitor;
        public RectNativo rcWork;
        public int dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PontoNativo
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public PontoNativo ptReserved;
        public PontoNativo ptMaxSize;
        public PontoNativo ptMaxPosition;
        public PontoNativo ptMinTrackSize;
        public PontoNativo ptMaxTrackSize;
    }

    /// <summary>Modal (ficha ou formulário): Tinta 3, cantos arredondados e borda Linha forte desenhados pelo Windows 11,
    /// topo com a logo de 18 px e entrada com fade e 8 px de subida em 160 ms. Sem janela transparente: nela os ToolTips
    /// apareciam como caixa branca em algumas máquinas.</summary>
    internal static void PrepararDialogo(Window dialogo, string titulo, UIElement conteudo, bool tituloDiscreto = false)
    {
        Shell.WindowChrome.SetWindowChrome(dialogo, new Shell.WindowChrome
        {
            CaptionHeight = AlturaBarraDialogo,
            ResizeBorderThickness = new Thickness(0),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            UseAeroCaptionButtons = false
        });

        AplicarMoldura(dialogo, ehDialogo: true);
        dialogo.ResizeMode = ResizeMode.NoResize;

        var raiz = new DockPanel();
        var barra = CriarBarraTitulo(dialogo, titulo, comMaximizar: false, extraNaBarra: null, tituloDiscreto);
        DockPanel.SetDock(barra, Dock.Top);
        raiz.Children.Add(barra);
        raiz.Children.Add(conteudo);
        dialogo.Content = raiz;

        dialogo.PreviewKeyDown += (_, e) =>
        {
            // Com um calendário ou lista suspensa aberta, o Esc é dela (o foco está no popup, fora da janela):
            // antes fechava o diálogo inteiro e perdia o que já tinha sido digitado.
            if (e.Key == Key.Escape && (e.OriginalSource as DependencyObject is not { } origem || PresentationSource.FromDependencyObject(origem)?.RootVisual is Window))
            {
                dialogo.Close();
                e.Handled = true;
            }
        };
        dialogo.SourceInitialized += (_, _) => ArredondarComDwm(dialogo);
        dialogo.Loaded += (_, _) =>
        {
            AlternarScrim?.Invoke(true);
            Entrar(raiz);
        };
        dialogo.Closed += (_, _) =>
        {
            AlternarScrim?.Invoke(false);
            UltimoDialogoFechado = Environment.TickCount64;
        };
    }

    /// <summary>Quando o último diálogo fechou: o 2º clique de um duplo clique no Salvar cai na lista de trás e não deve abrir nada.</summary>
    internal static long UltimoDialogoFechado { get; private set; }

    internal static bool AcabouDeFecharDialogo => Environment.TickCount64 - UltimoDialogoFechado < 500;

    private static void Entrar(FrameworkElement raiz)
    {
        var duracao = TimeSpan.FromMilliseconds(160);
        var suave = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var subida = new TranslateTransform(0, 8);
        raiz.RenderTransform = subida;
        raiz.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, duracao) { EasingFunction = suave });
        subida.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(8, 0, duracao) { EasingFunction = suave });
    }

    /// <summary>Windows 11: cantos arredondados e borda na cor Linha forte pelo DWM (o raio do sistema é 8, não os 16 do
    /// protótipo: 16 exigiria janela transparente). Onde o DWM não aceita (Windows 10), fica a borda de 1 px da janela.</summary>
    private static void ArredondarComDwm(Window janela)
    {
        const int dwmwaWindowCornerPreference = 33;
        const int dwmwaBorderColor = 34;
        const int dwmwcpRound = 2;
        var hwnd = new WindowInteropHelper(janela).Handle;
        var canto = dwmwcpRound;
        var cor = ((SolidColorBrush)Application.Current.Resources["LineStrong"]).Color;
        var corRef = cor.R | (cor.G << 8) | (cor.B << 16);
        if (DwmSetWindowAttribute(hwnd, dwmwaWindowCornerPreference, ref canto, sizeof(int)) == 0
            && DwmSetWindowAttribute(hwnd, dwmwaBorderColor, ref corRef, sizeof(int)) == 0)
        {
            janela.BorderThickness = new Thickness(0);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);

    private static void AplicarMoldura(Window janela, bool ehDialogo = false)
    {
        janela.WindowStyle = WindowStyle.None;
        janela.Background = (Brush)Application.Current.Resources[ehDialogo ? "Ink3" : "Ink0"];
        janela.BorderBrush = (Brush)Application.Current.Resources[ehDialogo ? "LineStrong" : "Line"];
        janela.BorderThickness = new Thickness(1);
        janela.Foreground = (Brush)Application.Current.Resources["TextBody"];
        // Herdado por todos os controles da janela: datas em dd/mm/aaaa no seletor de data, por exemplo.
        janela.Language = System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR");
        System.Windows.Documents.Typography.SetNumeralAlignment(janela, FontNumeralAlignment.Tabular);
    }

    private static UIElement CriarBarraTitulo(Window janela, string titulo, bool comMaximizar, UIElement? extraNaBarra, bool tituloDiscreto = false)
    {
        var altura = comMaximizar ? AlturaBarraTitulo : AlturaBarraDialogo;
        var linha = new Grid { Height = altura };
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icone = CriarIcone(comMaximizar ? 20 : 18);
        icone.Margin = new Thickness(comMaximizar ? 14 : 20, 0, 0, 0);
        Grid.SetColumn(icone, 0);

        var tituloTexto = new TextBlock
        {
            Text = titulo,
            Style = (Style)Application.Current.Resources["TituloJanelaTextoStyle"],
            Margin = new Thickness(comMaximizar ? 9 : 10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (tituloDiscreto)
        {
            // Ficha: "Bens · Ficha do bem" em 13, Texto 2 (o nome do registro vem grande no corpo).
            tituloTexto.FontSize = 13;
            tituloTexto.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
        }
        else if (!comMaximizar)
        {
            // Título do formulário: 15/600 em Texto 1.
            tituloTexto.FontSize = 15;
            tituloTexto.FontWeight = FontWeights.SemiBold;
            tituloTexto.SetResourceReference(TextBlock.ForegroundProperty, "Text1");
        }
        Grid.SetColumn(tituloTexto, 1);

        linha.Children.Add(icone);
        linha.Children.Add(tituloTexto);

        if (extraNaBarra is not null)
        {
            if (extraNaBarra is FrameworkElement extraElemento)
            {
                extraElemento.Margin = new Thickness(0, 0, 10, 0);
            }

            Grid.SetColumn(extraNaBarra, 3);
            linha.Children.Add(extraNaBarra);
        }

        var minimizar = CriarBotaoJanela("Minimizar", "minus", 14, altura);
        minimizar.Click += (_, _) => janela.WindowState = WindowState.Minimized;
        minimizar.Visibility = comMaximizar ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(minimizar, 4);
        Shell.WindowChrome.SetIsHitTestVisibleInChrome(minimizar, true);

        var maximizar = CriarBotaoJanela("Maximizar", "square", 12, altura);
        maximizar.Click += (_, _) => janela.WindowState =
            janela.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        maximizar.Visibility = comMaximizar ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(maximizar, 5);
        Shell.WindowChrome.SetIsHitTestVisibleInChrome(maximizar, true);
        if (comMaximizar)
        {
            janela.StateChanged += (_, _) =>
                maximizar.Content = IconeJanela(janela.WindowState == WindowState.Maximized ? "copy" : "square", 12);
        }

        var fechar = CriarBotaoJanela("Fechar", "x", comMaximizar ? 16 : 18, altura);
        fechar.Style = (Style)Application.Current.Resources["BotaoJanelaFecharStyle"];
        fechar.Click += (_, _) => janela.Close();
        Grid.SetColumn(fechar, 6);
        Shell.WindowChrome.SetIsHitTestVisibleInChrome(fechar, true);

        linha.Children.Add(minimizar);
        linha.Children.Add(maximizar);
        linha.Children.Add(fechar);

        // Na janela principal a barra se funde com a lateral (mesma superfície); nos diálogos, a linha separa do conteúdo.
        return new Border
        {
            Background = (Brush)Application.Current.Resources[comMaximizar ? "Ink0" : "Ink3"],
            BorderBrush = (Brush)Application.Current.Resources["Line"],
            BorderThickness = new Thickness(0, 0, 0, comMaximizar ? 0 : 1),
            Height = altura,
            Child = linha
        };
    }

    private static FrameworkElement CriarIcone(double tamanho)
    {
        var imagem = new Image
        {
            Width = tamanho,
            Height = tamanho,
            VerticalAlignment = VerticalAlignment.Center,
            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assetly;component/Recursos/Imagens/assetly-icon-64.png"))
        };
        RenderOptions.SetBitmapScalingMode(imagem, BitmapScalingMode.HighQuality);
        return imagem;
    }

    private static Button CriarBotaoJanela(string descricao, string icone, double tamanho, double altura)
    {
        var botao = new Button
        {
            Style = (Style)Application.Current.Resources["BotaoJanelaStyle"],
            Content = IconeJanela(icone, tamanho),
            Height = altura,
            Focusable = false
        };
        AutomationProperties.SetName(botao, descricao);
        return botao;
    }

    /// <summary>Ícone Lucide na cor do botão (o fechar fica branco sobre o vermelho no hover).</summary>
    private static System.Windows.Shapes.Path IconeJanela(string nome, double tamanho)
    {
        var icone = Icone.Criar(nome, tamanho);
        icone.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
            new System.Windows.Data.Binding(nameof(Control.Foreground)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        return icone;
    }
}
