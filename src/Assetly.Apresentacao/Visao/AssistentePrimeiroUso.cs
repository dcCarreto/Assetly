using System.IO;
using System.Windows;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Primeiro uso, em quatro passos que podem ser pulados: quem mora na casa, a conta principal, os bens mais importantes e o
/// backup automático (o que mais importa num programa cujo valor está nos dados). Aparece sozinho só com o banco vazio.
/// </summary>
internal static class AssistentePrimeiroUso
{
    private static string Marcador(ContextoAplicacao contexto) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(contexto.Bloqueio.Arquivo))!, "assistente-visto.txt");

    /// <summary>Banco vazio e o assistente nunca foi visto neste computador.</summary>
    internal static bool Devido(ContextoAplicacao contexto) =>
        !contexto.AmbienteTeste && !File.Exists(Marcador(contexto)) && contexto.ExportarDados().SemDados();

    internal static void Mostrar(ContextoAplicacao contexto)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Marcador(contexto))!);
        File.WriteAllText(Marcador(contexto), DateTimeOffset.Now.ToString("O"));
        if (!MostrarConfirmacao("Bem-vindo ao Assetly",
                "Em quatro passos rápidos (cada um pode ser pulado):\n\n1. quem mora com você;\n2. a conta principal;\n3. os bens mais importantes;\n4. o backup automático.\n\n" +
                "Dá para refazer depois em Configurações › Dados locais.", "Começar", destrutiva: false))
        {
            return;
        }

        Pessoas(contexto);
        Conta(contexto);
        Bens(contexto);
        Backup(contexto);
        contexto.NotificarAlteracao();
        MostrarInformacao("Tudo pronto", "Agora é só ir completando: garantias e notas fiscais em Bens, contas em Finanças e os vencimentos aparecem sozinhos na Agenda e no Painel.");
    }

    private static IEnumerable<string> Linhas(string texto) =>
        texto.Split(['\n', ';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.CurrentCultureIgnoreCase);

    private static void Pessoas(ContextoAplicacao contexto)
    {
        var nomes = AreaTexto(string.Empty);
        nomes.ToolTip = "Um nome por linha (você e quem mora com você).";
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Passo 1 de 4 — pessoas da casa (um nome por linha)", nomes, ocupaLinhaToda: true);
        MostrarFormulario("Quem mora com você", grade, () =>
        {
            foreach (var nome in Linhas(nomes.Text))
            {
                contexto.CadastrarBem().Executar(new CadastrarBemComando(nome, TipoBem.Pessoa, null, null, null, null));
            }
        }, 520);
    }

    private static void Conta(ContextoAplicacao contexto)
    {
        var nome = CampoTexto("Ex.: Nubank, Itaú, carteira", string.Empty);
        var saldo = CampoTexto("Saldo de hoje (ex.: 1.234,56)", string.Empty, Entrada.DinheiroComSinal);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Passo 2 de 4 — conta principal", nome);
        AdicionarCampo(grade, 0, 1, "Saldo de hoje", saldo);
        MostrarFormulario("Conta principal", grade, () =>
        {
            if (string.IsNullOrWhiteSpace(nome.Text))
            {
                return;
            }

            var conta = contexto.GerenciarContas().Criar(new ContaComando(nome.Text, TipoConta.ContaCorrente, null, "BRL", DecimalOpcional(saldo.Text) ?? 0,
                ContextoApoio.Hoje(), null));
            contexto.RepositorioConfiguracaoFinanceira.Salvar(contexto.RepositorioConfiguracaoFinanceira.Obter() with { ContaPadrao = conta.Id });
        }, 560);
    }

    private static void Bens(ContextoAplicacao contexto)
    {
        var nomes = AreaTexto(string.Empty);
        nomes.ToolTip = "Um por linha: geladeira, TV da sala, notebook, carro... Os detalhes (nota, garantia, série) você completa depois.";
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Passo 3 de 4 — bens mais importantes (um por linha)", nomes, ocupaLinhaToda: true);
        MostrarFormulario("Seus bens", grade, () =>
        {
            foreach (var nome in Linhas(nomes.Text))
            {
                contexto.CadastrarBem().Executar(new CadastrarBemComando(nome, Aplicacao.CasoDeUso.ImportarNotaFiscalXml.SugerirTipo(nome), null, null, null, null));
            }
        }, 520);
    }

    private static void Backup(ContextoAplicacao contexto)
    {
        if (!MostrarConfirmacao("Passo 4 de 4 — backup automático",
                "Escolha uma pasta fora deste disco (pendrive, HD externo ou pasta do OneDrive/Google Drive): o Assetly copia tudo para lá toda semana. " +
                "Sem backup, um disco com defeito leva os seus cadastros e documentos.", "Escolher a pasta", destrutiva: false))
        {
            return;
        }

        if (SelecionarPasta("Pasta do backup automático", null) is { } pasta)
        {
            contexto.DefinirDestinoBackup().Executar(new DefinirDestinoBackupComando(pasta));
            contexto.HabilitarAutoBackup().Executar(new HabilitarAutoBackupComando(Dominio.Backup.FrequenciaBackup.Semanal));
        }
    }
}
