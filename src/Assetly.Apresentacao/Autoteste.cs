using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Assetly.Apresentacao.Visao;
using Assetly.Infraestrutura.Armazenamento;
using Assetly.Infraestrutura.Atualizacao;

namespace Assetly.Apresentacao;

/// <summary>
/// Verificação de ponta a ponta do executável publicado, usada pelo workflow de release antes de publicar
/// (e depois de instalar pelo instalador): <c>Assetly.exe --autoteste [--relatorio=arquivo] [--telas=pasta]
/// [--versao-esperada=AAAA.MM.DD] [--volume[=MB]]</c> (ver <see cref="AutotesteVolume"/>). Tudo acontece numa pasta temporária — os dados do usuário nunca são
/// tocados — e nenhuma janela é aberta: as telas são desenhadas em memória. Código de saída 0 = tudo certo.
/// </summary>
internal static class Autoteste
{
    internal const string Argumento = "--autoteste";

    internal static int Executar(string[] argumentos)
    {
        var relatorio = new StringBuilder();
        var arquivoRelatorio = Valor(argumentos, "--relatorio=") ?? Path.Combine(Path.GetTempPath(), "Assetly-Autoteste.txt");
        var pastaTelas = Valor(argumentos, "--telas=");
        var versaoEsperada = Valor(argumentos, "--versao-esperada=");
        var pasta = Path.Combine(Path.GetTempPath(), "Assetly-Autoteste-" + Guid.NewGuid().ToString("N")[..8]);
        var falhas = 0;

        void Etapa(string nome, Func<string> acao)
        {
            try
            {
                relatorio.AppendLine($"[ok]    {nome}: {acao()}");
            }
            catch (Exception excecao)
            {
                falhas++;
                relatorio.AppendLine($"[FALHA] {nome}: {excecao}");
            }
        }

        relatorio.AppendLine($"Assetly — autoteste ({DateTime.Now:dd/MM/yyyy HH:mm:ss})");
        relatorio.AppendLine($"Executável: {Environment.ProcessPath}");
        try
        {
            Etapa("Versão", () =>
            {
                var versao = ServicoAtualizacaoGithub.VersaoDoPrograma();
                if (versaoEsperada is not null && versao?.Identificador != versaoEsperada)
                {
                    throw new InvalidOperationException($"esperada {versaoEsperada}, encontrada {versao?.Identificador ?? "(nenhuma)"}");
                }

                return versao?.Identificador ?? "desenvolvimento";
            });

            ContextoAplicacao? contexto = null;
            Etapa("Banco novo, migrações e dados fictícios", () =>
            {
                contexto = ContextoAplicacao.Isolado(Path.Combine(pasta, "dados"), semearDadosFicticios: true);
                AparenciaApoio.Aplicar(contexto.ObterPreferencias().Executar());
                var bens = contexto.ListarBens().Executar().Count;
                return bens > 0 ? $"{bens} bens" : throw new InvalidOperationException("nenhum bem semeado");
            });

            if (contexto is null)
            {
                return Concluir(relatorio, arquivoRelatorio, falhas, pasta);
            }

            Etapa("Telas (todos os módulos e abas)", () => DesenharTelas(contexto, pastaTelas));
            Etapa($"Telas na largura mínima ({LarguraMinima}×{AlturaMinima})",
                () => DesenharTelas(contexto, Subpasta(pastaTelas, "largura-minima"), formularios: false, LarguraMinima, AlturaMinima));
            Etapa("Ícones (Temas/Icones.xaml)", () => DesenharIcones(pastaTelas));
            Etapa("Componentes (estados do Design System)", () => DesenharComponentes(pastaTelas));
            Etapa("Seções de Configurações e Backup (cada uma em janela)", () =>
            {
                var paginas = Subpasta(pastaTelas, "paginas-inteiras");
                if (paginas is not null)
                {
                    Directory.CreateDirectory(paginas);
                }

                var tela = new TelaPrincipal(contexto, () => { });
                var secoes = 0;
                try
                {
                    foreach (var titulo in new[] { "Configurações", "Backup" })
                    {
                        tela.IrPara(titulo);
                        Desenhar(tela.Raiz, paginas, titulo, 1440, 900);
                        DialogoApoio.InterceptarDialogo = janela => DesenharJanela(janela, paginas, $"{titulo}-{++secoes:D2}-{janela.Title}");
                        var botoes = Botoes(tela.Raiz, "Abrir: ");
                        foreach (var botao in botoes)
                        {
                            botao.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        }

                        if (botoes.Count == 0)
                        {
                            throw new InvalidOperationException($"{titulo}: nenhuma seção encontrada");
                        }
                    }
                }
                finally
                {
                    DialogoApoio.InterceptarDialogo = null;
                    tela.Encerrar();
                }

                return secoes == 15 ? "15 seções" : throw new InvalidOperationException($"esperadas 15 seções, abertas {secoes}");
            });
            Etapa("Telas com o banco vazio (primeiro uso)", () =>
            {
                var vazio = ContextoAplicacao.Isolado(Path.Combine(pasta, "vazio"), semearDadosFicticios: false);
                return DesenharTelas(vazio, Subpasta(pastaTelas, "banco-vazio"), formularios: false);
            });

            Etapa("Exportação JSON", () =>
            {
                using var json = JsonDocument.Parse(contexto.ExportarDados().Executar());
                var dados = json.RootElement.GetProperty("dados");
                var vazios = new[] { "bens", "garantias", "manutencoes", "documentos", "veiculos", "imoveis" }
                    .Where(nome => dados.GetProperty(nome).GetArrayLength() == 0).ToList();
                return vazios.Count == 0 ? $"{dados.EnumerateObject().Count()} coleções" : throw new InvalidOperationException("coleções vazias: " + string.Join(", ", vazios));
            });

            Etapa("Painel patrimonial", () =>
            {
                var resumo = contexto.CalcularPatrimonio().Executar(DateOnly.FromDateTime(DateTime.Today));
                return resumo.ValorAtual > 0 && resumo.ValorAtual <= resumo.ValorCompra
                    ? $"{resumo.Itens.Count} itens, valor atual {resumo.ValorAtual:C}"
                    : throw new InvalidOperationException($"valores incoerentes: compra {resumo.ValorCompra}, atual {resumo.ValorAtual}");
            });

            Etapa("Documentos impressos (inventário, ficha, etiquetas, recibo)", () => DesenharImpressos(contexto, Subpasta(pastaTelas, "impressos")));
            Etapa("Backup criptografado (gerar, senha errada, restaurar)", () => TestarBackup(contexto, pasta));

            if (argumentos.FirstOrDefault(a => a.StartsWith(AutotesteVolume.Argumento, StringComparison.OrdinalIgnoreCase)) is { } volume)
            {
                var megabytes = int.TryParse(volume.Split('=').ElementAtOrDefault(1), out var valor) && valor > 0 ? valor : 1024;
                AutotesteVolume.Executar(Etapa, pasta, megabytes);
            }
        }
        catch (Exception excecao)
        {
            falhas++;
            relatorio.AppendLine($"[FALHA] inesperada: {excecao}");
        }

        return Concluir(relatorio, arquivoRelatorio, falhas, pasta);
    }

