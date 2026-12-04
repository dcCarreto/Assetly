using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Liga um veículo à tabela FIPE — pelo código (está no site da FIPE e no documento de alguns seguros) ou escolhendo
/// marca, modelo e ano — e usa o valor como valor atual do bem. Depois, "Obter agora" (ou o automático) atualiza todo mês.</summary>
internal static class TabelaFipeDialogo
{
    internal static void Mostrar(ContextoAplicacao contexto, BemId bem, string nomeBem, int? anoModelo)
    {
        if (!ServicosOnlineApoio.AceitarAviso(contexto, ServicoOnline.Fipe))
        {
            return;
        }

        var consultas = contexto.ServicosOnline();
        var atual = contexto.RepositorioFipe.Listar().FirstOrDefault(v => v.Bem == bem);
        var recursos = Application.Current.Resources;
        var tipo = Combo(atual?.Tipo ?? TipoVeiculoFipe.Carro);
        var codigo = CampoTexto("Ex.: 001004-9", atual?.CodigoFipe, Entrada.CodigoFipe);
        var marca = Lista();
        var modelo = Lista();
        var ano = Lista();
        var previa = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)recursos["TextBody"], FontWeight = FontWeights.SemiBold };
        var situacao = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)recursos["TextSecondary"],
            Text = atual is null ? "Este veículo ainda não está ligado à FIPE."
                : $"Ligado a: {atual.Descricao} ({atual.CodigoFipe}) — {(atual.Valor is { } v ? Formatador.Valor(v, "BRL") : "—")} em {atual.MesReferencia}."
        };
        string? codigoEscolhido = atual?.CodigoFipe;
        var carregando = false;

        TipoVeiculoFipe Tipo() => ValorEnum<TipoVeiculoFipe>(tipo);
        string? Valor(ComboBox combo) => (combo.SelectedItem as ItemValor<string>)?.Valor;
        void Preencher(ComboBox combo, IReadOnlyList<OpcaoFipe> opcoes, Func<OpcaoFipe, bool>? escolher = null)
        {
            carregando = true;
            var itens = opcoes.Select(o => new ItemValor<string>(o.Codigo, o.Nome)).ToList();
            combo.ItemsSource = itens;
            combo.SelectedItem = escolher is null ? null : itens.FirstOrDefault(i => escolher(new OpcaoFipe(i.Valor, i.Texto)));
            carregando = false;
        }

        // O ano/combustível do veículo já escolhido quando o ano-modelo da ficha bate.
        bool DoAno(OpcaoFipe opcao) => anoModelo is { } a && opcao.Codigo.StartsWith(a.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        void MostrarPreco(PrecoFipe? preco)
        {
            codigoEscolhido = preco?.CodigoFipe ?? codigoEscolhido;
            previa.Text = preco is null ? string.Empty
                : $"{preco.Marca} {preco.Modelo} {preco.AnoModelo} {preco.Combustivel}: {Formatador.Valor(preco.Valor, "BRL")} ({preco.MesReferencia}) · código {preco.CodigoFipe}";
        }

        void Executar(Action acao) => AcoesApoio.ExecutarComTratamento(acao);

        tipo.SelectionChanged += (_, _) => Executar(() =>
        {
            Preencher(marca, ServicosOnlineApoio.Consultar(async () => (IReadOnlyList<OpcaoFipe>?)await consultas.MarcasFipe(Tipo()).ConfigureAwait(false)) ?? []);
            Preencher(modelo, []);
            Preencher(ano, []);
        });
        marca.SelectionChanged += (_, _) => Executar(() =>
        {
            if (carregando || Valor(marca) is not { } m)
            {
                return;
            }

            Preencher(modelo, ServicosOnlineApoio.Consultar(async () => (IReadOnlyList<OpcaoFipe>?)await consultas.ModelosFipe(Tipo(), m).ConfigureAwait(false)) ?? []);
            Preencher(ano, []);
        });
        modelo.SelectionChanged += (_, _) => Executar(() =>
        {
            if (carregando || Valor(marca) is not { } m || Valor(modelo) is not { } mo)
            {
                return;
            }

            Preencher(ano, ServicosOnlineApoio.Consultar(async () => (IReadOnlyList<OpcaoFipe>?)await consultas.AnosFipe(Tipo(), m, mo).ConfigureAwait(false)) ?? [], DoAno);
            if (ano.SelectedItem is not null)
            {
                MostrarPreco(PrecoEscolhido());
            }
        });
        ano.SelectionChanged += (_, _) => Executar(() =>
        {
            if (!carregando && ano.SelectedItem is not null)
            {
                MostrarPreco(PrecoEscolhido());
            }
        });

        PrecoFipe? PrecoEscolhido()
        {
            var anoEscolhido = Valor(ano) ?? throw new ArgumentException("escolha o ano.");
            return Valor(marca) is { } m && Valor(modelo) is { } mo
                ? ServicosOnlineApoio.Consultar(() => consultas.PrecoFipeModelo(Tipo(), m, mo, anoEscolhido))
                : ServicosOnlineApoio.Consultar(() => consultas.PrecoFipe(Tipo(), codigo.Text.Trim(), anoEscolhido));
        }

        var buscarCodigo = ServicosOnlineApoio.CampoComBotao(codigo, "Buscar anos", "Lista os anos e combustíveis desse código FIPE", () =>
        {
            Preencher(marca, []);
            Preencher(modelo, []);
            Preencher(ano, ServicosOnlineApoio.Consultar(async () => (IReadOnlyList<OpcaoFipe>?)await consultas.AnosPorCodigoFipe(Tipo(), codigo.Text.Trim()).ConfigureAwait(false)) ?? [],
                DoAno);
            if (ano.Items.Count == 0)
            {
                throw new InvalidOperationException("a tabela FIPE não tem esse código. Confira (formato 000000-0).");
            }

            if (ano.SelectedItem is not null)
            {
                MostrarPreco(PrecoEscolhido());
            }
        });

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Situação", situacao, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Tipo de veículo", tipo);
        AdicionarCampo(grade, 1, 1, "Código FIPE (se souber)", buscarCodigo);
        AdicionarCampo(grade, 2, 0, "Ou escolha a marca", marca);
        AdicionarCampo(grade, 2, 1, "Modelo", modelo);
        AdicionarCampo(grade, 3, 0, "Ano e combustível *", ano);
        AdicionarCampo(grade, 4, 0, "Valor na tabela", previa, ocupaLinhaToda: true);

        // Lista de marcas carregada ao abrir (só se não houver código já ligado).
        if (atual is null)
        {
            Executar(() => Preencher(marca, ServicosOnlineApoio.Consultar(async () => (IReadOnlyList<OpcaoFipe>?)await consultas.MarcasFipe(Tipo()).ConfigureAwait(false)) ?? []));
        }

        var salvou = MostrarFormulario($"Tabela FIPE: {nomeBem}", grade, () =>
        {
            var anoEscolhido = Valor(ano) ?? throw new ArgumentException("escolha o ano e o combustível.");
            var preco = PrecoEscolhido() ?? throw new InvalidOperationException("a tabela FIPE não tem esse veículo nesse ano.");
            ServicosOnlineApoio.Consultar(() => consultas.VincularFipeAsync(bem, Tipo(), preco.CodigoFipe, anoEscolhido, DateTimeOffset.Now, CancellationToken.None)!);
        }, 700, "Usar o valor da FIPE");

        if (salvou)
        {
            contexto.NotificarAlteracao();
        }
    }

    private static ComboBox Lista() => ApoioFichas.ComboItens(new List<ItemValor<string>>());
}
