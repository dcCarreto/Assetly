using System.Windows.Controls;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Apresentacao.Visao;
using Assetly.Dominio.Compartilhado;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class CamadaInterfaceTests
{
    private sealed record Linha(int Id, string Nome, bool Ativo);

    [Fact]
    public void FormatadorUsaOFormatoBrasileiroESeparaMoedas()
    {
        Formatador.Data(new DateOnly(2026, 3, 9)).ShouldBe("09/03/2026");
        Formatador.Data(null).ShouldBe("—");
        Formatador.Dinheiro(Dinheiro.De(1234.5m, "BRL")).ShouldBe("R$ 1.234,50");
        Formatador.Dinheiro(Dinheiro.De(99m, "USD")).ShouldBe("USD 99,00");
        Formatador.Total([Dinheiro.De(10m, "USD"), Dinheiro.De(1000m, "BRL"), null, Dinheiro.De(200m, "BRL")]).ShouldBe("R$ 1.200,00 + USD 10,00");
        Formatador.Total([]).ShouldBe("R$ 0,00");
        Formatador.TextoOuTraco("  ").ShouldBe("—");
    }

    [Theory]
    [InlineData("simples")]
    [InlineData("com; ponto e vírgula")]
    [InlineData("com \"aspas\" no meio")]
    [InlineData(" espaço nas pontas ")]
    public void CsvExportadoPelaTabelaVoltaIgualNaImportacao(string valor)
    {
        var csv = $"{ExportacaoCsv.Escapar("Nome")};{ExportacaoCsv.Escapar(valor)}\n";

        var linhas = ImportarBensCsv.LerCsv(csv);

        linhas.Single().ShouldBe(["Nome", valor]);
    }

    [Fact]
    public void FiltroDaTabelaContaFiltraBuscaELocalizaRegistroEscondido() => InterfaceWpf.Executar(() =>
    {
        var tabela = new DataGrid();
        var busca = new TextBox();
        var filtro = new FiltroTabela<Linha>(tabela, l => l.Id, l => l.Nome,
        [
            new("Todos", _ => true),
            new("Ativos", l => l.Ativo)
        ]);
        filtro.ConectarBusca(busca);
        filtro.AtualizarDados([new Linha(1, "Geladeira", true), new Linha(2, "Fogão", true), new Linha(3, "TV antiga", false)]);
        tabela.Items.Count.ShouldBe(3);

        busca.Text = "gela";
        tabela.Items.Count.ShouldBe(1);

        // A busca geral (Ctrl+K) precisa mostrar o registro mesmo com a busca da tela escondendo-o.
        filtro.Localizar(3).ShouldBeTrue();
        busca.Text.ShouldBeEmpty();
        tabela.Items.Count.ShouldBe(3);
        ((Linha)tabela.SelectedItem).Nome.ShouldBe("TV antiga");

        filtro.Localizar(99).ShouldBeFalse();
    });

    [Fact]
    public void IndicadoresUsamPrazoRelativoEValorCompacto()
    {
        var hoje = new DateOnly(2026, 12, 3);
        Formatador.Prazo(hoje, hoje).ShouldBe("hoje");
        Formatador.Prazo(hoje.AddDays(1), hoje).ShouldBe("amanhã");
        Formatador.Prazo(hoje.AddDays(-1), hoje).ShouldBe("ontem");
        Formatador.Prazo(hoje.AddDays(12), hoje).ShouldBe("em 12 dias");
        Formatador.Prazo(hoje.AddDays(-3), hoje).ShouldBe("há 3 dias");

        Formatador.Compacto(950m).ShouldBe("950");
        Formatador.Compacto(15_911.58m).ShouldBe("15,9 mil");
        Formatador.Compacto(1_250_000m).ShouldBe("1,3 mi");
        Formatador.Compacto(-15_900m).ShouldBe("-15,9 mil");
        Formatador.Reais(693_236.43m).ShouldBe("R$ 693.236");
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(7, 1)]
    [InlineData(8, 2)]
    [InlineData(30, 2)]
    [InlineData(31, 3)]
    public void PainelAgrupaOQueFazerPorPrazo(int dias, int grupo)
    {
        var hoje = new DateOnly(2026, 11, 25);
        ModuloPainel.GrupoPrazo(hoje.AddDays(dias), hoje).ShouldBe(grupo);
        ModuloPainel.GrupoPrazo(null, hoje).ShouldBe(4);
    }

    [Fact]
    public void DicaDaBuscaCabeNaCaixaSemCortarPalavra()
    {
        LayoutApoio.DicaCurta("Buscar por bem, tipo ou mensagem").ShouldBe("Buscar por bem, tipo ou mensagem");
        var curta = LayoutApoio.DicaCurta("Buscar por nome, tipo, marca, nº de série, local ou observações");
        curta.Length.ShouldBeLessThanOrEqualTo(40);
        curta.ShouldBe("Buscar por nome, tipo, marca, nº de…");
    }

    [Fact]
    public void ColunasEscondidasELargurasVoltamAoReabrirATabela() => InterfaceWpf.Executar(() =>
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"assetly-interface-{Guid.NewGuid()}.json");
        try
        {
            PreferenciasTabelas.Arquivo = arquivo;
            PreferenciasTabelas.Definir("Bens", "Observações", c => c with { Visivel = false });
            PreferenciasTabelas.Definir("Bens", "Valor", c => c with { Largura = 180 });
            PreferenciasTabelas.Arquivo = arquivo; // relê do disco, como ao abrir o programa de novo

            var tabela = new DataGrid();
            foreach (var titulo in new[] { "Nome", "Valor", "Observações" })
            {
                tabela.Columns.Add(new DataGridTextColumn { Header = titulo, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            }

            TabelaApoio.ColunasConfiguraveis(tabela, "Bens");

            tabela.Columns[2].Visibility.ShouldBe(System.Windows.Visibility.Collapsed);
            tabela.Columns[1].Width.Value.ShouldBe(180);
            tabela.Columns[0].Visibility.ShouldBe(System.Windows.Visibility.Visible);
        }
        finally
        {
            PreferenciasTabelas.Arquivo = null;
            File.Delete(arquivo);
        }
    });

    [Fact]
    public void FecharSemNadaParaTerminarFechaAJanelaSemErro() => InterfaceWpf.Executar(() =>
    {
        // Janela com identificador do Windows, mas nunca exibida: o fechamento roda de verdade, sem nada na tela.
        var janela = new System.Windows.Window();
        new System.Windows.Interop.WindowInteropHelper(janela).EnsureHandle();
        var fechada = false;
        janela.Closed += (_, _) => fechada = true;
        _ = new FechamentoJanela(janela, () => false, continuar => continuar(), () => { });

        // Antes, a continuação fechava a janela de dentro do próprio Closing e o WPF lançava InvalidOperationException.
        Should.NotThrow(janela.Close);
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

        fechada.ShouldBeTrue();
    });

    [Fact]
    public void ComABandejaFecharSoEscondeAJanela() => InterfaceWpf.Executar(() =>
    {
        var janela = new System.Windows.Window();
        new System.Windows.Interop.WindowInteropHelper(janela).EnsureHandle();
        var fechada = false;
        var escondida = false;
        janela.Closed += (_, _) => fechada = true;
        var finalizou = false;
        var fechamento = new FechamentoJanela(janela, () => true, continuar =>
        {
            finalizou = true;
            continuar();
        }, () => escondida = true);

        Should.NotThrow(janela.Close);
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

        escondida.ShouldBeTrue();
        fechada.ShouldBeFalse();
        finalizou.ShouldBeFalse();

        // "Sair" na bandeja: aí sim termina o que estiver em andamento e fecha.
        fechamento.SairDeVerdade = true;
        janela.Close();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        finalizou.ShouldBeTrue();
        fechada.ShouldBeTrue();
    });

    [Fact]
    public void TestesDeInterfaceNuncaIniciamOProgramaDeVerdade() => InterfaceWpf.Executar(() =>
    {
        // Com o App do Assetly, o OnStartup abriria o banco de produção e a janela principal no meio dos testes.
        System.Windows.Application.Current.ShouldNotBeOfType<Assetly.Apresentacao.App>();
        System.Windows.Application.Current.MainWindow.ShouldBeNull();
        Assetly.Apresentacao.RegistroErros.DiretorioLogs.ShouldStartWith(Path.GetTempPath());
    });
}
