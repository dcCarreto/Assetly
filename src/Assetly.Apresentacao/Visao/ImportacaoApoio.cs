using System.IO;
using System.Windows;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Importação: exportação JSON do próprio Assetly (todos os dados) e planilha CSV de bens (cadastro em massa).</summary>
internal static class ImportacaoApoio
{
    internal static void ImportarJson(ContextoAplicacao contexto)
    {
        var arquivo = Selecionar("Exportação do Assetly (JSON)", "JSON (*.json)|*.json|Todos os arquivos|*.*");
        if (arquivo is null
            || !MostrarConfirmacao("Importar dados",
                "Os registros do arquivo entram no Assetly: os que já existem (mesmo registro de uma exportação anterior) são atualizados com os " +
                "dados do arquivo e os demais são criados. Nada é apagado. Antes, o estado atual é copiado para a pasta de segurança.\n\n" +
                "O JSON não traz os arquivos dos documentos: os que não estiverem neste computador ficam marcados como ausentes.", "Importar"))
        {
            return;
        }

        var json = File.ReadAllText(arquivo);
        OperacaoEmSegundoPlano.ComEspera("Importando os dados…", () =>
        {
            var copia = contexto.CriarCopiaSeguranca();
            return (Resultado: contexto.ImportarDados().Executar(json), Copia: copia);
        }, saida =>
        {
            contexto.NotificarAlteracao();
            var r = saida.Resultado;
            MostrarInformacao("Importação concluída",
                $"{r.Bens} bem(ns) e {r.Registros} outro(s) registro(s) importados." +
                (r.Ignorados > 0 ? $"\n{r.Ignorados} registro(s) ligados a um bem que não está no arquivo foram ignorados." : string.Empty) +
                (r.DocumentosSemArquivo > 0 ? $"\n{r.DocumentosSemArquivo} documento(s) estão sem o arquivo neste computador (marcados como ausentes)." : string.Empty) +
                $"\n\nO estado anterior foi guardado em:\n{saida.Copia}");
        });
    }

    internal static void ImportarCsvBens(ContextoAplicacao contexto)
    {
        MostrarInformacao("Importar planilha de bens",
            "A primeira linha precisa ter os nomes das colunas. Só \"Nome\" é obrigatória; as demais são opcionais:\n\n" +
            "Tipo · Status · Data de compra · Preço · Moeda · Marca · Modelo · Número de série · Loja · Localização · Valor atual · Responsável · Observações\n\n" +
            "Datas em dd/mm/aaaa e valores como 1.234,56. Separador \";\" (Excel) ou \",\". O CSV exportado pela tabela de Bens também serve. " +
            "Se alguma linha tiver erro, nada é importado e a lista de problemas aparece.");
        var arquivo = Selecionar("Planilha de bens (CSV)", "Planilha CSV (*.csv)|*.csv|Texto (*.txt)|*.txt|Todos os arquivos|*.*");
        if (arquivo is null)
        {
            return;
        }

        var resultado = contexto.ImportarBensCsv().Executar(LerTexto(arquivo));
        contexto.NotificarAlteracao();
        MostrarInformacao("Importação concluída", $"{resultado.Criados} bem(ns) cadastrado(s)." +
            (resultado.JaCadastrados > 0 ? $"\n{resultado.JaCadastrados} linha(s) iguais a bens já cadastrados foram puladas." : string.Empty));
    }