    private static string TestarBackup(ContextoAplicacao contexto, string pasta)
    {
        const string senha = "senha-do-autoteste";
        var servico = new ServicoBackupLocal();
        var arquivo = Path.Combine(pasta, "backup" + ArquivoProtegido.Extensao);
        servico.GerarArquivo(contexto.ArquivoBanco, contexto.DiretorioDocumentos, arquivo, senha);
        if (!ArquivoProtegido.EhProtegidoPorSenha(arquivo))
        {
            throw new InvalidOperationException("o arquivo gerado não está protegido por senha");
        }

        var destino = Path.Combine(pasta, "restaurado");
        var banco = Path.Combine(destino, "banco", "assetly.sqlite3");
        var documentos = Path.Combine(destino, "documentos");
        Directory.CreateDirectory(Path.GetDirectoryName(banco)!);
        try
        {
            servico.RestaurarBackup(arquivo, banco, documentos, "senha-errada");
            throw new InvalidOperationException("a restauração com senha errada foi aceita");
        }
        catch (Exception excecao) when (excecao is not InvalidOperationException { Message: "a restauração com senha errada foi aceita" })
        {
            // esperado
        }

        servico.RestaurarBackup(arquivo, banco, documentos, senha);
        var restaurado = ContextoAplicacao.Isolado(destino, semearDadosFicticios: false);
        var original = contexto.ExportarDados().ImpressaoDigital();
        var copia = restaurado.ExportarDados().ImpressaoDigital();
        return original == copia
            ? $"{new FileInfo(arquivo).Length / 1024} KB, conteúdo idêntico após restaurar"
            : throw new InvalidOperationException("o conteúdo restaurado é diferente do original");
    }

    /// <summary>Monta a tela principal real e desenha cada módulo (e cada aba) em memória — pega exceções
    /// de montagem/atualização que só aparecem com dados. Com <c>--telas</c>, grava os PNGs.</summary>
    /// <summary>Tamanho mínimo da janela principal (ver App.xaml.cs).</summary>
    internal const int LarguraMinima = 980;
    internal const int AlturaMinima = 670;

