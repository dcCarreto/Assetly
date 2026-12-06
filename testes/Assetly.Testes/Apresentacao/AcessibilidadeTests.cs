using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Assetly.Apresentacao;
using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class AcessibilidadeTests
{
    /// <summary>Todo botão, campo, caixa de marcação e lista visível em todas as telas (e abas) precisa ter um nome para o leitor de
    /// tela (Narrador): o texto do botão, o rótulo do campo ou um nome definido à parte.</summary>
    [Fact]
    public void TodoControleDasTelasTemNomeParaOLeitorDeTela() => InterfaceWpf.Executar(() =>
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: true);
        var tela = new TelaPrincipal(contexto, () => { });
        var semNome = new List<string>();
        try
        {
            foreach (var modulo in tela.Modulos)
            {
                tela.IrPara(modulo.Titulo);
                Conferir(tela.Raiz, modulo.Titulo, semNome);
                if (modulo is ModuloComAbas abas)
                {
                    for (var indice = 1; indice < abas.QuantidadeAbas; indice++)
                    {
                        abas.Selecionar(indice);
                        Conferir(tela.Raiz, $"{modulo.Titulo} (aba {indice + 1})", semNome);
                    }

                    abas.Selecionar(0);
                }
            }
        }
        finally
        {
            tela.Encerrar();
        }

        conferidos.ShouldBeGreaterThan(300);
        semNome.Distinct().ShouldBeEmpty();
    });

    private static int conferidos;

    /// <summary>Contraste AA (4,5:1) de todo texto sobre qualquer tinta de fundo e sobre o fundo dos campos.</summary>
    [Fact]
    public void TextosTemContrasteAaEmTodosOsFundos() => InterfaceWpf.Executar(() =>
    {
        string[] textos = ["Text1", "TextMid", "Text2", "Text3", "Teal", "StatusVencido", "StatusVencidoText", "StatusEmBreve", "StatusEmDia", "StatusInfo"];
        string[] fundos = ["Ink0", "Ink1", "Ink2", "Ink3", "Ink4", "Ink5", "FieldBg"];
        var abaixo = (from texto in textos
                      from fundo in fundos
                      let razao = Contraste(Cor(texto), Cor(fundo))
                      where razao < 4.5
                      select $"{texto} em {fundo}: {razao:0.00}").ToList();
        abaixo.ShouldBeEmpty();
        Contraste(Cor("OnTeal"), Cor("Teal")).ShouldBeGreaterThanOrEqualTo(4.5);
    });

    /// <summary>Tudo que tem a mãozinha do clique nas telas também é alcançável pelo Tab (botão, campo ou elemento focável).</summary>
    [Fact]
    public void TudoQueSeClicaNasTelasSeAlcancaPeloTeclado() => InterfaceWpf.Executar(() =>
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: true);
        var vazio = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var foraDoTeclado = new List<string>();
        foreach (var dados in new[] { contexto, vazio })
        {
            var tela = new TelaPrincipal(dados, () => { });
            try
            {
                foreach (var modulo in tela.Modulos)
                {
                    tela.IrPara(modulo.Titulo);
                    var abas = modulo as ModuloComAbas;
                    for (var indice = 0; indice < (abas?.QuantidadeAbas ?? 1); indice++)
                    {
                        abas?.Selecionar(indice);
                        tela.Raiz.Measure(new Size(1440, 900));
                        tela.Raiz.Arrange(new Rect(0, 0, 1440, 900));
                        tela.Raiz.UpdateLayout();
                        foraDoTeclado.AddRange(Descendentes(tela.Raiz).OfType<FrameworkElement>()
                            .Where(e => e.Cursor == System.Windows.Input.Cursors.Hand && !e.Focusable && e.TemplatedParent is null
                                && !Ancestrais(e).Any(a => a is ButtonBase or DataGrid or ComboBox or TextBox or DatePicker)
                                && !Ancestrais(e).Prepend(e).OfType<UIElement>().Any(a => a.Visibility != Visibility.Visible))
                            .Select(e => $"{modulo.Titulo} (aba {indice + 1}): {e.GetType().Name} {(e as TextBlock)?.Text ?? System.Windows.Automation.AutomationProperties.GetName(e)}"));
                    }

                    abas?.Selecionar(0);
                }
            }
            finally
            {
                tela.Encerrar();
            }
        }

        foraDoTeclado.Distinct().ShouldBeEmpty();
    });

    private static Color Cor(string chave) => (Color)Application.Current.Resources[chave + "Color"];

    private static double Contraste(Color a, Color b)
    {
        static double Luminancia(Color c)
        {
            static double Canal(byte v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
        }

        var (clara, escura) = (Math.Max(Luminancia(a), Luminancia(b)), Math.Min(Luminancia(a), Luminancia(b)));
        return (clara + 0.05) / (escura + 0.05);
    }

    private static void Conferir(UIElement raiz, string tela, List<string> semNome)
    {
        raiz.Measure(new Size(1440, 900));
        raiz.Arrange(new Rect(0, 0, 1440, 900));
        raiz.UpdateLayout();
        foreach (var elemento in Descendentes(raiz).OfType<Control>())
        {
            // Fora de uma janela, IsVisible é sempre falso: vale a visibilidade de cada nível.
            if (elemento is not (ButtonBase or TextBox or ComboBox or DatePicker) || elemento.TemplatedParent is not null
                || Ancestrais(elemento).Prepend(elemento).OfType<UIElement>().Any(a => a.Visibility != Visibility.Visible)
                || Ancestrais(elemento).Any(a => a is DataGrid or DatePicker or ComboBox))
            {
                continue; // partes internas de um controle (a seta do ComboBox, as células da tabela) são nomeadas pelo controle
            }

            conferidos++;
            var nome = UIElementAutomationPeer.CreatePeerForElement(elemento)?.GetName();
            if (string.IsNullOrWhiteSpace(nome))
            {
                semNome.Add($"{tela}: {elemento.GetType().Name} {(elemento as ContentControl)?.Content}".Trim());
            }
        }
    }

    private static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            yield return filho;
            foreach (var neto in Descendentes(filho))
            {
                yield return neto;
            }
        }
    }

    private static IEnumerable<DependencyObject> Ancestrais(DependencyObject elemento)
    {
        for (var pai = VisualTreeHelper.GetParent(elemento); pai is not null; pai = VisualTreeHelper.GetParent(pai))
        {
            yield return pai;
        }
    }
}
