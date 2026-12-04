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
    /// <summary>Bandeja + iniciar com o Windows (para as notificações funcionarem com a janela fechada) e PIN de abertura.</summary>
    /// <summary>
    /// Todos os lugares onde o Assetly busca informação fora do computador: para cada um, o que é enviado e a quem, a opção de
    /// buscar sozinho (liga e desliga a qualquer momento; desligada por padrão) e o botão para buscar agora. As atualizações do
    /// programa ficam no card "Versão e atualizações".
    /// </summary>
    /// <summary>Com quantos dias de antecedência cada vencimento vira aviso (no Painel, em Alertas e nas notificações).</summary>
    private Border CardAvisos()
    {
        var recursos = Application.Current.Resources;
        var atual = Dominio.Compartilhado.Antecedencias.Atual;
        var campos = new (string Rotulo, TextBox Campo)[]
        {
            ("Garantias", CampoDias(atual.Garantias)),
            ("Manutenções agendadas", CampoDias(atual.Manutencoes)),
            ("Contas de veículos e imóveis", CampoDias(atual.ContasDeBens)),
            ("Licenciamento e seguro do veículo", CampoDias(atual.LicenciamentoESeguroVeiculo)),
            ("Revisão do veículo", CampoDias(atual.RevisaoVeiculo)),
            ("Seguro do imóvel", CampoDias(atual.SeguroImovel)),
            ("Fim do contrato de aluguel", CampoDias(atual.ContratoAluguel)),
            ("Convênios de saúde", CampoDias(atual.Convenios)),
            ("Documentos com validade", CampoDias(atual.Documentos)),
            ("Contas e faturas (Finanças)", CampoDias(atual.Financeiro))
        };
        var grade = GradeFormulario();
        for (var i = 0; i < campos.Length; i++)
        {
            AdicionarCampo(grade, i / 2, i % 2, $"{campos[i].Rotulo} (dias)", campos[i].Campo);
        }

        int Dias(int indice) => InteiroOpcional(campos[indice].Campo.Text, campos[indice].Rotulo) ?? throw new ArgumentException($"informe os dias de \"{campos[indice].Rotulo}\".");
        var salvar = BotaoSecundario("Salvar avisos", () =>
        {
            _contexto.DefinirAntecedencias().Executar(new Dominio.Compartilhado.AntecedenciaAvisos(Dias(0), Dias(1), Dias(2), Dias(3), Dias(4), Dias(5), Dias(6), Dias(7), Dias(8), Dias(9)));
            _contexto.NotificarAlteracao();
            MostrarInformacao("Avisos", "Antecedências salvas. Os alertas foram refeitos com elas.");
        });
        var padrao = BotaoSecundario("Voltar ao padrão", () =>
        {
            var inicial = new Dominio.Compartilhado.AntecedenciaAvisos();
            var valores = new[] { inicial.Garantias, inicial.Manutencoes, inicial.ContasDeBens, inicial.LicenciamentoESeguroVeiculo, inicial.RevisaoVeiculo,
                inicial.SeguroImovel, inicial.ContratoAluguel, inicial.Convenios, inicial.Documentos, inicial.Financeiro };
            for (var i = 0; i < campos.Length; i++)
            {
                campos[i].Campo.Text = valores[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        });
        var botoes = UiApoio.Linha(8, salvar, padrao);
        botoes.HorizontalAlignment = HorizontalAlignment.Left;
        var nota = UiApoio.Texto("Quantos dias antes de vencer cada item passa a aparecer em \"O que fazer agora\", em Alertas e nas notificações. 0 = só quando vencer.",
            11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
        nota.TextWrapping = TextWrapping.Wrap;
        return CardConfiguracao("Avisos de vencimento", "Quantos dias antes de cada prazo o Assetly começa a avisar.", UiApoio.Coluna(10, nota, grade, botoes));
    }

    private static TextBox CampoDias(int dias) => CampoTexto("dias", dias.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
