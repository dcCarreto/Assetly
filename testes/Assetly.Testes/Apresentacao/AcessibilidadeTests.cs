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
