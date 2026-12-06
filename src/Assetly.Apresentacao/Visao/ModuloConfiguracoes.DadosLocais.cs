using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloConfiguracoes
{
    /// <summary>Onde os dados deste ambiente ficam no disco (para o usuário saber o que proteger, copiar ou apagar) e o
    /// que se faz com eles: exportar, importar, lixeira, histórico e o assistente de primeiro uso.</summary>
    private Border GrupoDadosLocais()
    {
        var pastaBanco = Path.GetDirectoryName(_contexto.ArquivoBanco)!;
        var ocupacao = Ajuda(string.Empty);
        _refrescar.Add(() =>
        {
            var (bytes, documentos) = _ocupacao = Ocupacao();
            ocupacao.Text = $"{Megabytes(bytes)} · {Quantos(documentos, "documento anexado", "documentos anexados")}";
        });
        var caminho = Texto(pastaBanco, 13, "TextMid");
        caminho.FontFamily = (FontFamily)Recursos["FontMono"];
        caminho.TextTrimming = TextTrimming.CharacterEllipsis;
        caminho.MaxWidth = 300;
        caminho.ToolTip = pastaBanco;

        return Grupo("Dados locais", $"Ambiente atual: {_contexto.RotuloAmbiente}. Os dados ficam neste computador; só os serviços online que você usar ou ligar consultam a internet.",
            LinhaAjuste("Banco de dados", ocupacao, caminho, BotaoPasta(pastaBanco)),
            LinhaAjuste("Pasta de documentos", Ajuda("Cópias privadas dos arquivos que você anexa."), BotaoPasta(_contexto.DiretorioDocumentos)),
            LinhaAjuste("Registro de erros", Ajuda("O que deu errado, com data e hora, para mandar a quem for ajudar."), BotaoPasta(RegistroErros.DiretorioLogs)),
            LinhaAjuste("Exportar todos os dados", Ajuda("Um arquivo JSON legível com todos os cadastros, para planilhas, outros programas ou arquivo pessoal."),
                BotaoSecundario("Exportar JSON…", ExportarJson)),
            LinhaAjuste("Importar dados", Ajuda("Traz de volta um arquivo exportado: cria os registros novos e atualiza os existentes. Nada é apagado."),
                BotaoSecundario("Importar JSON…", () => ImportacaoApoio.ImportarJson(_contexto))),
            LinhaAjuste("Lixeira", Ajuda("O que foi excluído nos últimos 30 dias, para restaurar."),
                BotaoSecundario("Abrir lixeira…", () => LixeiraDialogo.Mostrar(_contexto))),
            LinhaAjuste("Histórico de alterações", Ajuda("As últimas alterações: quando e em qual computador."),
                BotaoSecundario("Ver histórico…", () => HistoricoDialogo.Mostrar(_contexto, "Histórico de alterações", _contexto.RepositorioHistorico.Listar()))),
            LinhaAjuste("Assistente de primeiro uso", Ajuda("Os primeiros passos de novo."),
                BotaoSecundario("Abrir assistente…", () => AssistentePrimeiroUso.Mostrar(_contexto))));
    }

    private (long Bytes, int Documentos) _ocupacao;

    /// <summary>Banco mais documentos, em bytes, e quantos documentos há.</summary>
    private (long Bytes, int Documentos) Ocupacao()
    {
        var banco = File.Exists(_contexto.ArquivoBanco) ? new FileInfo(_contexto.ArquivoBanco).Length : 0;
        var documentos = Directory.Exists(_contexto.DiretorioDocumentos)
            ? new DirectoryInfo(_contexto.DiretorioDocumentos).EnumerateFiles("*", SearchOption.AllDirectories).ToList()
            : [];
        return (banco + documentos.Sum(f => f.Length), documentos.Count);
    }

    private static string Megabytes(long bytes) => $"{(bytes / 1048576m).ToString(bytes < 10 * 1048576 ? "0.#" : "0", PtBr)} MB";

    private static Button BotaoPasta(string pasta) => BotaoSecundario("Abrir pasta", () =>
    {
        Directory.CreateDirectory(pasta);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = true });
    });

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
}
