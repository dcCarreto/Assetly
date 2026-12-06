using System.IO;
using System.Windows;
using System.Windows.Controls;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.CartaoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloConfiguracoes
{
    /// <summary>Bandeja + iniciar com o Windows (para os avisos funcionarem com a janela fechada), PIN de abertura,
    /// Windows Hello, cifragem dos documentos e o estado da criptografia de disco do Windows.</summary>
    private Border GrupoPrivacidade()
    {
        var producao = !_contexto.AmbienteTeste;
        var bandeja = Interruptor("Ícone na bandeja", producao && InicioComWindows.Ativo);
        bandeja.IsEnabled = producao;
        bandeja.Click += (_, _) => ExecutarComTratamento(() =>
        {
            InicioComWindows.Definir(bandeja.IsChecked == true);
            (Application.Current as App)?.AplicarBandeja();
            Refrescar();
        });

        var bloqueio = _contexto.Bloqueio;
        var ajudaPin = Ajuda(string.Empty);
        var pin = Interruptor("PIN para abrir", bloqueio.Ativo);
        var trocar = BotaoSecundario("Trocar PIN…", () =>
        {
            if (DesbloqueioDialogo.Pedir(bloqueio, "Confirme o PIN atual"))
            {
                DesbloqueioDialogo.Definir(bloqueio);
            }
        });
        pin.Click += (_, _) => ExecutarComTratamento(() =>
        {
            if (pin.IsChecked == true)
            {
                DesbloqueioDialogo.Definir(bloqueio);
            }
            else if (DesbloqueioDialogo.Pedir(bloqueio, "Confirme o PIN atual"))
            {
                bloqueio.Remover();
            }

            Refrescar();
        });

        var helloDisponivel = producao && WindowsHelloApoio.Disponivel();
        var hello = Interruptor("Windows Hello", bloqueio.WindowsHello);
        hello.Click += (_, _) => ExecutarComTratamento(() =>
        {
            var usar = hello.IsChecked == true;
            if (!usar || WindowsHelloApoio.Verificar("Confirme para usar o Windows Hello no Assetly"))
            {
                bloqueio.DefinirWindowsHello(usar);
            }

            Refrescar();
        });

        _refrescar.Add(() =>
        {
            var ativo = bloqueio.Ativo;
            pin.IsChecked = ativo;
            trocar.Visibility = ativo ? Visibility.Visible : Visibility.Collapsed;
            hello.IsEnabled = ativo && helloDisponivel;
            hello.IsChecked = ativo && bloqueio.WindowsHello;
            bandeja.IsChecked = producao && InicioComWindows.Ativo;
            ajudaPin.Text = ativo
                ? "Pedido ao abrir o Assetly e ao trazê-lo da bandeja. Protege a abertura, não os arquivos. Esqueceu? Com o Assetly fechado, " +
                  $"apague {Path.GetFileName(bloqueio.Arquivo)} em {Path.GetDirectoryName(bloqueio.Arquivo)}."
                : "Sem PIN, qualquer pessoa com acesso a esta conta do Windows abre o Assetly.";
        });

        var cifra = _contexto.CifraDocumentos;
        var cifrar = Interruptor("Cifrar documentos anexados", cifra.Ativa);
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
                cifra.Ativar();
            }

            var diretorio = _contexto.DiretorioDocumentos;
            OperacaoEmSegundoPlano.ComEspera(ligar ? "Cifrando os documentos…" : "Decifrando os documentos…",
                () => ligar ? cifra.CifrarPendentes(diretorio) : Infraestrutura.Seguranca.CifraDocumentos.DecifrarTodos(diretorio),
                quantidade =>
                {
                    if (!ligar)
                    {
                        cifra.Desativar();
                    }

                    MostrarInformacao(ligar ? "Documentos cifrados" : "Documentos decifrados", $"{quantidade} arquivo(s) {(ligar ? "cifrado(s)" : "decifrado(s)")}.");
                });
        });

        var linhas = new List<UIElement>
        {
            LinhaAjuste("Ícone na bandeja", Ajuda(producao
                ? "Continua avisando com a janela fechada e abre com o Windows. Para sair de vez, use o ícone da bandeja → Sair."
                : "Continua avisando com a janela fechada. Disponível só no ambiente de produção."), bandeja),
            LinhaAjuste("PIN para abrir", ajudaPin, trocar, pin),
            LinhaAjuste("Windows Hello", Ajuda(helloDisponivel
                ? "Rosto, digital ou PIN do Windows também desbloqueiam. Quem confere é o Windows; o PIN continua valendo."
                : "Rosto, digital ou PIN do Windows também desbloqueiam. Não está configurado neste computador."), hello),
            LinhaAjuste("Cifrar documentos anexados", Ajuda("Proteção de dados do Windows: a pasta de documentos só abre no seu usuário. " +
                "Se a conta do Windows for recriada, só o backup os traz de volta. Backups levam os documentos protegidos pela senha deles."), cifrar)
        };

        if (DiscoCifradoApoio.Ligado(_contexto.ArquivoBanco) is { } disco)
        {
            var situacao = Texto(disco ? "Ligada" : "Desligada", 13, disco ? "StatusEmDia" : "StatusAvisoText", FontWeights.Medium);
            linhas.Add(LinhaAjuste("Criptografia do disco", Ajuda(disco
                ? "BitLocker ligado no disco dos dados: o banco também fica protegido se o computador for perdido."
                : "Recomendado ligar em Configurações do Windows → Privacidade e segurança → Criptografia do dispositivo. Protege o banco, que o Assetly não cifra."),
                situacao));
        }

        return Grupo("Segundo plano e privacidade", null, [.. linhas]);
    }

    private string EstadoPrivacidade() =>
        $"{(!_contexto.AmbienteTeste && InicioComWindows.Ativo ? "bandeja ligada" : "bandeja desligada")} · {(_contexto.Bloqueio.Ativo ? "com PIN" : "sem PIN")}";
}
