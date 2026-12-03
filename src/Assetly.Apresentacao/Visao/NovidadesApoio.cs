using System.IO;
using Assetly.Infraestrutura.Atualizacao;

namespace Assetly.Apresentacao.Visao;

/// <summary>"O que há de novo": depois de uma atualização (o programa atualiza sozinho, em silêncio), mostra uma vez o resumo
/// das novidades. Numa instalação nova não aparece.</summary>
internal static class NovidadesApoio
{
    internal const string Texto =
        "• Finanças: contas, cartões e faturas, lançamentos (também por boleto ou Pix colado ou fotografado), orçamento, metas, empréstimos, relatórios e extratos OFX/CSV.\n" +
        "• Investimentos com preço médio, proventos, renda fixa por índice, imposto mensal com DARF e importação das planilhas da B3.\n" +
        "• Imposto de Renda: plano de saúde e reembolsos, dependentes, educação, PGBL, ganho de capital na venda de bens e carnê-leão do aluguel.\n" +
        "• Imóveis: contrato com reajuste pelo IGP-M ou IPCA e recibo de aluguel para imprimir.\n" +
        "• Agenda com todos os vencimentos, que pode ficar sempre atualizada no calendário do celular; Saúde da família com consultas, vacinas e receitas.\n" +
        "• Imprimir ou salvar em PDF: inventário para o seguro, ficha do bem, etiquetas com QR Code. Importação do XML da nota fiscal e busca dentro dos documentos.\n" +
        "• Desfazer exclusões (Ctrl+Z e Lixeira), juntar os dois lados na sincronização, histórico de alterações e documentos cifrados no disco (opcional).\n" +
        "• Serviços online opcionais (CEP, CNPJ, FIPE, câmbio, feriados), cada um com botão e opção de buscar sozinho em Configurações.";

    private static string Marcador(ContextoAplicacao contexto) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(contexto.Bloqueio.Arquivo))!, "versao-vista.txt");

    internal static void MostrarSeNecessario(ContextoAplicacao contexto)
    {
        if (contexto.AmbienteTeste || ServicoAtualizacaoGithub.VersaoDoPrograma()?.Identificador is not { } versao)
        {
            return; // compilado em desenvolvimento: sem versão, sem novidades
        }

        var marcador = Marcador(contexto);
        var vista = File.Exists(marcador) ? File.ReadAllText(marcador).Trim() : null;
        Directory.CreateDirectory(Path.GetDirectoryName(marcador)!);
        File.WriteAllText(marcador, versao);
        // Instalação nova (nada visto e banco vazio) não precisa da lista; quem já usava, sim — inclusive na 1ª vez desta função.
        if (vista != versao && !(vista is null && contexto.ExportarDados().SemDados()))
        {
            DialogoApoio.MostrarInformacao($"O que há de novo na versão {versao}", Texto);
        }
    }
}
