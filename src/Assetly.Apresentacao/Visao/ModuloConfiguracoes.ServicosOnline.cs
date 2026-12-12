using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Servico;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloConfiguracoes
{
    /// <summary>
    /// Todos os lugares onde o Assetly busca informação fora do computador: para cada um, o que é enviado, a opção de buscar
    /// sozinho (desligada por padrão; ligar pede o aviso de privacidade na primeira vez) e, nos periódicos, o botão para buscar
    /// agora. As atualizações do programa ficam em "Versão e atualizações".
    /// </summary>
    private Border GrupoServicosOnline()
    {
        Border Servico(string titulo, string automatico, string envia, bool ligado, Func<bool, bool> definir, Func<string> estado, Action<Action>? buscarAgora)
        {
            var ajuda = Ajuda(string.Empty);
            var interruptor = Interruptor(titulo, ligado);
            interruptor.Click += (_, _) => ExecutarComTratamento(() =>
            {
                if (!definir(interruptor.IsChecked == true))
                {
                    interruptor.IsChecked = false;
                }

                Refrescar();
            });
            _refrescar.Add(() => ajuda.Text = $"{automatico}. {envia}\n{estado()}");
            if (buscarAgora is null)
            {
                return LinhaAjuste(titulo, ajuda, interruptor);
            }

            var buscar = BotaoSecundario("Buscar agora", () => buscarAgora(Refrescar));
            return LinhaAjuste(titulo, ajuda, buscar, interruptor);
        }

        var financeira = _contexto.RepositorioConfiguracaoFinanceira;
        string EstadoCotacoes() => (financeira.Obter().CotacoesAtualizadasEm is { } em
            ? $"Última atualização: {Formatador.DataHora(em.LocalDateTime)}." : "Ainda não buscadas neste computador.")
            + (CotacoesApoio.UltimaFalha is { } falha
                ? $" A busca automática falhou em {Formatador.DataHora(falha.Em.LocalDateTime)} ({falha.Motivo}); as cotações anteriores continuam valendo e ela tenta de novo em 1 hora."
                : string.Empty);
        var linhas = new List<UIElement>
        {
            Servico("Cotações e índices", $"Quando ligado, busca ao abrir e a cada {Aplicacao.Financeiro.ObterCotacoes.IntervaloHoras} horas",
                "Envia só os códigos dos investimentos (ex.: PETR4) e as séries do Banco Central (CDI, Selic, IPCA).",
                financeira.Obter().CotacoesAutomaticas,
                ligar =>
                {
                    if (ligar && !CotacoesApoio.AceitarAviso(_contexto))
                    {
                        return false;
                    }

                    financeira.Salvar(financeira.Obter() with { CotacoesAutomaticas = ligar });
                    if (ligar)
                    {
                        CotacoesApoio.ObterSeDevida(_contexto);
                    }

                    return true;
                }, EstadoCotacoes, depois =>
                {
                    CotacoesApoio.ObterAgora(_contexto);
                    depois();
                })
        };

        foreach (var (servico, titulo, automatico, envia) in new[]
        {
            (ServicoOnline.Fipe, "Tabela FIPE", "Quando ligado, atualiza todo mês o valor dos veículos ligados à FIPE", "Envia só marca, modelo, código FIPE e ano do veículo."),
            (ServicoOnline.Cep, "Endereço pelo CEP", "Quando ligado, preenche o endereço ao terminar de digitar o CEP", "Envia só o CEP digitado. O botão \"Buscar\" fica ao lado do CEP."),
            (ServicoOnline.Cnpj, "Empresa pelo CNPJ", "Quando ligado, preenche o nome ao terminar de digitar o CNPJ", "Envia só o CNPJ digitado. O botão \"Buscar\" fica ao lado do CNPJ."),
            (ServicoOnline.Cambio, "Câmbio", "Quando ligado, atualiza o câmbio uma vez por dia", "Envia só os códigos das moedas (USD, EUR…)."),
            (ServicoOnline.Feriados, "Feriados nacionais", "Quando ligado, busca os feriados deste ano e do próximo", "Envia só o ano.")
        })
        {
            string Estado()
            {
                var configuracao = _contexto.ServicosOnline().Configuracao(servico);
                var texto = configuracao.AtualizadoEm is { } em ? $"Última consulta: {Formatador.DataHora(em.LocalDateTime)}." : "Ainda não consultado neste computador.";
                return configuracao.ComFalha
                    ? $"{texto} Última tentativa falhou em {Formatador.DataHora(configuracao.FalhouEm!.Value.LocalDateTime)}: {configuracao.UltimaFalha}" +
                      (configuracao.Automatico ? " (a busca automática tenta de novo em 1 hora)." : ".")
                    : texto;
            }

            linhas.Add(Servico(titulo, automatico, envia, _contexto.ServicosOnline().Configuracao(servico).Automatico,
                ligar =>
                {
                    if (ligar && !ServicosOnlineApoio.AceitarAviso(_contexto, servico))
                    {
                        return false;
                    }

                    _contexto.ServicosOnline().DefinirAutomatico(servico, ligar);
                    if (ligar)
                    {
                        ServicosOnlineApoio.ObterDevidos(_contexto);
                    }

                    return true;
                }, Estado,
                servico is ServicoOnline.Cep or ServicoOnline.Cnpj ? null : depois => ServicosOnlineApoio.ObterAgora(_contexto, servico, depois)));
        }

        return Grupo("Serviços online", "Tudo desligado por padrão. Quando ligado, o serviço busca sozinho; cada um também tem um botão onde é usado.", [.. linhas]);
    }

    private string EstadoServicos()
    {
        var ligados = (_contexto.RepositorioConfiguracaoFinanceira.Obter().CotacoesAutomaticas ? 1 : 0)
            + new[] { ServicoOnline.Fipe, ServicoOnline.Cep, ServicoOnline.Cnpj, ServicoOnline.Cambio, ServicoOnline.Feriados }
                .Count(s => _contexto.ServicosOnline().Configuracao(s).Automatico);
        return ligados == 0 ? "todos desligados" : Quantos(ligados, "ligado", "ligados");
    }
}
