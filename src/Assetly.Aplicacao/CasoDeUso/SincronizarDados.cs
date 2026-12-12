using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Backup;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Resultado de uma sincronização.</summary>
public sealed record ResultadoSincronizacao(AcaoSincronizacao Acao, bool Executada, MetadadosSincronizacao? Remoto);

/// <summary>Escolha do usuário quando os dois lados mudaram.</summary>
public enum EscolhaConflito
{
    ManterDesteComputador,
    UsarDaPasta,

    /// <summary>Traz para cá o que a pasta tem (novos são criados; os existentes nos dois lados ficam com a versão da pasta;
    /// nada é apagado) e envia o resultado.</summary>
    Juntar,
    Cancelar
}

/// <summary>
/// Sincroniza os dados com a cópia na pasta sincronizada (ver <see cref="ConfiguracaoSincronizacao"/>):
/// envia quando só este computador mudou, recebe (restaurando, com cópia de segurança) quando só a
/// pasta mudou e pergunta ao usuário quando os dois mudaram. Usa a senha dos backups, se configurada.
/// </summary>
public sealed class SincronizarDados(
    IRepositorioConfiguracaoSincronizacao repositorioSincronizacao,
    IRepositorioConfiguracaoBackup repositorioBackup,
    ExportarDados exportarDados,
    ISincronizacaoPasta pasta,
    RestaurarBackup restaurarBackup,
    IProtecaoSenha? protecaoSenha,
    string arquivoBanco,
    string diretorioDocumentos,
    string nomeDispositivo,
    ImportarDados? importarDados = null,
    Func<string, string?, string>? exportarCopia = null,
    Func<string>? criarCopiaSeguranca = null,
    TimeProvider? relogio = null)
{
    private DateTimeOffset Agora => (relogio ?? TimeProvider.System).GetLocalNow();

    /// <summary>Juntar exige ler a cópia da pasta como exportação e importá-la aqui.</summary>
    public bool PodeJuntar => importarDados is not null && exportarCopia is not null;

    private readonly IRepositorioConfiguracaoSincronizacao _repositorioSincronizacao = repositorioSincronizacao ?? throw new ArgumentNullException(nameof(repositorioSincronizacao));
    private readonly IRepositorioConfiguracaoBackup _repositorioBackup = repositorioBackup ?? throw new ArgumentNullException(nameof(repositorioBackup));
    private readonly ExportarDados _exportarDados = exportarDados ?? throw new ArgumentNullException(nameof(exportarDados));
    private readonly ISincronizacaoPasta _pasta = pasta ?? throw new ArgumentNullException(nameof(pasta));
    private readonly RestaurarBackup _restaurarBackup = restaurarBackup ?? throw new ArgumentNullException(nameof(restaurarBackup));

    /// <param name="resolverConflito">Chamado só quando os dois lados mudaram.</param>
    /// <param name="permitirReceber">Falso nos envios automáticos (durante o uso e ao fechar): só envia —
    /// os dados deste computador nunca são substituídos sem o usuário estar abrindo o programa ou pedindo.
    /// Uma mudança vinda da pasta fica para a próxima abertura ou "Sincronizar agora".</param>
    public ResultadoSincronizacao Executar(Func<MetadadosSincronizacao, EscolhaConflito> resolverConflito, bool permitirReceber = true)
    {
        ArgumentNullException.ThrowIfNull(resolverConflito);
        var configuracao = _repositorioSincronizacao.Obter();
        if (!configuracao.Ativa || string.IsNullOrWhiteSpace(configuracao.Pasta))
        {
            throw new InvalidOperationException("a sincronização está desligada. Escolha a pasta sincronizada no módulo Backup.");
        }

        if (!Directory.Exists(configuracao.Pasta))
        {
            throw new InvalidOperationException($"a pasta de sincronização não está acessível: {configuracao.Pasta}");
        }

        var senha = SenhaBackup.Obter(_repositorioBackup.Obter(), protecaoSenha);
        var impressaoLocal = _exportarDados.ImpressaoDigital();
        var remoto = _pasta.LerMetadados(configuracao.Pasta);
        var acao = configuracao.Decidir(impressaoLocal, remoto?.Impressao);
        if (acao == AcaoSincronizacao.Conflito && configuracao.UltimaImpressao is null && _exportarDados.SemDados())
        {
            // Computador novo (nada cadastrado, nunca sincronizado): simplesmente recebe os dados da pasta.
            acao = AcaoSincronizacao.Receber;
        }

        if (acao == AcaoSincronizacao.Receber && !permitirReceber)
        {
            // Sem registrar nada: a mudança da pasta continua pendente para a próxima sincronização que pode receber.
            return new ResultadoSincronizacao(AcaoSincronizacao.Receber, false, remoto);
        }

        if (acao == AcaoSincronizacao.Conflito)
        {
            var escolha = resolverConflito(remoto!);
            if (escolha == EscolhaConflito.Juntar)
            {
                Juntar(configuracao, remoto!, senha);
                return new ResultadoSincronizacao(AcaoSincronizacao.Enviar, true, remoto);
            }

            acao = escolha switch
            {
                EscolhaConflito.ManterDesteComputador => AcaoSincronizacao.Enviar,
                EscolhaConflito.UsarDaPasta => AcaoSincronizacao.Receber,
                _ => AcaoSincronizacao.Conflito
            };
            if (acao == AcaoSincronizacao.Conflito)
            {
                return new ResultadoSincronizacao(AcaoSincronizacao.Conflito, false, remoto);
            }
        }

        switch (acao)
        {
            case AcaoSincronizacao.Enviar:
                _pasta.Enviar(configuracao.Pasta, arquivoBanco, diretorioDocumentos, senha,
                    new MetadadosSincronizacao(impressaoLocal, nomeDispositivo, Agora, senha is not null));
                configuracao.RegistrarSincronizacao(impressaoLocal, Agora);
                break;

            case AcaoSincronizacao.Receber:
                if (remoto!.Criptografado && senha is null)
                {
                    throw new InvalidOperationException(
                        "a cópia na pasta sincronizada é protegida por senha. Ative a proteção por senha dos backups (módulo Backup) com a mesma senha usada no outro computador.");
                }

                ComASenhaDoOutro(remoto, () => _restaurarBackup.Executar(_pasta.CaminhoCopia(configuracao.Pasta), remoto.Criptografado ? senha : null));
                configuracao = _repositorioSincronizacao.Obter();
                configuracao.RegistrarSincronizacao(_exportarDados.ImpressaoDigital(), Agora);
                break;

            default:
                configuracao.RegistrarSincronizacao(impressaoLocal, Agora);
                break;
        }

        _repositorioSincronizacao.Salvar(configuracao);
        return new ResultadoSincronizacao(acao, acao != AcaoSincronizacao.NadaAFazer, remoto);
    }

    /// <summary>"Senha incorreta" ao abrir a cópia da pasta quer dizer que o outro computador usa outra senha de backup.</summary>
    private static T ComASenhaDoOutro<T>(MetadadosSincronizacao remoto, Func<T> abrir)
    {
        try
        {
            return abrir();
        }
        catch (InvalidOperationException falha) when (Causas(falha).Any(e => e.Message.StartsWith("senha incorreta", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"a cópia enviada por \"{remoto.Dispositivo}\" usa outra senha de backup. A senha dos backups (módulo Backup) " +
                                                "precisa ser a mesma nos dois computadores. Nada foi alterado.", falha);
        }
    }

    private static IEnumerable<Exception> Causas(Exception? excecao)
    {
        for (; excecao is not null; excecao = excecao.InnerException)
        {
            yield return excecao;
        }
    }

    private void Juntar(ConfiguracaoSincronizacao configuracao, MetadadosSincronizacao remoto, string? senha)
    {
        if (!PodeJuntar)
        {
            throw new InvalidOperationException("juntar não está disponível aqui.");
        }

        if (remoto.Criptografado && senha is null)
        {
            throw new InvalidOperationException(
                "a cópia na pasta sincronizada é protegida por senha. Ative a proteção por senha dos backups (módulo Backup) com a mesma senha usada no outro computador.");
        }

        var json = ComASenhaDoOutro(remoto, () => exportarCopia!(_pasta.CaminhoCopia(configuracao.Pasta!), remoto.Criptografado ? senha : null));
        criarCopiaSeguranca?.Invoke();
        importarDados!.Executar(json);
        var impressao = _exportarDados.ImpressaoDigital();
        _pasta.Enviar(configuracao.Pasta!, arquivoBanco, diretorioDocumentos, senha,
            new MetadadosSincronizacao(impressao, nomeDispositivo, Agora, senha is not null));
        configuracao.RegistrarSincronizacao(impressao, Agora);
        _repositorioSincronizacao.Salvar(configuracao);
    }
}
