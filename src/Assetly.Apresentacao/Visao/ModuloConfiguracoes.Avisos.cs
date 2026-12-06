using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Assetly.Dominio.Compartilhado;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloConfiguracoes
{
    private sealed record OpcaoDias(int Dias)
    {
        public override string ToString() => TextoDias(Dias);
    }

    private static string TextoDias(int dias) => dias switch
    {
        0 => "No dia",
        1 => "1 dia antes",
        _ => $"{dias} dias antes"
    };

    /// <summary>Com quantos dias de antecedência cada vencimento vira aviso (no Painel, em Alertas e nas notificações): os dois
    /// grupos mais usados numa lista cada; o resto em "Outros prazos", com um campo por tipo.</summary>
    private Border GrupoAvisos()
    {
        var carregando = false;
        var garantias = Lista(new ComboBox { Style = (Style)Recursos["ComboDialogoStyle"] }, "Aviso de garantias, documentos e convênios");
        var financeiro = Lista(new ComboBox { Style = (Style)Recursos["ComboDialogoStyle"] }, "Aviso de contas, faturas e parcelas");
        var diferentes = Ajuda(string.Empty);

        void Preencher(ComboBox combo, int atual)
        {
            var opcoes = new[] { 0, 3, 7, 15, 30, 60, 90 }.Append(atual).Distinct().Order().Select(d => new OpcaoDias(d)).ToList();
            combo.ItemsSource = opcoes;
            combo.SelectedItem = opcoes.First(o => o.Dias == atual);
        }

        void Carregar()
        {
            carregando = true;
            var atual = Antecedencias.Atual;
            Preencher(garantias, atual.Garantias);
            Preencher(financeiro, atual.Financeiro);
            var mesmos = atual.Garantias == atual.Documentos && atual.Garantias == atual.Convenios;
            diferentes.Text = mesmos ? string.Empty : $"Hoje: garantias {atual.Garantias}, documentos {atual.Documentos} e convênios {atual.Convenios} dias.";
            diferentes.Visibility = mesmos ? Visibility.Collapsed : Visibility.Visible;
            carregando = false;
        }

        void Definir(Func<AntecedenciaAvisos, AntecedenciaAvisos> mudar)
        {
            if (carregando)
            {
                return;
            }

            ExecutarComTratamento(() =>
            {
                _contexto.DefinirAntecedencias().Executar(mudar(Antecedencias.Atual));
                _contexto.NotificarAlteracao();
            });
            Carregar();
            Refrescar();
        }

        garantias.SelectionChanged += (_, _) =>
        {
            if (garantias.SelectedItem is OpcaoDias opcao)
            {
                Definir(a => a with { Garantias = opcao.Dias, Documentos = opcao.Dias, Convenios = opcao.Dias });
            }
        };
        financeiro.SelectionChanged += (_, _) =>
        {
            if (financeiro.SelectedItem is OpcaoDias opcao)
            {
                Definir(a => a with { Financeiro = opcao.Dias });
            }
        };
        Carregar();

        var outros = BotaoAbrir("Ajustar…", "Outros prazos", () =>
        {
            AbrirSecao("Avisos de vencimento", ConteudoAvisos());
            Carregar();
            Refrescar();
        });

        return Grupo("Avisos de vencimento", "Quantos dias antes de vencer um prazo passa a aparecer no Painel, em Alertas e nas notificações.",
            LinhaAjuste("Garantias, documentos e convênios", diferentes, garantias),
            LinhaAjuste("Contas, faturas e parcelas", Ajuda("Lançamentos e faturas de Finanças."), financeiro),
            LinhaAjuste("Outros prazos", Ajuda("Manutenções, contas de veículos e imóveis, licenciamento, revisão, seguro e aluguel."), outros));
    }

    /// <summary>Todos os prazos, um campo por tipo, na janela de "Outros prazos".</summary>
    private FrameworkElement ConteudoAvisos()
    {
        var atual = Antecedencias.Atual;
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
            _contexto.DefinirAntecedencias().Executar(new AntecedenciaAvisos(Dias(0), Dias(1), Dias(2), Dias(3), Dias(4), Dias(5), Dias(6), Dias(7), Dias(8), Dias(9)));
            _contexto.NotificarAlteracao();
            MostrarInformacao("Avisos", "Antecedências salvas. Os alertas foram refeitos com elas.");
        });
        var padrao = BotaoSecundario("Voltar ao padrão", () =>
        {
            var inicial = new AntecedenciaAvisos();
            var valores = new[] { inicial.Garantias, inicial.Manutencoes, inicial.ContasDeBens, inicial.LicenciamentoESeguroVeiculo, inicial.RevisaoVeiculo,
                inicial.SeguroImovel, inicial.ContratoAluguel, inicial.Convenios, inicial.Documentos, inicial.Financeiro };
            for (var i = 0; i < campos.Length; i++)
            {
                campos[i].Campo.Text = valores[i].ToString(CultureInfo.InvariantCulture);
            }
        });
        var botoes = UiApoio.Linha(8, salvar, padrao);
        botoes.HorizontalAlignment = HorizontalAlignment.Left;
        var nota = Ajuda("Quantos dias antes de vencer cada item passa a aparecer em \"O que fazer agora\", em Alertas e nas notificações. 0 = só quando vencer.");
        return UiApoio.Coluna(10, nota, grade, botoes);
    }

    private static TextBox CampoDias(int dias) => CampoTexto("dias", dias.ToString(CultureInfo.InvariantCulture));
}
