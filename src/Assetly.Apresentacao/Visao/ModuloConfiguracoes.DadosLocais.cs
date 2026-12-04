using System.Diagnostics;
using System.IO;
using System.Windows;
using Assetly.Aplicacao.Servico;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Preferencias;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloConfiguracoes
{
    /// <summary>Onde os dados deste ambiente ficam no disco — para o usuário saber o que proteger,
    /// copiar ou apagar, sem precisar procurar na documentação.</summary>
    private Border CardDadosLocais()
    {
        var linhas = UiApoio.Coluna(8,
            LinhaPasta("Banco de dados", Path.GetDirectoryName(_contexto.ArquivoBanco)!, _contexto.ArquivoBanco),
            LinhaPasta("Documentos", _contexto.DiretorioDocumentos, _contexto.DiretorioDocumentos),
            LinhaPasta("Registro de erros", RegistroErros.DiretorioLogs, RegistroErros.DiretorioLogs));
        var nota = UiApoio.Texto($"Ambiente atual: {_contexto.RotuloAmbiente}. Os dados ficam neste computador; só os serviços online que você usar ou ligar consultam a internet.",
            11.5, FontWeights.Normal, (Brush)Application.Current.Resources["TextMuted"]);

        var exportar = BotaoSecundario("Exportar todos os dados (JSON)…", ExportarJson);
        exportar.HorizontalAlignment = HorizontalAlignment.Left;
        exportar.ToolTip = "Gera um arquivo JSON legível com todos os cadastros (bens, garantias, manutenções, documentos, saúde, veículos, imóveis, contas e alertas) — para planilhas, outros programas ou arquivo pessoal.";
        var importar = BotaoSecundario("Importar dados (JSON)…", () => ImportacaoApoio.ImportarJson(_contexto));
        importar.ToolTip = "Traz de volta um arquivo gerado por \"Exportar todos os dados\": registros novos são criados e os existentes, atualizados. Nada é apagado.";
        var lixeira = BotaoSecundario("Lixeira…", () => LixeiraDialogo.Mostrar(_contexto));
        lixeira.ToolTip = "O que foi excluído nos últimos 30 dias, para restaurar.";
        var historico = BotaoSecundario("Histórico…", () =>
            HistoricoDialogo.Mostrar(_contexto, "Histórico de alterações", _contexto.RepositorioHistorico.Listar()));
        historico.ToolTip = "As últimas alterações: quando e em qual computador.";
        var assistente = BotaoSecundario("Assistente de primeiro uso…", () => AssistentePrimeiroUso.Mostrar(_contexto));
        var botoes = UiApoio.Linha(8, exportar, importar, lixeira, historico, assistente);
        botoes.HorizontalAlignment = HorizontalAlignment.Left;
        return CardConfiguracao("Dados locais", "Onde ficam o banco de dados e os documentos neste computador.", UiApoio.Coluna(12, linhas, nota, botoes));
    }

    private void ExportarJson()
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar dados do Assetly",
            FileName = $"Assetly - dados - {DateTime.Now:yyyy-MM-dd}.json",
            DefaultExt = ".json",
            Filter = "JSON (*.json)|*.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        File.WriteAllText(dialogo.FileName, _contexto.ExportarDados().Executar(), new System.Text.UTF8Encoding(false));
        MostrarInformacao("Exportação concluída", $"Todos os dados foram exportados para:\n{dialogo.FileName}\n\n" +
            "Os arquivos dos documentos não vão no JSON (só o nome) — para uma cópia completa, use o Backup.");
    }

    private static UIElement LinhaPasta(string rotulo, string pasta, string caminhoExibido)
    {
        var recursos = Application.Current.Resources;
        var rotuloTexto = new TextBlock { Text = rotulo, Style = (Style)recursos["RotuloKpiStyle"], Width = 150, VerticalAlignment = VerticalAlignment.Center };
        var caminhoTexto = new TextBlock
        {
            Text = caminhoExibido,
            ToolTip = caminhoExibido,
            FontFamily = (FontFamily)recursos["FontUi"],
            FontSize = 11.5,
            Foreground = (Brush)recursos["TextBody"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        var abrir = BotaoSecundario("Abrir pasta", () =>
        {
            Directory.CreateDirectory(pasta);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = true });
        });
        abrir.Margin = new Thickness(12, 0, 0, 0);

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(rotuloTexto, 0);
        Grid.SetColumn(caminhoTexto, 1);
        Grid.SetColumn(abrir, 2);
        grade.Children.Add(rotuloTexto);
        grade.Children.Add(caminhoTexto);
        grade.Children.Add(abrir);
        return grade;
    }
}
