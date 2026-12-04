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
    private Border CardSegundoPlanoPrivacidade()
    {
        var recursos = Application.Current.Resources;
        var bandeja = CaixaMarcacao("Manter o Assetly na bandeja e abrir com o Windows — avisa garantias, contas, licenciamento e documentos " +
            "vencendo mesmo com a janela fechada", !_contexto.AmbienteTeste && InicioComWindows.Ativo);
        bandeja.IsEnabled = !_contexto.AmbienteTeste;
        bandeja.ToolTip = _contexto.AmbienteTeste ? "Disponível só no ambiente de produção." : "Fechar a janela passa a escondê-la na bandeja; para sair de vez, use o ícone da bandeja → Sair.";
        bandeja.Click += (_, _) => ExecutarComTratamento(() =>
        {
            InicioComWindows.Definir(bandeja.IsChecked == true);
            (Application.Current as App)?.AplicarBandeja();
        });

        var estadoPin = UiApoio.Texto(string.Empty, 12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
        estadoPin.TextWrapping = TextWrapping.Wrap;
        var helloDisponivel = !_contexto.AmbienteTeste && WindowsHelloApoio.Disponivel();
        var hello = CaixaMarcacao("Desbloquear também com o Windows Hello (rosto, digital ou PIN do Windows) — o PIN continua valendo", _contexto.Bloqueio.WindowsHello);
        hello.ToolTip = helloDisponivel ? "Quem confere é o Windows; nada sai do computador." : "O Windows Hello não está configurado neste computador.";
        hello.Click += (_, _) => ExecutarComTratamento(() =>
        {
            var usar = hello.IsChecked == true;
            if (usar && !WindowsHelloApoio.Verificar("Confirme para usar o Windows Hello no Assetly"))
            {
                hello.IsChecked = false;
                return;
            }

            _contexto.Bloqueio.DefinirWindowsHello(usar);
        });
        var definir = BotaoSecundario("Definir PIN…", () => { });
        var remover = BotaoSecundario("Remover PIN…", () => { });
        void Atualizar()
        {
            var ativo = _contexto.Bloqueio.Ativo;
            definir.Content = ativo ? "Trocar PIN…" : "Definir PIN…";
            remover.Visibility = ativo ? Visibility.Visible : Visibility.Collapsed;
            hello.IsEnabled = ativo && helloDisponivel;
            hello.IsChecked = ativo && _contexto.Bloqueio.WindowsHello;
            estadoPin.Text = ativo
                ? "PIN ativo: pedido ao abrir o Assetly e ao trazê-lo da bandeja."
                : "Sem PIN: qualquer pessoa com acesso a esta conta do Windows abre o Assetly.";
        }

        definir.Click += (_, _) => ExecutarComTratamento(() =>
        {
            if (DesbloqueioDialogo.Pedir(_contexto.Bloqueio, "Confirme o PIN atual") && DesbloqueioDialogo.Definir(_contexto.Bloqueio))
            {
                Atualizar();
            }
        });
        remover.Click += (_, _) => ExecutarComTratamento(() =>
        {
            if (DesbloqueioDialogo.Pedir(_contexto.Bloqueio, "Confirme o PIN atual"))
            {
                _contexto.Bloqueio.Remover();
                Atualizar();
            }
        });
        Atualizar();

        var cifrar = CaixaMarcacao("Cifrar os documentos neste computador (proteção de dados do Windows): a pasta de documentos só abre " +
            "no seu usuário do Windows", _contexto.CifraDocumentos.Ativa);
        cifrar.ToolTip = "Quem copiar a pasta ou ler o disco de outro jeito não abre os arquivos. Backups e a sincronização continuam levando os " +
            "documentos legíveis (protegidos pela senha dos backups). Atenção: se a conta do Windows for recriada ou a senha dela for redefinida por " +
            "um administrador, os documentos cifrados se perdem — mantenha o backup em dia.";
        cifrar.Click += (_, _) => ExecutarComTratamento(() =>
        {
            var ligar = cifrar.IsChecked == true;
            if (ligar && !MostrarConfirmacao("Cifrar os documentos",
                    "Os documentos passam a ser gravados cifrados, presos ao seu usuário do Windows neste computador. Se a conta do Windows for perdida " +
                    "(computador formatado, senha redefinida por um administrador), só o backup os traz de volta. Deseja continuar?", "Cifrar", destrutiva: false))
            {
                cifrar.IsChecked = false;
                return;
            }

            if (ligar)
            {
                _contexto.CifraDocumentos.Ativar();
            }

            var diretorio = _contexto.DiretorioDocumentos;
            OperacaoEmSegundoPlano.ComEspera(ligar ? "Cifrando os documentos…" : "Decifrando os documentos…",
                () => ligar ? _contexto.CifraDocumentos.CifrarPendentes(diretorio) : Infraestrutura.Seguranca.CifraDocumentos.DecifrarTodos(diretorio),
                quantidade =>
                {
                    if (!ligar)
                    {
                        _contexto.CifraDocumentos.Desativar();
                    }

                    MostrarInformacao(ligar ? "Documentos cifrados" : "Documentos decifrados", $"{quantidade} arquivo(s) {(ligar ? "cifrado(s)" : "decifrado(s)")}.");
                });
        });

        var disco = DiscoCifradoApoio.Ligado(_contexto.ArquivoBanco);
        var situacaoDisco = UiApoio.Texto(disco switch
        {
            true => "Criptografia de disco do Windows (BitLocker): ligada no disco dos dados. Ótimo — o banco também fica protegido se o computador for perdido.",
            false => "Criptografia de disco do Windows (BitLocker ou criptografia do dispositivo): desligada no disco dos dados. Recomendado ligar em " +
                     "Configurações do Windows → Privacidade e segurança → Criptografia do dispositivo — protege o banco, que este programa não cifra.",
            _ => string.Empty
        }, 12, FontWeights.Normal, (Brush)recursos[disco == false ? "StatusAvisoText" : "TextSecondary"]);
        situacaoDisco.TextWrapping = TextWrapping.Wrap;
        situacaoDisco.Visibility = disco is null ? Visibility.Collapsed : Visibility.Visible;

        var nota = UiApoio.Texto("O PIN protege a abertura do programa, não os arquivos: o banco continua legível na pasta de dados, e os documentos " +
            "também, se não forem cifrados acima (para proteger tudo, use a criptografia de disco do Windows e a senha dos backups). Esqueceu o PIN? " +
            $"Com o Assetly fechado, apague o arquivo {Path.GetFileName(_contexto.Bloqueio.Arquivo)} em {Path.GetDirectoryName(_contexto.Bloqueio.Arquivo)}.",
            11.5, FontWeights.Normal, (Brush)recursos["TextMuted"]);
        nota.TextWrapping = TextWrapping.Wrap;
        var botoes = UiApoio.Linha(8, definir, remover);
        botoes.HorizontalAlignment = HorizontalAlignment.Left;
        return CardConfiguracao("Segundo plano e privacidade", "Bandeja do Windows, PIN de abertura, Windows Hello e cifragem dos documentos.", UiApoio.Coluna(10, bandeja, estadoPin, botoes, hello, cifrar, situacaoDisco, nota));
    }
}