    /// <summary>XML da nota fiscal eletrônica (o que a loja manda por e-mail): escolhe os produtos que viram bens, confere nome
    /// e tipo, e o XML é anexado a cada um como nota fiscal.</summary>
    internal static void ImportarNotaXml(ContextoAplicacao contexto)
    {
        var arquivo = Selecionar("XML da nota fiscal eletrônica", "Nota fiscal eletrônica (*.xml)|*.xml|Todos os arquivos|*.*");
        if (arquivo is null)
        {
            return;
        }

        var importar = contexto.ImportarNotaFiscalXml();
        var nota = Aplicacao.CasoDeUso.ImportarNotaFiscalXml.Ler(arquivo);
        if (importar.JaImportada(nota)
            && !MostrarConfirmacao("Nota já importada", "Uma nota com essa chave de acesso já está no Assetly. Importar de novo cria bens repetidos. Continuar?", "Importar mesmo assim"))
        {
            return;
        }

        var recursos = Application.Current.Resources;
        var linhas = new List<(System.Windows.Controls.CheckBox Usar, System.Windows.Controls.TextBox Nome, System.Windows.Controls.ComboBox Tipo, int Indice)>();
        var lista = new System.Windows.Controls.StackPanel();
        foreach (var item in nota.Itens)
        {
            var usar = CaixaMarcacao($"{Formatador.Dinheiro(Dominio.Compartilhado.Dinheiro.De(item.Valor, "BRL"))}" +
                (item.Quantidade > 1 ? $" · {item.Quantidade:0.##} {item.Unidade}" : string.Empty), true);
            var nome = CampoTexto("Nome do bem", item.Descricao.Length > NomeMaximo ? item.Descricao[..NomeMaximo] : item.Descricao);
            System.Windows.Automation.AutomationProperties.SetName(nome, $"Nome do produto {item.Indice + 1}");
            var tipo = Combo(Aplicacao.CasoDeUso.ImportarNotaFiscalXml.SugerirTipo(item.Descricao));
            System.Windows.Automation.AutomationProperties.SetName(tipo, $"Tipo do produto {item.Indice + 1}");
            tipo.Width = 170;
            var grade = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 8) };
            grade.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(150) });
            grade.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grade.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            System.Windows.Controls.Grid.SetColumn(nome, 1);
            System.Windows.Controls.Grid.SetColumn(tipo, 2);
            nome.Margin = new Thickness(8, 0, 8, 0);
            usar.VerticalAlignment = VerticalAlignment.Center;
            grade.Children.Add(usar);
            grade.Children.Add(nome);
            grade.Children.Add(tipo);
            lista.Children.Add(grade);
            linhas.Add((usar, nome, tipo, item.Indice));
        }

        var rolagem = new System.Windows.Controls.ScrollViewer { Content = lista, MaxHeight = 320, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto };
        var resumo = UiApoio.Texto($"{nota.Emitente} · emitida em {Formatador.Data(nota.Emissao)} · total {Formatador.Dinheiro(Dominio.Compartilhado.Dinheiro.De(nota.ValorTotal, "BRL"))}. " +
            "Desmarque o que não é um bem para acompanhar (pilhas, cabos, frete...).", 12, FontWeights.Normal, (System.Windows.Media.Brush)recursos["TextSecondary"]);
        resumo.TextWrapping = TextWrapping.Wrap;
        var local = CampoTexto("Onde ficam (cômodo) — opcional", string.Empty);
        var formulario = GradeFormulario();
        AdicionarCampo(formulario, 0, 0, "Nota", resumo, ocupaLinhaToda: true);
        AdicionarCampo(formulario, 1, 0, "Produtos", rolagem, ocupaLinhaToda: true);
        AdicionarCampo(formulario, 2, 0, "Localização", local, ocupaLinhaToda: true);
        IReadOnlyList<Dominio.Bem.Bem> criados = [];
        if (!MostrarFormulario("Importar nota fiscal (XML)", formulario, () =>
            {
                var escolhidos = linhas.Where(l => l.Usar.IsChecked == true)
                    .Select(l => new Aplicacao.CasoDeUso.ItemParaBem(l.Indice, l.Nome.Text, ValorEnum<Dominio.Bem.TipoBem>(l.Tipo))).ToList();
                criados = importar.Executar(arquivo, escolhidos, local.Text, null);
            }, 760))
        {
            return;
        }

        contexto.NotificarAlteracao();
        MostrarInformacao("Nota importada", $"{criados.Count} bem(ns) cadastrado(s) com a nota anexada. Confira marca, modelo e número de série em Bens › Editar.");
    }

    private const int NomeMaximo = 120;

    /// <summary>UTF-8 ou, se não for (o Excel em português salva CSV em ANSI), Latin-1 — os acentos chegam certos nos dois casos.</summary>
    private static string LerTexto(string arquivo)
    {
        var bytes = File.ReadAllBytes(arquivo);
        try
        {
            return new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            return System.Text.Encoding.Latin1.GetString(bytes);
        }
    }

    private static string? Selecionar(string titulo, string filtro)
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = titulo,
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = DiretorioInicial(null),
            Filter = filtro
        };
        return dialogo.ShowDialog(Application.Current.MainWindow) == true ? dialogo.FileName : null;
    }
}
