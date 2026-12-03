using Assetly.Aplicacao.Financeiro;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Obter cotações online: pelo botão (com o aviso do que é enviado, na primeira vez) ou sozinho, se o usuário ligou em
/// Configurações. Sem uma dessas duas ações do usuário, o Assetly não acessa nenhum serviço de cotação.</summary>
internal static class CotacoesApoio
{
    internal static void ObterAgora(ContextoAplicacao contexto)
    {
        if (!AceitarAviso(contexto))
        {
            return;
        }

        OperacaoEmSegundoPlano.ComEspera("Obtendo cotações e índices…",
            () => contexto.ObterCotacoes().ExecutarAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult(),
            resultado =>
            {
                contexto.NotificarAlteracao();
                MostrarInformacao("Cotações obtidas", Resumo(resultado));
            });
    }

    /// <summary>Chamado no ciclo de atualização da tela principal: só faz algo se o usuário ligou as cotações automáticas.</summary>
    /// <summary>Última falha da busca automática nesta sessão (sem internet, serviço fora do ar): mostrada em Configurações; a
    /// próxima tentativa automática espera uma hora.</summary>
    internal static (DateTimeOffset Em, string Motivo)? UltimaFalha { get; private set; }

    internal static void ObterSeDevida(ContextoAplicacao contexto)
    {
        if (!contexto.ObterCotacoes().Devida(DateTimeOffset.Now)
            || UltimaFalha is { } falha && DateTimeOffset.Now - falha.Em < Aplicacao.CasoDeUso.ServicosOnline.EsperaAposFalha)
        {
            return;
        }

        OperacaoEmSegundoPlano.Silenciosa(() =>
        {
            try
            {
                var resultado = contexto.ObterCotacoes().ExecutarAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult();
                UltimaFalha = null;
                return resultado;
            }
            catch (Exception excecao) when (excecao is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                // Sem internet ou serviço fora do ar: as cotações anteriores continuam valendo (com a data delas); tenta de novo em 1 hora.
                UltimaFalha = (DateTimeOffset.Now, excecao is TaskCanceledException ? "o serviço demorou demais para responder" : "sem resposta do serviço");
                return null;
            }
        }, resultado =>
        {
            if (resultado is not null)
            {
                contexto.NotificarAlteracao();
            }
        });
    }

    /// <summary>Na primeira vez, mostra o que é enviado e a quem; só segue se o usuário concordar.</summary>
    internal static bool AceitarAviso(ContextoAplicacao contexto)
    {
        var configuracao = contexto.RepositorioConfiguracaoFinanceira.Obter();
        if (configuracao.AvisoCotacoesAceito)
        {
            return true;
        }

        if (!MostrarConfirmacao("Obter cotações na internet", $"{contexto.DeclaracaoCotacoes}\n\nDeseja continuar?", "Obter cotações"))
        {
            return false;
        }

        contexto.RepositorioConfiguracaoFinanceira.Salvar(configuracao with { AvisoCotacoesAceito = true });
        return true;
    }

    private static string Resumo(ResultadoCotacoes resultado)
    {
        var texto = $"{resultado.Atualizadas} cotação(ões) atualizada(s)";
        if (resultado.IndicesNovos > 0)
        {
            texto += $" e {resultado.IndicesNovos} valor(es) de índices (CDI, Selic, IPCA) do Banco Central";
        }

        texto += ".";
        if (resultado.SemCotacao.Count > 0)
        {
            texto += $"\n\nSem cotação: {string.Join(", ", resultado.SemCotacao.Take(8))}{(resultado.SemCotacao.Count > 8 ? "…" : string.Empty)}."
                     + "\nConfira o código (ex.: PETR4, HGLG11, BTC) ou informe a cotação à mão.";
        }

        return texto;
    }
}