    private static string? Subpasta(string? pastaTelas, string nome) => pastaTelas is null ? null : Path.Combine(pastaTelas, nome);

    private static string DesenharTelas(ContextoAplicacao contexto, string? pastaTelas, bool formularios = true, int largura = 1440, int altura = 900)
    {
        if (pastaTelas is not null)
        {
            Directory.CreateDirectory(pastaTelas);
        }

        var tela = new TelaPrincipal(contexto, () => { });
        var desenhadas = 0;
        try
        {
            foreach (var modulo in tela.Modulos)
            {
                tela.IrPara(modulo.Titulo);
                Desenhar(tela.Raiz, pastaTelas, $"{++desenhadas:D2}-{modulo.Titulo}", largura, altura);
                if (modulo is ModuloComAbas abas)
                {
                    for (var indice = 1; indice < abas.QuantidadeAbas; indice++)
                    {
                        abas.Selecionar(indice);
                        Desenhar(tela.Raiz, pastaTelas, $"{++desenhadas:D2}-{modulo.Titulo}-{indice + 1}", largura, altura);
                    }

                    abas.Selecionar(0);
                }
            }

            if (formularios)
            {
                desenhadas += DesenharFormularios(contexto, tela, pastaTelas);
            }
        }
        finally
        {
            DialogoApoio.InterceptarDialogo = null;
            tela.Encerrar();
        }

        return $"{desenhadas} telas e formulários desenhados";
    }

    /// <summary>Abre os formulários principais sem exibi-los (o diálogo é interceptado e desenhado em memória).</summary>
    private static int DesenharFormularios(ContextoAplicacao contexto, TelaPrincipal tela, string? pastaTelas)
    {
        var abertos = 0;
        DialogoApoio.InterceptarDialogo = janela =>
        {
            abertos++;
            DesenharJanela(janela, pastaTelas, $"formulario-{abertos:D2}-{janela.Title}");
        };
        // Bens e Documentos são abas do módulo Bens.
        var paginas = tela.Modulos.OfType<ModuloComAbas>().SelectMany(m => m.Paginas).ToList();
        var bens = paginas.OfType<ModuloBens>().Single();
        var documentos = paginas.OfType<ModuloDocumentos>().Single();
        bens.AbrirDialogoBem(null);
        bens.AbrirDialogoBem(contexto.ListarBens().Executar().First(b => b.ResponsavelId is not null));
        documentos.AbrirDialogoDocumento(null);
        documentos.AbrirDialogoDocumento(contexto.ListarDocumentos().Executar().First(d => !string.IsNullOrEmpty(d.ChaveAcesso)));
        bens.AbrirFicha(contexto.ListarBens().Executar().First(b => b.ResponsavelId is not null));
        if (abertos != 5)
        {
            throw new InvalidOperationException($"esperados 4 formulários e 1 ficha, abertos {abertos}");
        }

        // O formulário de criação de cada tela, pelo próprio botão "Novo…"/"Nova…" (só esses: "Exportar" e "Relatório"
        // abrem a janela de salvar arquivo do Windows, que não passa pela interceptação e apareceria na tela).
        var semFormulario = new List<string>();
        foreach (var modulo in tela.Modulos)
        {
            tela.IrPara(modulo.Titulo);
            var abas = modulo as ModuloComAbas;
            for (var indice = 0; indice < (abas?.QuantidadeAbas ?? 1); indice++)
            {
                abas?.Selecionar(indice);
                Desenhar(tela.Raiz, null, string.Empty, 1440, 900); // só o layout, para os botões existirem na árvore visual
                // A ficha em modal da primeira linha da tela, pelo mesmo caminho do clique na linha.
                if (Tabela(tela.Raiz) is { Items.Count: > 0 } tabela && TabelaApoio.Abridores.TryGetValue(tabela, out var abrir))
                {
                    var antes = abertos;
                    abrir(tabela.Items[0]);
                    if (abertos == antes)
                    {
                        semFormulario.Add("ficha de " + System.Windows.Automation.AutomationProperties.GetName(tabela));
                    }
                }

                if (BotaoCriar(tela.Raiz) is { } botao)
                {
                    var antes = abertos;
                    botao.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    if (abertos == antes)
                    {
                        semFormulario.Add(System.Windows.Automation.AutomationProperties.GetName(botao));
                    }
                }
            }

            abas?.Selecionar(0);
        }

        return semFormulario.Count == 0 ? abertos : throw new InvalidOperationException("não abriram: " + string.Join(", ", semFormulario));
    }

