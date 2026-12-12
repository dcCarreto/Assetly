using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Dominio.Compartilhado;
using ZXing;
using ZXing.QrCode;

namespace Assetly.Apresentacao.Visao;

/// <summary>
/// Documentos para imprimir ou salvar em PDF (a impressora "Microsoft Print to PDF" do Windows): inventário da casa para o
/// seguro, ficha de um bem (seguro, boletim de ocorrência, garantia), etiquetas com QR Code, recibo de aluguel e relatórios
/// em texto. Sempre em fundo branco e texto preto, qualquer que seja o tema do programa.
/// </summary>
internal static class ImpressaoApoio
{
    private static readonly Brush Tinta = Brushes.Black;
    private static readonly Brush Suave = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
    private static readonly Brush Linha = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));

    /// <summary>Abre o diálogo de impressão do Windows (escolha "Microsoft Print to PDF" para gerar um PDF).</summary>
    internal static void Imprimir(FlowDocument documento, string descricao)
    {
        // Sem nenhuma impressora (nem a "Microsoft Print to PDF"), o Windows abria a pergunta de instalar uma, e o "salvar em PDF"
        // prometido não acontecia.
        if (!HaImpressora())
        {
            throw new InvalidOperationException("não há nenhuma impressora no Windows, nem a \"Microsoft Print to PDF\" (que salva em PDF). " +
                                                "Ative-a em Configurações do Windows › Sistema › Recursos opcionais e tente de novo.");
        }

        var dialogo = new PrintDialog();
        if (dialogo.ShowDialog() != true)
        {
            return;
        }

        documento.PageWidth = dialogo.PrintableAreaWidth;
        documento.PageHeight = dialogo.PrintableAreaHeight;
        documento.ColumnWidth = double.PositiveInfinity;
        dialogo.PrintDocument(((IDocumentPaginatorSource)documento).DocumentPaginator, $"Assetly — {descricao}");
    }

    private static bool HaImpressora()
    {
        try
        {
            using var servidor = new System.Printing.LocalPrintServer();
            return servidor.GetPrintQueues([System.Printing.EnumeratedPrintQueueTypes.Local, System.Printing.EnumeratedPrintQueueTypes.Connections]).Any();
        }
        catch (System.Printing.PrintSystemException)
        {
            return true; // na dúvida, deixa o diálogo do Windows decidir
        }
    }

    /// <summary>Página A4 (96 dpi), margens de 1,5 cm.</summary>
    internal static FlowDocument Documento(string titulo, string subtitulo)
    {
        var documento = new FlowDocument
        {
            PageWidth = 793.7,
            PageHeight = 1122.5,
            PagePadding = new Thickness(57),
            ColumnWidth = double.PositiveInfinity,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.5,
            Foreground = Tinta,
            Background = Brushes.White,
            TextAlignment = TextAlignment.Left
        };
        documento.Blocks.Add(new Paragraph(new Run(titulo)) { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
        documento.Blocks.Add(new Paragraph(new Run(subtitulo)) { Foreground = Suave, Margin = new Thickness(0, 0, 0, 14) });
        return documento;
    }

    internal static Paragraph Secao(string texto) =>
        new(new Run(texto)) { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6), BreakPageBefore = false };

    internal static Paragraph Paragrafo(string texto, bool suave = false) =>
        new(new Run(texto)) { Foreground = suave ? Suave : Tinta, Margin = new Thickness(0, 0, 0, 6) };

    internal static Table Tabela(string[] cabecalhos, double[] larguras, IEnumerable<string[]> linhas)
    {
        var tabela = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 8), BorderBrush = Linha, BorderThickness = new Thickness(0, 0, 0, 1) };
        foreach (var largura in larguras)
        {
            tabela.Columns.Add(new TableColumn { Width = new GridLength(largura, GridUnitType.Star) });
        }

        var grupo = new TableRowGroup();
        grupo.Rows.Add(LinhaTabela(cabecalhos, negrito: true));
        foreach (var linha in linhas)
        {
            grupo.Rows.Add(LinhaTabela(linha, negrito: false));
        }

        tabela.RowGroups.Add(grupo);
        return tabela;
    }

    private static TableRow LinhaTabela(string[] celulas, bool negrito)
    {
        var linha = new TableRow();
        foreach (var texto in celulas)
        {
            linha.Cells.Add(new TableCell(new Paragraph(new Run(texto)) { Margin = new Thickness(0) })
            {
                Padding = new Thickness(4, 3, 4, 3),
                BorderBrush = Linha,
                BorderThickness = new Thickness(0, negrito ? 0 : 1, 0, negrito ? 1 : 0),
                FontWeight = negrito ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = negrito ? 9.5 : 10
            });
        }

        return linha;
    }

    /// <summary>Imagem de um documento (cifrado ou não), reduzida para a largura dada; nula se não puder ser lida.</summary>
    internal static BitmapSource? Imagem(string? caminho, int largura)
    {
        if (caminho is null || !File.Exists(caminho))
        {
            return null;
        }

        try
        {
            using var origem = Infraestrutura.Seguranca.CifraDocumentos.AbrirLeitura(caminho);
            using var memoria = new MemoryStream();
            origem.CopyTo(memoria);
            memoria.Position = 0;
            var imagem = new BitmapImage();
            imagem.BeginInit();
            imagem.CacheOption = BitmapCacheOption.OnLoad;
            imagem.DecodePixelWidth = largura;
            imagem.StreamSource = memoria;
            imagem.EndInit();
            imagem.Freeze();
            return imagem;
        }
        catch (Exception excecao) when (excecao is NotSupportedException or IOException or FileFormatException or InvalidOperationException
                                            or System.Security.Cryptography.CryptographicException)
        {
            return null; // formato que o Windows não abre (HEIC sem extensão...): fica sem a imagem
        }
    }

    internal static BitmapSource QrCode(string conteudo, int tamanho)
    {
        var escritor = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions { Width = tamanho, Height = tamanho, Margin = 0, CharacterSet = "UTF-8" }
        };
        var pixels = escritor.Write(conteudo);
        var imagem = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgra32, null, pixels.Pixels, pixels.Width * 4);
        imagem.Freeze();
        return imagem;
    }

    private static BlockUIContainer Figura(BitmapSource imagem, double largura) =>
        new(new Image { Source = imagem, Width = largura, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform })
        {
            Margin = new Thickness(0, 4, 0, 8)
        };

    private static string Dinheiro(Dinheiro? valor) => valor is null ? "—" : Formatador.Dinheiro(valor);

    // ---------------------------------------------------------------- documentos prontos

    internal static FlowDocument Inventario(InventarioCasa inventario)
    {
        var documento = Documento("Inventário dos bens da casa",
            $"Em {Formatador.Data(inventario.Data)} · {inventario.Quantidade} bem(ns) · valor estimado hoje {ValorPorExtenso.Formatar(inventario.TotalHoje)} " +
            $"(pago {ValorPorExtenso.Formatar(inventario.TotalCompra)}) · {inventario.SemNotaFiscal} sem nota fiscal anexada");
        documento.Blocks.Add(Paragrafo("Para o seguro residencial, um sinistro (roubo, incêndio, alagamento) ou um boletim de ocorrência: guarde uma cópia " +
                                       "fora de casa (no e-mail ou na nuvem). Valores em reais; o valor de hoje é a estimativa do Assetly (depreciação ou " +
                                       "valor informado).", suave: true));
        foreach (var comodo in inventario.Comodos)
        {
            documento.Blocks.Add(Secao($"{comodo.Comodo} — {comodo.Itens.Count} bem(ns), {ValorPorExtenso.Formatar(comodo.TotalHoje)}"));
            documento.Blocks.Add(Tabela(["Bem", "Marca / modelo", "Nº de série", "Compra", "Pago", "Hoje", "NF", "Garantia"],
                [2.2, 1.8, 1.4, 0.9, 1, 1, 0.4, 0.9],
                comodo.Itens.Select(i => new[]
                {
                    i.Responsavel.Length > 0 ? $"{i.Nome} ({i.Responsavel})" : i.Nome, Formatador.TextoOuTraco(i.MarcaModelo),
                    Formatador.TextoOuTraco(i.NumeroSerie), Formatador.Data(i.CompradoEm), Dinheiro(i.PrecoCompra), Dinheiro(i.ValorHoje),
                    i.TemNotaFiscal ? "sim" : "não", Formatador.Data(i.GarantiaAte)
                })));
        }

        return documento;
    }

    internal static FlowDocument Ficha(FichaBem ficha)
    {
        var item = ficha.Item;
        var documento = Documento($"Ficha do bem: {item.Nome}", $"Código {Impressos.CodigoEtiqueta(item.Id)} · gerada em {Formatador.Data(ContextoApoio.Hoje())}");
        if (Imagem(item.Foto, 600) is { } foto)
        {
            documento.Blocks.Add(Figura(foto, 260));
        }

        documento.Blocks.Add(Tabela(["Dado", "Valor"], [1, 2.5],
        [
            ["Tipo", Formatador.TextoEnum(item.Tipo)],
            ["Marca / modelo", Formatador.TextoOuTraco(item.MarcaModelo)],
            ["Número de série", Formatador.TextoOuTraco(item.NumeroSerie)],
            ["Loja", Formatador.TextoOuTraco(item.Loja)],
            ["Local (cômodo)", Formatador.TextoOuTraco(ficha.Localizacao)],
            ["Responsável", Formatador.TextoOuTraco(item.Responsavel)],
            ["Comprado em", Formatador.Data(item.CompradoEm)],
            ["Valor pago", Dinheiro(item.PrecoCompra)],
            ["Valor estimado hoje", Dinheiro(item.ValorHoje)],
            ["Nota fiscal anexada", item.TemNotaFiscal ? "sim" : "não"],
            ["Observações", Formatador.TextoOuTraco(ficha.Observacoes)]
        ]));
        if (ficha.Garantias.Count > 0)
        {
            documento.Blocks.Add(Secao("Garantias"));
            documento.Blocks.Add(Tabela(["Tipo", "Fornecedor", "Início", "Fim", "Suporte"], [1, 1.6, 0.8, 0.8, 1.8],
                ficha.Garantias.Select(g => new[]
                {
                    Formatador.TextoEnum(g.Tipo), Formatador.TextoOuTraco(g.Fornecedor), Formatador.Data(g.Periodo.IniciaEm), Formatador.Data(g.Periodo.TerminaEm),
                    Formatador.TextoOuTraco(g.ContatoSuporte)
                })));
        }

        if (ficha.Manutencoes.Count > 0)
        {
            documento.Blocks.Add(Secao("Manutenções"));
            documento.Blocks.Add(Tabela(["Data", "Tipo", "Descrição", "Situação", "Custo"], [0.8, 1, 2.4, 1, 0.9],
                ficha.Manutencoes.Select(m => new[]
                {
                    Formatador.Data(m.AgendadaPara), Formatador.TextoEnum(m.Tipo), m.Descricao, Formatador.TextoEnum(m.Status), Dinheiro(m.Custo)
                })));
        }

        if (ficha.Documentos.Count > 0)
        {
            documento.Blocks.Add(Secao("Documentos guardados no Assetly"));
            documento.Blocks.Add(Tabela(["Tipo", "Nome", "Registrado", "Chave da NF-e"], [1, 2, 0.9, 2.4],
                ficha.Documentos.Select(d => new[]
                {
                    Formatador.TextoEnum(d.Tipo), d.Nome.Valor, Formatador.Data(d.RegistradoEm), Formatador.TextoOuTraco(d.ChaveAcesso)
                })));
        }

        return documento;
    }

    /// <summary>Etiquetas 3 por linha com QR Code (o código é achado pela busca do Assetly, Ctrl+K), nome e nº de série.</summary>
    internal static FlowDocument Etiquetas(IReadOnlyList<ItemInventario> itens)
    {
        var documento = Documento("Etiquetas dos bens", "Recorte e cole no bem. O código abaixo do QR é achado pela busca do Assetly (Ctrl+K).");
        var tabela = new Table { CellSpacing = 6 };
        for (var i = 0; i < 3; i++)
        {
            tabela.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        }

        var grupo = new TableRowGroup();
        foreach (var lote in itens.Chunk(3))
        {
            var linha = new TableRow();
            foreach (var item in lote)
            {
                var codigo = Impressos.CodigoEtiqueta(item.Id);
                var conteudo = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                conteudo.Children.Add(new Image { Source = QrCode($"ASSETLY {codigo} {item.Nome}", 240), Width = 110, Height = 110 });
                conteudo.Children.Add(new TextBlock { Text = item.Nome, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 200, Foreground = Tinta });
                conteudo.Children.Add(new TextBlock { Text = codigo + (item.NumeroSerie.Length > 0 ? $" · S/N {item.NumeroSerie}" : string.Empty), FontSize = 9, TextAlignment = TextAlignment.Center, Foreground = Suave });
                linha.Cells.Add(new TableCell(new BlockUIContainer(conteudo))
                {
                    BorderBrush = Linha,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6)
                });
            }

            grupo.Rows.Add(linha);
        }

        tabela.RowGroups.Add(grupo);
        documento.Blocks.Add(tabela);
        return documento;
    }

    internal static FlowDocument Recibo(ReciboAluguel recibo)
    {
        var documento = Documento("RECIBO DE ALUGUEL", $"Valor: {ValorPorExtenso.Formatar(recibo.Valor)}");
        documento.Blocks.Add(new Paragraph(new Run(recibo.Texto())) { FontSize = 12.5, LineHeight = 22, Margin = new Thickness(0, 10, 0, 18), TextAlignment = TextAlignment.Justify });
        documento.Blocks.Add(new Paragraph(new Run(recibo.LocalEData())) { FontSize = 12.5, Margin = new Thickness(0, 0, 0, 48) });
        documento.Blocks.Add(new Paragraph(new Run("_______________________________________________")) { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) });
        documento.Blocks.Add(new Paragraph(new Run(recibo.Locador.Length > 0 ? recibo.Locador : "Locador(a)")) { TextAlignment = TextAlignment.Center, FontSize = 12 });
        return documento;
    }

    /// <summary>Um relatório de texto (IR, por exemplo) em fonte de largura fixa, como foi gerado.</summary>
    internal static FlowDocument Texto(string titulo, string texto)
    {
        var documento = Documento(titulo, $"Gerado pelo Assetly em {Formatador.Data(ContextoApoio.Hoje())}.");
        documento.Blocks.Add(new Paragraph(new Run(texto)) { FontFamily = new FontFamily("Consolas"), FontSize = 9.5 });
        return documento;
    }
}
