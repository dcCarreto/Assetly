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
    private Border CardServicosOnline()
    {
        var recursos = Application.Current.Resources;
        var linhas = new List<UIElement>();

        UIElement Servico(string titulo, string declaracao, string textoAutomatico, bool automatico, Func<bool, bool> definir, Func<string> estado,
            Action? obterAgora, string? ondeFica = null)
        {
            var nome = UiApoio.Texto(titulo, 13, FontWeights.SemiBold, (Brush)recursos["TextTitle"]);
            var caixa = CaixaMarcacao(textoAutomatico, automatico);
            var situacao = UiApoio.Texto(estado(), 11.5, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
            caixa.Click += (_, _) => ExecutarComTratamento(() =>
            {
                if (!definir(caixa.IsChecked == true))
                {
                    caixa.IsChecked = false;
                }

                situacao.Text = estado();
            });
            var nota = UiApoio.Texto(declaracao, 11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
            nota.TextWrapping = TextWrapping.Wrap;
            var itens = new List<UIElement> { nome, caixa, situacao };
            if (obterAgora is not null)
            {
                var botao = BotaoSecundario("Obter agora", () =>
                {
                    obterAgora();
                    situacao.Text = estado();
                });
                botao.HorizontalAlignment = HorizontalAlignment.Left;
                itens.Add(botao);
            }
            else if (ondeFica is not null)
            {
                itens.Add(UiApoio.Texto(ondeFica, 11.5, FontWeights.Normal, (Brush)recursos["TextSecondary"]));
            }

            itens.Add(nota);
            var bloco = UiApoio.Coluna(6, itens.ToArray());
            bloco.Margin = new Thickness(0, 0, 0, 8);
            return bloco;
        }

        // Cotações e índices (guardados com o financeiro).
        string EstadoCotacoes() => (_contexto.RepositorioConfiguracaoFinanceira.Obter().CotacoesAtualizadasEm is { } em
            ? $"Última atualização: {Formatador.DataHora(em.LocalDateTime)}." : "Ainda não obtidas neste computador.")
            + (CotacoesApoio.UltimaFalha is { } falha
                ? $" A busca automática falhou em {Formatador.DataHora(falha.Em.LocalDateTime)} ({falha.Motivo}); as cotações anteriores continuam valendo e ela tenta de novo em 1 hora."
                : string.Empty);
        linhas.Add(Servico("Cotações e índices (investimentos)", _contexto.DeclaracaoCotacoes,
            $"Obter cotações e índices automaticamente (ao abrir e a cada {Aplicacao.Financeiro.ObterCotacoes.IntervaloHoras} horas)",
            _contexto.RepositorioConfiguracaoFinanceira.Obter().CotacoesAutomaticas,
            ligar =>
            {
                if (ligar && !CotacoesApoio.AceitarAviso(_contexto))
                {
                    return false;
                }

                _contexto.RepositorioConfiguracaoFinanceira.Salvar(_contexto.RepositorioConfiguracaoFinanceira.Obter() with { CotacoesAutomaticas = ligar });
                if (ligar)
                {
                    CotacoesApoio.ObterSeDevida(_contexto);
                }

                return true;
            }, EstadoCotacoes, () => CotacoesApoio.ObterAgora(_contexto)));

        var servicos = _contexto.ServicosOnline();
        foreach (var servico in new[] { ServicoOnline.Cambio, ServicoOnline.Fipe, ServicoOnline.Feriados, ServicoOnline.Cep, ServicoOnline.Cnpj })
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
            linhas.Add(Servico(ServicosOnlineApoio.Nome(servico), servicos.Declaracao(servico), ServicosOnlineApoio.TextoAutomatico(servico),
                servicos.Configuracao(servico).Automatico,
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
                servico is ServicoOnline.Cep or ServicoOnline.Cnpj ? null : () => ServicosOnlineApoio.ObterAgora(_contexto, servico),
                servico == ServicoOnline.Cep ? "O botão \"Buscar\" fica ao lado do CEP, no cadastro do imóvel."
                    : servico == ServicoOnline.Cnpj ? "O botão \"Buscar\" fica ao lado do CNPJ (gastos de saúde e investimentos)." : null));
        }

        var resumo = UiApoio.Texto("Tudo desligado por padrão: o Assetly só acessa a internet quando você clica num botão de consulta ou liga a opção automática aqui.",
            12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
        resumo.TextWrapping = TextWrapping.Wrap;
        linhas.Insert(0, resumo);
        return CardConfiguracao("Serviços online", "O que o Assetly pode buscar na internet: cotações, câmbio, FIPE, feriados, CEP e CNPJ. Tudo desligado por padrão.", UiApoio.Coluna(12, linhas.ToArray()));
    }
}
