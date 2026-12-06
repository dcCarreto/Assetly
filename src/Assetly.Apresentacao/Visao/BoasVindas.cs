using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// O Painel do primeiro uso (nenhum bem nem conta ainda): logo, boas-vindas, quatro passos em grade 2×2 com o primeiro em
/// destaque e "Abrir com dados de exemplo", que abre o ambiente de teste numa janela à parte (os dados reais não mudam).
/// </summary>
internal sealed class BoasVindas
{
    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irPara;
    private readonly UniformGrid _passos = new() { Columns = 2 };
    private readonly TextBlock _progresso = Texto(string.Empty, 13, "Text2");

    internal ScrollViewer Raiz { get; }

    internal BoasVindas(ContextoAplicacao contexto, Action<string> irPara)
    {
        _contexto = contexto;
        _irPara = irPara;

        var logo = new Image
        {
            Width = 72,
            Height = 72,
            Source = new BitmapImage(new Uri("pack://application:,,,/Assetly;component/Recursos/Imagens/assetly-icon-128.png"))
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        var titulo = Texto("Boas-vindas ao Assetly", 32, "Text1", FontWeights.SemiBold);
        var texto = Texto("Seus bens, garantias, notas fiscais, carros, imóveis e patrimônio, organizados neste computador. Sem conta, sem nuvem, sem assinatura.", 15, "Text2");
        texto.TextWrapping = TextWrapping.Wrap;
        texto.TextAlignment = TextAlignment.Center;
        texto.LineHeight = 22;
        var topo = UiApoio.Coluna(14, logo, titulo, texto);
        topo.MaxWidth = 620;
        foreach (FrameworkElement filho in topo.Children)
        {
            filho.HorizontalAlignment = HorizontalAlignment.Center;
        }

        var linhaProgresso = new DockPanel();
        DockPanel.SetDock(_progresso, Dock.Right);
        linhaProgresso.Children.Add(_progresso);
        linhaProgresso.Children.Add(Texto("Quatro passos para começar · uns 5 minutos", 13, "Text2"));

        var conhecer = UiApoio.Linha(8, Texto("Só quer conhecer?", 13, "Text2"), Link("Abrir com dados de exemplo", AbrirExemplo));
        conhecer.HorizontalAlignment = HorizontalAlignment.Center;
        conhecer.Margin = new Thickness(0, 8, 0, 0);
        _passos.Margin = new Thickness(-6, 0, -6, 0);
        var meio = UiApoio.Coluna(12, linhaProgresso, _passos, conhecer);
        meio.MaxWidth = 880;

        var pagina = UiApoio.Coluna(36, topo, meio);
        pagina.Margin = new Thickness(48, 64, 48, 64);
        Raiz = new ScrollViewer
        {
            Content = pagina,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            // Brilho teal suave no alto, ao centro.
            Background = new RadialGradientBrush
            {
                Center = new Point(0.5, 0),
                GradientOrigin = new Point(0.5, 0),
                RadiusX = 0.6,
                RadiusY = 0.4,
                GradientStops =
                {
                    new GradientStop((Color)Recursos["TealBrilhoColor"], 0),
                    new GradientStop(Colors.Transparent, 0.7)
                }
            }
        };
    }

    internal void Atualizar(bool temPessoas, bool temDestino)
    {
        _progresso.Text = $"{(temPessoas ? 1 : 0) + (temDestino ? 1 : 0)} de 4";
        _passos.Children.Clear();
        _passos.Children.Add(Passo(1, "Seu primeiro bem",
            "Comece pela nota fiscal: escolha o XML da NF-e e o Assetly preenche data, loja e valor.",
            false, "Cadastrar pela nota", () => ImportacaoApoio.ImportarNotaXml(_contexto), destaque: true));
        _passos.Children.Add(Passo(2, "Sua conta principal", "Banco, carteira ou benefício. Dá para importar o extrato OFX ou CSV depois.",
            false, "Adicionar conta", () => AssistentePrimeiroUso.Conta(_contexto)));
        _passos.Children.Add(Passo(3, "Quem mora com você", "Opcional. Separa bens, gastos e saúde por pessoa da família.",
            temPessoas, "Adicionar pessoas", () => AssistentePrimeiroUso.Pessoas(_contexto)));
        _passos.Children.Add(Passo(4, "Onde guardar o backup", "Um pendrive ou uma pasta do OneDrive. O Assetly copia tudo para lá toda semana.",
            temDestino, "Escolher pasta", () => AssistentePrimeiroUso.Backup(_contexto)));
    }

    private FrameworkElement Passo(int numero, string titulo, string texto, bool feito, string botao, Action acao, bool destaque = false)
    {
        var marca = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = Pincel(feito ? "StatusEmDiaBg" : destaque ? "TealSoft" : "Ink5"),
            Child = feito
                ? Icone.Criar("check", 15, Pincel("StatusEmDia"))
                : new TextBlock
                {
                    Text = numero.ToString(PtBr),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Pincel(destaque ? "Teal" : "Text2"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
        };
        var nome = Texto(titulo, 16, "Text1", FontWeights.SemiBold);
        nome.VerticalAlignment = VerticalAlignment.Center;
        var descricao = Texto(texto, 13, "Text2");
        descricao.TextWrapping = TextWrapping.Wrap;
        descricao.LineHeight = 19;

        Button acaoBotao;
        if (destaque)
        {
            acaoBotao = new Button
            {
                Style = (Style)Recursos["BotaoPrimarioStyle"],
                Content = UiApoio.Linha(6, Icone.Criar("scan-line", 15, Pincel("OnTeal")), new TextBlock { Text = botao, VerticalAlignment = VerticalAlignment.Center })
            };
            acaoBotao.Click += (_, _) => ExecutarComTratamento(() => Concluir(acao));
        }
        else
        {
            acaoBotao = BotaoSecundario(feito ? "Feito" : botao, () => Concluir(acao));
            acaoBotao.IsEnabled = !feito;
        }

        System.Windows.Automation.AutomationProperties.SetName(acaoBotao, botao);
        acaoBotao.Height = 36;
        acaoBotao.HorizontalAlignment = HorizontalAlignment.Left;
        var mao = Link("Cadastrar à mão", () => _irPara("Bens"));
        mao.VerticalAlignment = VerticalAlignment.Center;
        var acoes = destaque ? UiApoio.Linha(16, acaoBotao, mao) : UiApoio.Linha(0, acaoBotao);
        var corpo = UiApoio.Coluna(12, UiApoio.Linha(10, marca, nome), descricao, acoes);

        var card = new Border
        {
            Background = Pincel("Ink2"),
            BorderBrush = Pincel(destaque ? "TealEdge" : "Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(20),
            Child = corpo
        };
        // O anel de 3 px em volta do passo em destaque (box-shadow do protótipo).
        return new Border
        {
            Margin = new Thickness(3),
            Padding = new Thickness(3),
            CornerRadius = new CornerRadius(15),
            Background = destaque ? Pincel("TealBrilho") : Brushes.Transparent,
            Child = card
        };
    }

    private void Concluir(Action acao)
    {
        acao();
        _contexto.NotificarAlteracao();
    }

    private static void AbrirExemplo() =>
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--teste") { UseShellExecute = false });
}
