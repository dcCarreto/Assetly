using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Linha editável da prévia: marcar para importar e trocar a categoria.</summary>
internal sealed class LinhaPreviaExtrato(ItemImportacao item)
{
    public bool Importar { get; set; } = item.Situacao == SituacaoImportacao.Nova;
    public string Data { get; } = Formatador.Data(item.Linha.Data);
    public string Descricao { get; } = item.Linha.Descricao;
    public string Valor { get; } = Formatador.Valor(item.Linha.Valor, ApoioFichas.MoedaPadrao);
    public string Situacao { get; } = item.Situacao switch
    {
        SituacaoImportacao.JaImportada => "Já importado",
        SituacaoImportacao.PossivelDuplicada => "Parece já lançado",
        _ => "Novo"
    };

    public CategoriaId? Categoria { get; set; } = item.Categoria;
    public ItemImportacao Item { get; } = item;
}

/// <summary>Importar extrato (OFX ou CSV): escolhe o arquivo e a conta, confere a prévia (o que é novo, o que já foi importado,
/// o que parece já ter sido digitado) e as categorias sugeridas, e importa as linhas marcadas.</summary>
internal static class ImportacaoExtratoDialogo
{
    internal static void Mostrar(ContextoAplicacao contexto)
    {
        var arquivo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Extrato do banco ou do cartão",
            CheckFileExists = true,
            // O extrato baixado do banco cai em Downloads; sem isto a janela abria na pasta de trabalho do processo (System32).
            InitialDirectory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Filter = "Extratos (*.ofx;*.qfx;*.csv;*.txt)|*.ofx;*.qfx;*.csv;*.txt|Todos os arquivos|*.*"
        };
        if (arquivo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var descartadas = new List<string>();
        var linhas = LeitorExtrato.Ler(arquivo.FileName, File.ReadAllBytes(arquivo.FileName), descartadas);
        var foraDaPrevia = descartadas.Count == 0 ? string.Empty
            : $"\n{descartadas.Count} linha(s) com data ou valor que não reconheci ficaram de fora (lance à mão se forem movimentos): "
              + string.Join(" · ", descartadas.Take(3).Select(l => $"“{(l.Length > 60 ? l[..60] + "…" : l)}”")) + (descartadas.Count > 3 ? " …" : string.Empty);
        var recursos = Application.Current.Resources;
        var conta = ComboContas(contexto, contexto.RepositorioConfiguracaoFinanceira.Obter().ContaPadrao);
        var resumo = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)recursos["TextSecondary"], Margin = new Thickness(0, 8, 0, 8) };
        var grade = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, Height = 380, HeadersVisibility = DataGridHeadersVisibility.Column };
        TabelaApoio.AplicarEstiloBase(grade);
        grade.IsReadOnly = false;
        var todas = contexto.RepositorioCategoria.Listar();
        var nomes = NomesCategorias(todas);
        var categorias = todas.Where(c => !c.Oculta)
            .Select(c => new ItemValor<CategoriaId?>(c.Id, $"{nomes(c.Id)}{(c.Tipo == TipoCategoria.Receita ? " (receita)" : string.Empty)}"))
            .OrderBy(i => i.Texto, StringComparer.CurrentCulture).Prepend(new ItemValor<CategoriaId?>(null, "(sem categoria)")).ToList();
        grade.Columns.Add(new DataGridCheckBoxColumn { Header = "Importar", Binding = new Binding(nameof(LinhaPreviaExtrato.Importar)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 70 });
        grade.Columns.Add(new DataGridTextColumn { Header = "Data", Binding = new Binding(nameof(LinhaPreviaExtrato.Data)), IsReadOnly = true, Width = 104 });
        grade.Columns.Add(new DataGridTextColumn { Header = "Descrição", Binding = new Binding(nameof(LinhaPreviaExtrato.Descricao)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grade.Columns.Add(new DataGridTextColumn { Header = "Valor", Binding = new Binding(nameof(LinhaPreviaExtrato.Valor)), IsReadOnly = true, Width = 110 });
        grade.Columns.Add(new DataGridComboBoxColumn
        {
            Header = "Categoria",
            ItemsSource = categorias,
            DisplayMemberPath = nameof(ItemValor<CategoriaId?>.Texto),
            SelectedValuePath = nameof(ItemValor<CategoriaId?>.Valor),
            SelectedValueBinding = new Binding(nameof(LinhaPreviaExtrato.Categoria)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = 210
        });
        grade.Columns.Add(new DataGridTextColumn { Header = "Situação", Binding = new Binding(nameof(LinhaPreviaExtrato.Situacao)), IsReadOnly = true, Width = 120 });

        List<LinhaPreviaExtrato> previa = [];
        void Recalcular()
        {
            var id = ContaObrigatoria(conta, "escolha a conta do extrato.");
            previa = contexto.ImportarExtrato().Previa(id, linhas).Select(i => new LinhaPreviaExtrato(i)).ToList();
            grade.ItemsSource = previa;
            var novas = previa.Count(l => l.Item.Situacao == SituacaoImportacao.Nova);
            var repetidas = previa.Count(l => l.Item.Situacao == SituacaoImportacao.PossivelDuplicada);
            var categorizadas = previa.Count(l => l.Categoria is not null);
            resumo.Text = $"{Path.GetFileName(arquivo.FileName)}: {previa.Count} lançamento(s) — {novas} novo(s), {previa.Count - novas - repetidas} já importado(s), "
                          + $"{repetidas} parecem já lançados (desmarcados; confira). {categorizadas} com categoria sugerida pelas regras ou pelo histórico.{foraDaPrevia}";
        }

        conta.SelectionChanged += (_, _) => AcoesApoio.ExecutarComTratamento(Recalcular);
        Recalcular();

        var janela = new Window
        {
            Title = "Importar extrato",
            Width = 900,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = Posicao(),
            Owner = DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        var importar = new Button { Content = "Importar marcados", Style = (Style)recursos["BotaoPrimarioStyle"], MinWidth = 140 };
        importar.Click += (_, _) => AcoesApoio.ExecutarComTratamento(() =>
        {
            grade.CommitEdit(DataGridEditingUnit.Row, true);
            var marcados = previa.Where(l => l.Importar).Select(l => new ItemParaImportar(l.Item.Linha, l.Categoria, l.Item.Titular)).ToList();
            if (marcados.Count == 0)
            {
                throw new InvalidOperationException("marque ao menos um lançamento para importar.");
            }

            var importados = contexto.ImportarExtrato().Importar(ContaObrigatoria(conta, "escolha a conta do extrato."), marcados);
            contexto.NotificarAlteracao();
            janela.Close();
            MostrarInformacao("Extrato importado", $"{importados} lançamento(s) importado(s) como pagos na data do extrato. Importar o mesmo arquivo de novo não duplica.");
        });
        var cancelar = AcoesApoio.BotaoSecundario("Cancelar", janela.Close);
        var botoes = UiApoio.Linha(8, cancelar, importar);
        botoes.HorizontalAlignment = HorizontalAlignment.Right;
        var rodape = new Border
        {
            Background = (Brush)recursos["TableFooterBg"],
            BorderBrush = (Brush)recursos["CardBorder"],
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 12, 16, 12),
            Child = botoes
        };
        var topo = new Grid();
        AdicionarCampo(topo, 0, 0, "Conta ou cartão do extrato *", conta);
        DockPanel.SetDock(rodape, Dock.Bottom);
        var raiz = new DockPanel();
        raiz.Children.Add(rodape);
        raiz.Children.Add(new Border { Padding = new Thickness(18, 16, 18, 16), Child = UiApoio.Coluna(0, topo, resumo, grade) });
        JanelaEscura.PrepararDialogo(janela, "Importar extrato", raiz);
        ExibirModal(janela);
    }

    /// <summary>Regras de categorização: "descrição contém UBER → Transporte por aplicativo".</summary>
    internal static void Regras(ContextoAplicacao contexto)
    {
        var recursos = Application.Current.Resources;
        var lista = new ListBox { Height = 220, Style = (Style)recursos["ListaArquivosStyle"] };
        var nomes = NomesCategorias(contexto.RepositorioCategoria.Listar());
        void Recarregar() => lista.ItemsSource = contexto.ImportarExtrato().Regras()
            .Select(r => new ItemValor<RegraCategorizacao>(r, $"contém \"{r.Contem}\" → {nomes(r.CategoriaId)}")).ToList();
        Recarregar();

        var texto = CampoTexto("Ex.: UBER, IFOOD, POSTO SHELL", null);
        var categoria = ComboCategorias(contexto, TipoCategoria.Despesa, null);
        var receita = CaixaMarcacao("É uma entrada (receita)", false);
        receita.Click += (_, _) => PreencherCategorias(categoria, contexto, receita.IsChecked == true ? TipoCategoria.Receita : TipoCategoria.Despesa, null);
        var adicionar = AcoesApoio.BotaoSecundario("Adicionar regra", () =>
        {
            contexto.ImportarExtrato().CriarRegra(texto.Text, CategoriaEscolhida(categoria) ?? throw new ArgumentException("escolha a categoria."), null);
            texto.Text = string.Empty;
            Recarregar();
        });
        var remover = AcoesApoio.BotaoPerigo("Remover selecionada", () =>
        {
            var regra = (lista.SelectedItem as ItemValor<RegraCategorizacao>)?.Valor ?? throw new InvalidOperationException("selecione uma regra.");
            contexto.ImportarExtrato().ExcluirRegra(regra.Id);
            Recarregar();
        });

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Regras (a de texto mais longo vale primeiro)", lista, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Descrição contém", texto);
        AdicionarCampo(grade, 1, 1, "Vai para a categoria", categoria);
        AdicionarCampo(grade, 2, 0, "Tipo", receita);
        AdicionarCampo(grade, 3, 0, "Ações", UiApoio.Linha(8, adicionar, remover), ocupaLinhaToda: true);
        MostrarFormulario("Regras de importação", grade, () => { }, 640, "Fechar");
    }
}
