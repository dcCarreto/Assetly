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
    internal static void ObterSeDevida(ContextoAplicacao contexto)
    {
        if (!contexto.ObterCotacoes().Devida(DateTimeOffset.Now))
        {
            return;
        }

        OperacaoEmSegundoPlano.Silenciosa(() =>
        {
            try
            {
                return contexto.ObterCotacoes().ExecutarAsync(DateTimeOffset.Now, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception excecao) when (excecao is System.Net.Http.HttpRequestException or TaskCanceledException)
            {
                // Sem internet agora: tenta de novo no próximo ciclo.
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
