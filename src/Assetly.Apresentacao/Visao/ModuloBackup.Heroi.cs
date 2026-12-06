using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Dominio.Backup;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloBackup
{
    /// <summary>O topo da tela: se os dados têm cópia (vermelho sem cópia ou com o automático falhando, âmbar com a cópia
    /// antiga, verde em dia), os três passos que deixam o backup completo e o botão grande "Fazer backup agora".</summary>
    private sealed class Heroi
    {
        private readonly ModuloBackup _modulo;
        private readonly ContentControl _icone = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
        private readonly TextBlock _titulo = Texto(string.Empty, 20, "Text1", FontWeights.SemiBold);
        private readonly TextBlock _texto = Texto(string.Empty, 14, "TextMid");
        private readonly List<(ContentControl Marca, int Numero)> _passos = [];

        internal Border Raiz { get; }

        internal Heroi(ModuloBackup modulo)
        {
            _modulo = modulo;
            _titulo.TextWrapping = TextWrapping.Wrap;
            _texto.TextWrapping = TextWrapping.Wrap;
            var textos = UiApoio.Coluna(2, _titulo, _texto);
            var cabeca = new DockPanel();
            DockPanel.SetDock(_icone, Dock.Left);
            cabeca.Children.Add(_icone);
            cabeca.Children.Add(textos);

            var passos = new WrapPanel();
            foreach (var (numero, texto) in new[] { (1, "Escolher onde guardar"), (2, "Proteger com senha"), (3, "Ligar o automático") })
            {
                var marca = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                _passos.Add((marca, numero));
                passos.Children.Add(new Border
                {
                    Height = 32,
                    Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(0, 0, 10, 6),
                    CornerRadius = new CornerRadius(8),
                    Background = Pincel("Ink2"),
                    BorderBrush = Pincel("LineStrong"),
                    BorderThickness = new Thickness(1),
                    Child = Centro(UiApoio.Linha(0, marca, Centro(Texto(texto, 13, "Text1"))))
                });
            }

            var fazer = new Button
            {
                Style = (Style)Recursos["BotaoPrimarioStyle"],
                Height = 44,
                Padding = new Thickness(20, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Content = UiApoio.Linha(8, Icone.Criar("hard-drive-download", 17, Pincel("OnTeal")),
                    new TextBlock { Text = "Fazer backup agora", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center })
            };
            System.Windows.Automation.AutomationProperties.SetName(fazer, "Fazer backup agora");
            fazer.Click += (_, _) => ExecutarComTratamento(_modulo.FazerBackupAgora);

            var esquerda = UiApoio.Coluna(14, cabeca, passos);
            var grade = new Grid();
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(fazer, 2);
            grade.Children.Add(esquerda);
            grade.Children.Add(fazer);
            Raiz = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(24), BorderThickness = new Thickness(1), Child = grade };
        }

        internal void Mostrar(ConfiguracaoBackup configuracao)
        {
            var contexto = _modulo._contexto;
            var aviso = Aplicacao.CasoDeUso.LembreteBackup.Avaliar(configuracao, DateTimeOffset.Now, contexto.RepositorioBem.Listar().Count > 0, _modulo.FalhaAutomatica);
            string estado;
            if (configuracao.UltimoBackupEm is not { } ultimo)
            {
                estado = "Vencido";
                _titulo.Text = "Seus dados ainda não têm cópia";
                _texto.Text = SoNesteComputador(contexto);
            }
            else if (aviso is not null)
            {
                estado = aviso.Critico ? "Vencido" : "EmBreve";
                _titulo.Text = aviso.Critico ? "O backup automático está falhando" : "A última cópia está antiga";
                _texto.Text = aviso.Critico ? $"{_modulo.FalhaAutomatica} Uma nova tentativa é feita no próximo ciclo." : aviso.Mensagem;
            }
            else
            {
                estado = "EmDia";
                var dias = (int)(DateTimeOffset.Now - ultimo).TotalDays;
                _titulo.Text = "Seus dados têm cópia";
                _texto.Text = $"Último backup {(dias == 0 ? "hoje" : dias == 1 ? "ontem" : $"há {dias} dias")}, às {ultimo.LocalDateTime:HH:mm}" +
                    (configuracao.CaminhoDestino is { } destino ? $", em {destino}." : ".");
            }

            Raiz.Background = new LinearGradientBrush((Color)Recursos[$"Heroi{estado}TopoColor"], (Color)Recursos[$"Heroi{estado}BaseColor"], new Point(0, 0), new Point(0, 1));
            Raiz.BorderBrush = new SolidColorBrush((Color)Recursos[$"Heroi{estado}LineColor"]);
            _icone.Content = Icone.Criar(estado == "EmDia" ? "shield-check" : "shield-alert", 26, Pincel($"Status{estado}"));

            var feitos = new[] { configuracao.CaminhoDestino is not null, configuracao.Criptografado, configuracao.AutoBackupHabilitado };
            foreach (var (marca, numero) in _passos)
            {
                marca.Content = feitos[numero - 1]
                    ? new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Pincel("StatusEmDiaBg"), Child = Icone.Criar("check", 12, Pincel("StatusEmDia")) }
                    : new Border
                    {
                        Width = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(9),
                        BorderBrush = Pincel("Text3"),
                        BorderThickness = new Thickness(1.5),
                        Child = new TextBlock { Text = numero.ToString(PtBr), FontSize = 11, Foreground = Pincel("Text2"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    };
            }
        }

        private static T Centro<T>(T elemento) where T : FrameworkElement
        {
            elemento.VerticalAlignment = VerticalAlignment.Center;
            return elemento;
        }

        /// <summary>"22 documentos, 12 bens e 97 lançamentos existem só neste computador."</summary>
        private static string SoNesteComputador(ContextoAplicacao contexto)
        {
            var partes = new[]
            {
                (contexto.RepositorioDocumento.Listar().Count, "documento", "documentos"),
                (contexto.RepositorioBem.Listar().Count(b => b.Tipo != Dominio.Bem.TipoBem.Pessoa), "bem", "bens"),
                (contexto.RepositorioLancamento.Listar().Count, "lançamento", "lançamentos")
            }.Where(p => p.Item1 > 0).Select(p => Quantos(p.Item1, p.Item2, p.Item3)).ToList();
            return partes.Count switch
            {
                0 => "Quando você cadastrar bens e documentos, faça a primeira cópia para não perdê-los se o computador falhar.",
                1 => $"{partes[0]} {(partes[0].StartsWith("1 ", StringComparison.Ordinal) ? "existe" : "existem")} só neste computador.",
                _ => $"{string.Join(", ", partes[..^1])} e {partes[^1]} existem só neste computador."
            };
        }
    }
}