    /// <summary>Os botões visíveis cujo nome acessível começa com <paramref name="prefixo"/>.</summary>
    private static List<Button> Botoes(DependencyObject raiz, string prefixo)
    {
        var achados = new List<Button>();
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            if (filho is UIElement { Visibility: not Visibility.Visible })
            {
                continue;
            }

            if (filho is Button botao && System.Windows.Automation.AutomationProperties.GetName(botao).StartsWith(prefixo, StringComparison.Ordinal))
            {
                achados.Add(botao);
            }

            achados.AddRange(Botoes(filho, prefixo));
        }

        return achados;
    }

    /// <summary>A tabela visível na tela atual, se houver.</summary>
    private static System.Windows.Controls.DataGrid? Tabela(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            if (filho is UIElement { Visibility: not Visibility.Visible })
            {
                continue;
            }

            if (filho is System.Windows.Controls.DataGrid tabela)
            {
                return tabela;
            }

            if (Tabela(filho) is { } achada)
            {
                return achada;
            }
        }

        return null;
    }

    /// <summary>O botão primário de criação visível na tela atual ("Novo bem", "Nova garantia"...), se houver.</summary>
    private static Button? BotaoCriar(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            // Visibility, não IsVisible: fora de uma janela IsVisible é sempre falso.
            if (filho is UIElement { Visibility: not Visibility.Visible })
            {
                continue;
            }

            if (filho is Button botao && System.Windows.Automation.AutomationProperties.GetName(botao) is { } nome
                && (nome.StartsWith("Novo ", StringComparison.Ordinal) || nome.StartsWith("Nova ", StringComparison.Ordinal))
                && nome != "Novo lembrete") // abre um menu com o lugar de cada tipo de prazo, não um formulário
            {
                return botao;
            }

            if (BotaoCriar(filho) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    /// <summary>Folha com todos os ícones Lucide (nome embaixo), para conferir a conversão dos SVGs.</summary>
    private static string DesenharIcones(string? pastaTelas)
    {
        static IEnumerable<string> Chaves(ResourceDictionary d) =>
            d.Keys.OfType<string>().Where(k => k.StartsWith("icon-", StringComparison.Ordinal)).Concat(d.MergedDictionaries.SelectMany(Chaves));

        var nomes = Chaves(Application.Current.Resources).Select(k => k["icon-".Length..]).Order(StringComparer.Ordinal).ToList();
        var grade = new WrapPanel { Margin = new Thickness(16) };
        foreach (var nome in nomes)
        {
            var legenda = new TextBlock { Text = nome, FontSize = 10, Foreground = (Brush)Application.Current.Resources["Text3"], HorizontalAlignment = HorizontalAlignment.Center };
            var icone = Icone.Criar(nome, 22);
            icone.HorizontalAlignment = HorizontalAlignment.Center;
            grade.Children.Add(new StackPanel { Width = 116, Margin = new Thickness(0, 0, 0, 14), Children = { icone, legenda } });
        }

        if (pastaTelas is not null)
        {
            Directory.CreateDirectory(pastaTelas);
            DesenharJanela(new Window { Width = 960, Background = (Brush)Application.Current.Resources["Ink1"], Content = grade }, pastaTelas, "icones");
        }

        return nomes.Count > 0 ? $"{nomes.Count} ícones" : throw new InvalidOperationException("nenhum ícone em Temas/Icones.xaml");
    }

    private static string DesenharComponentes(string? pastaTelas)
    {
        var folha = GaleriaTema.Conteudo();
        if (pastaTelas is not null)
        {
            DesenharJanela(new Window { Width = 1200, Background = (Brush)Application.Current.Resources["Ink1"], Content = folha }, pastaTelas, "componentes");
        }

        return "botões, campos, status, chips, abas, indicadores, lista, menu, toast e estados";
    }

    private static void DesenharJanela(Window janela, string? pastaTelas, string nome)
    {
        var conteudo = (FrameworkElement)janela.Content;
        janela.Content = null;
        var largura = double.IsNaN(janela.Width) ? 520 : janela.Width;
        var moldura = new Border { Background = janela.Background, Width = largura, Child = conteudo };
        var altura = 1d;
        // Mais de uma passada: colunas proporcionais de tabela só ganham largura depois da primeira.
        for (var passada = 0; passada < 3; passada++)
        {
            moldura.Measure(new Size(largura, 4000));
            altura = Math.Max(1, Math.Ceiling(moldura.DesiredSize.Height));
            moldura.Arrange(new Rect(0, 0, largura, altura));
            moldura.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }
        if (pastaTelas is null)
        {
            return;
        }

        var bitmap = new RenderTargetBitmap((int)largura, (int)altura, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(moldura);
        var codificador = new PngBitmapEncoder();
        codificador.Frames.Add(BitmapFrame.Create(bitmap));
        var arquivo = string.Concat(nome.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-');
        using var fluxo = File.Create(Path.Combine(pastaTelas, arquivo + ".png"));
        codificador.Save(fluxo);
    }

    /// <summary>Pagina os documentos para imprimir e, com --telas, salva a primeira página de cada um.</summary>
    private static string DesenharImpressos(ContextoAplicacao contexto, string? pastaTelas)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var impressos = contexto.Impressos();
        var inventario = impressos.Inventario(hoje);
        var primeiro = inventario.Comodos.SelectMany(c => c.Itens).First();
        var documentos = new (string Nome, System.Windows.Documents.FlowDocument Documento)[]
        {
            ("inventario", ImpressaoApoio.Inventario(inventario)),
            ("ficha", ImpressaoApoio.Ficha(impressos.Ficha(primeiro.Id, hoje))),
            ("etiquetas", ImpressaoApoio.Etiquetas(inventario.Comodos.SelectMany(c => c.Itens).Take(9).ToList())),
            ("recibo", ImpressaoApoio.Recibo(new Aplicacao.CasoDeUso.ReciboAluguel("Ana Souza", "João Lima", "Rua das Flores, 100 — Centro, São Paulo/SP",
                2750.5m, hoje, hoje, "São Paulo")))
        };
        if (pastaTelas is not null)
        {
            Directory.CreateDirectory(pastaTelas);
        }

        var paginas = 0;
        foreach (var (nome, documento) in documentos)
        {
            var paginador = ((System.Windows.Documents.IDocumentPaginatorSource)documento).DocumentPaginator;
            paginador.ComputePageCount();
            paginas += paginador.PageCount;
            if (pastaTelas is null)
            {
                continue;
            }

            var pagina = paginador.GetPage(0);
            var bitmap = new RenderTargetBitmap((int)pagina.Size.Width, (int)pagina.Size.Height, 96, 96, PixelFormats.Pbgra32);
            var fundo = new DrawingVisual();
            using (var desenho = fundo.RenderOpen())
            {
                desenho.DrawRectangle(Brushes.White, null, new Rect(pagina.Size));
            }

            bitmap.Render(fundo);
            bitmap.Render(pagina.Visual);
            var codificador = new PngBitmapEncoder();
            codificador.Frames.Add(BitmapFrame.Create(bitmap));
            using var fluxo = File.Create(Path.Combine(pastaTelas, nome + ".png"));
            codificador.Save(fluxo);
        }

        return $"{documentos.Length} documentos, {paginas} página(s)";
    }

    private static void Desenhar(UIElement raiz, string? pastaTelas, string nome, int largura, int altura)
    {
        var moldura = new Grid { Background = (Brush)Application.Current.Resources["BgChrome"], Width = largura, Height = altura };
        moldura.Children.Add(raiz);
        try
        {
            for (var passada = 0; passada < 3; passada++)
            {
                moldura.Measure(new Size(largura, altura));
                moldura.Arrange(new Rect(0, 0, largura, altura));
                moldura.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            }

            if (pastaTelas is null)
            {
                return;
            }

            var bitmap = new RenderTargetBitmap(largura, altura, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(moldura);
            var codificador = new PngBitmapEncoder();
            codificador.Frames.Add(BitmapFrame.Create(bitmap));
            var arquivo = string.Concat(nome.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-');
            using var fluxo = File.Create(Path.Combine(pastaTelas, arquivo + ".png"));
            codificador.Save(fluxo);
        }
        finally
        {
            moldura.Children.Clear();
        }
    }

    private static int Concluir(StringBuilder relatorio, string arquivoRelatorio, int falhas, string pasta)
    {
        try
        {
            Directory.Delete(pasta, recursive: true);
        }
        catch (Exception excecao) when (excecao is IOException or UnauthorizedAccessException)
        {
            // pasta temporária; o SQLite pode ainda segurar o arquivo por um instante
        }

        relatorio.AppendLine(falhas == 0 ? "RESULTADO: tudo certo" : $"RESULTADO: {falhas} falha(s)");
        File.WriteAllText(arquivoRelatorio, relatorio.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return falhas == 0 ? 0 : 1;
    }

    private static string? Valor(string[] argumentos, string prefixo) =>
        argumentos.FirstOrDefault(a => a.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))?[prefixo.Length..].Trim('"');
}
