using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Backup;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed partial class ModuloBackup
{
    /// <summary>Abre e confere um backup sem restaurar: o último do destino, um arquivo .assetly ou uma pasta.</summary>
    private void TestarBackup()
    {
        var destino = _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino;
        var ultimo = UltimoBackupDoDestino(destino);
        var opcoes = ultimo is null
            ? new[] { "Escolher arquivo .assetly…", "Escolher pasta…" }
            : new[] { "Testar o último backup", "Escolher arquivo .assetly…", "Escolher pasta…" };
        var escolha = MostrarEscolha("Testar um backup",
            ultimo is null
                ? "Qual backup você quer conferir? Nada é alterado: o backup só é aberto e verificado."
                : $"Qual backup você quer conferir? Nada é alterado: o backup só é aberto e verificado.\n\nÚltimo backup no destino:\n{ultimo}",
            opcoes);
        if (escolha < 0)
        {
            return;
        }

        var caminho = opcoes[escolha] switch
        {
            "Testar o último backup" => ultimo,
            "Escolher pasta…" => SelecionarPasta("Selecione a pasta do backup (Assetly-Backup-…)", destino),
            _ => SelecionarArquivoBackup(destino)
        };
        if (caminho is not null)
        {
            TestarCopia(caminho);
        }
    }

    /// <summary>Abre e confere uma cópia (pede a senha se ela for protegida), sem mudar nada.</summary>
    private void TestarCopia(string caminho)
    {
        string? senha = null;
        if (File.Exists(caminho) && Infraestrutura.Armazenamento.ArquivoProtegido.EhProtegidoPorSenha(caminho))
        {
            // Sem usar a senha guardada: o teste também confirma que você ainda sabe a senha deste backup.
            senha = PedirSenha("Backup protegido por senha", "Este backup é criptografado. Digite a senha usada quando ele foi criado — o teste também confirma que você ainda lembra dela.");
            if (senha is null)
            {
                return;
            }
        }

        OperacaoEmSegundoPlano.ComEspera("Conferindo o backup…", () => _contexto.TestarBackup().Executar(caminho, senha), resultado =>
            MostrarInformacao(resultado.Completo ? "Backup em ordem" : "Backup incompleto",
                (resultado.Completo ? "O backup abre normalmente e está completo.\n\n" : $"O backup abre, mas {resultado.DocumentosSemArquivo} documento(s) estão sem o arquivo.\n\n") +
                $"{resultado.Bens} bem(ns) e {resultado.Documentos} documento(s) cadastrados · banco íntegro (versão {resultado.VersaoBanco}).\n\n{caminho}"));
    }

    private static string? UltimoBackupDoDestino(string? destino)
    {
        if (string.IsNullOrWhiteSpace(destino) || !Directory.Exists(destino))
        {
            return null;
        }

        return Directory.EnumerateFileSystemEntries(destino, "Assetly-Backup-*")
            .Where(caminho => Directory.Exists(caminho) || caminho.EndsWith(Infraestrutura.Armazenamento.ArquivoProtegido.Extensao, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    private void RestaurarDeArquivo()
    {
        var arquivo = SelecionarArquivoBackup(_contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino);
        if (arquivo is null)
        {
            return;
        }

        string? senha = null;
        if (Infraestrutura.Armazenamento.ArquivoProtegido.EhProtegidoPorSenha(arquivo))
        {
            senha = PedirSenha("Backup protegido por senha", "Este backup é criptografado. Digite a senha usada quando ele foi criado.");
            if (senha is null)
            {
                return;
            }
        }

        ConfirmarERestaurar(arquivo, senha);
    }

    /// <summary>Confere o backup antes de perguntar (uma pasta que não é backup é recusada sem confirmação nem cópia de segurança)
    /// e diz de quando ele é: o que foi feito depois dessa data se perde.</summary>
    private void ConfirmarERestaurar(string origem, string? senha) =>
        OperacaoEmSegundoPlano.ComEspera("Conferindo o backup…", () => _contexto.TestarBackup().Executar(origem, senha), teste =>
        {
            var feitoEm = DataDoBackup(origem);
            if (!MostrarConfirmacao("Restaurar backup",
                    $"Os dados atuais do ambiente \"{_contexto.RotuloAmbiente}\" serão substituídos pelos do backup de {feitoEm:dd/MM/yyyy 'às' HH:mm} " +
                    $"({teste.Bens} bem(ns), {teste.Documentos} documento(s)):\n\n{origem}\n\n" +
                    $"Tudo o que você cadastrou ou alterou depois de {feitoEm:dd/MM/yyyy HH:mm} será perdido. Uma cópia de segurança do estado atual " +
                    "é feita antes, e você pode desfazer logo depois. Deseja continuar?",
                    "Restaurar"))
            {
                return;
            }

            var restaurar = _contexto.RestaurarBackup();
            OperacaoEmSegundoPlano.ComEspera("Restaurando o backup…", () => restaurar.Executar(origem, senha), resultado =>
            {
                _contexto.NotificarAlteracao();

                var avisoDocumentos = resultado.DocumentosSemArquivo == 0
                    ? string.Empty
                    : $"\n\nAtenção: {resultado.DocumentosSemArquivo} documento(s) do backup não têm o arquivo correspondente — aparecem na lista, mas não abrem.";
                var escolha = MostrarEscolha("Backup restaurado",
                    $"Dados restaurados com sucesso.\n\nO estado anterior foi guardado em:\n{resultado.CaminhoCopiaSeguranca}" +
                    (resultado.DocumentosRelocalizados > 0 ? $"\n\n{resultado.DocumentosRelocalizados} documento(s) tiveram o caminho ajustado para a pasta atual." : string.Empty) +
                    avisoDocumentos, "OK", "Desfazer a restauração");
                if (escolha == 1)
                {
                    OperacaoEmSegundoPlano.ComEspera("Voltando ao estado anterior…",
                        () => restaurar.Executar(resultado.CaminhoCopiaSeguranca, restaurar.SenhaDasCopias()), _ =>
                        {
                            _contexto.NotificarAlteracao();
                            MostrarInformacao("Restauração desfeita", "Os dados voltaram a ser os de antes da restauração.");
                        });
                }
            });
        });

    /// <summary>Data do backup pelo nome (Assetly-Backup-2026-12-06_143000) ou, se renomeado, pela data do arquivo.</summary>
    private static DateTime DataDoBackup(string caminho) =>
        DateTime.TryParseExact(Path.GetFileNameWithoutExtension(caminho.TrimEnd('\\', '/')).Replace("Assetly-Backup-", string.Empty, StringComparison.Ordinal),
            "yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var data)
            ? data
            : Directory.Exists(caminho) ? Directory.GetLastWriteTime(caminho) : File.GetLastWriteTime(caminho);

    private void RestaurarBackup()
    {
        var destino = _contexto.ObterConfiguracaoBackup().Executar().CaminhoDestino;
        var pasta = SelecionarPasta("Selecione a pasta do backup (Assetly-Backup-…)", destino);
        if (pasta is null)
        {
            return;
        }

        ConfirmarERestaurar(pasta, senha: null);
    }
}
