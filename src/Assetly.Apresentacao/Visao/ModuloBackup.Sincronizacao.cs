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
    /// <summary>Ao abrir o programa: envia ou recebe (com o painel de espera — receber substitui os dados) e, se os
    /// dois lados mudaram, pergunta ao usuário.</summary>
    internal void SincronizarAoAbrir()
    {
        var sincronizacao = _contexto.SincronizacaoAutomatica;
        if (!sincronizacao.Ativa)
        {
            return;
        }

        var agora = DateTimeOffset.Now;
        OperacaoEmSegundoPlano.ComEspera("Sincronizando com a pasta da nuvem…",
            () => sincronizacao.AoAbrir(agora, NaInterface<Aplicacao.Servico.MetadadosSincronizacao, EscolhaConflito>(PerguntarConflito)),
            situacao =>
            {
                AplicarSincronizacao(situacao);
                _atualizarTela();
            });
    }

    /// <summary>Ao fechar: espera a operação em andamento (um backup automático, por exemplo) terminar, envia as
    /// alterações para a pasta sincronizada e só então chama <paramref name="fechar"/> — que é sempre chamado,
    /// mesmo se a sincronização falhar.</summary>
    internal void FinalizarAntesDeFechar(Action fechar)
    {
        var sincronizacao = _contexto.SincronizacaoAutomatica;
        if (!sincronizacao.Ativa && !OperacaoEmSegundoPlano.EmAndamento)
        {
            fechar();
            return;
        }

        OperacaoEmSegundoPlano.ComEspera(sincronizacao.Ativa ? "Enviando suas alterações para a pasta sincronizada…" : "Concluindo o backup em andamento…",
            () =>
            {
                try
                {
                    return sincronizacao.AoFechar(DateTimeOffset.Now);
                }
                catch (Exception excecao) when (excecao is not OutOfMemoryException)
                {
                    return new SituacaoSincronizacao(false, null, excecao);
                }
            },
            situacao =>
            {
                if (situacao?.Falha is { } falha)
                {
                    RegistroErros.Registrar("Falha na sincronização ao fechar", falha);
                }

                fechar();
            });
    }

    private void AplicarSincronizacao(SituacaoSincronizacao? situacao)
    {
        if (situacao is null)
        {
            return;
        }

        if (situacao.Falha is not null)
        {
            if (_falhaSincronizacao is null)
            {
                RegistroErros.Registrar("Falha na sincronização automática", situacao.Falha);
            }

            _falhaSincronizacao = MensagemErro(situacao.Falha);
            return;
        }

        _falhaSincronizacao = null;
        _avisoSincronizacao = situacao.Aviso;
        if (situacao.DadosRecebidos)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void Sincronizar(bool manual)
    {
        OperacaoEmSegundoPlano.ComEspera("Sincronizando com a pasta da nuvem…",
            () => _contexto.SincronizarDados().Executar(NaInterface<Aplicacao.Servico.MetadadosSincronizacao, EscolhaConflito>(PerguntarConflito)),
            resultado =>
            {
                _falhaSincronizacao = null;
                _avisoSincronizacao = resultado.Acao == AcaoSincronizacao.Conflito && !resultado.Executada
                    ? SincronizacaoAutomatica.AvisoConflito
                    : null;
                if (resultado.Acao == AcaoSincronizacao.Receber && resultado.Executada)
                {
                    _contexto.NotificarAlteracao();
                }

                _atualizarTela();
                if (manual)
                {
                    MostrarInformacao("Sincronização", resultado.Acao switch
                    {
                        AcaoSincronizacao.Enviar => "Suas alterações foram enviadas para a pasta sincronizada.",
                        AcaoSincronizacao.Receber => $"Os dados de \"{resultado.Remoto?.Dispositivo}\" foram trazidos para este computador (o estado anterior foi guardado na pasta de segurança).",
                        AcaoSincronizacao.Conflito => "Sincronização cancelada: nada foi alterado.",
                        _ => "Tudo em dia: os dados deste computador e da pasta sincronizada são iguais."
                    });
                }
            });
    }

    /// <summary>Pergunta feita de dentro de uma operação em segundo plano: o diálogo precisa abrir na thread da interface.</summary>
    private static Func<TEntrada, TSaida> NaInterface<TEntrada, TSaida>(Func<TEntrada, TSaida> pergunta) =>
        entrada => Application.Current.Dispatcher.Invoke(() => pergunta(entrada));

    private static EscolhaConflito PerguntarConflito(Aplicacao.Servico.MetadadosSincronizacao remoto)
    {
        var escolha = MostrarEscolha("Sincronização — os dois lados mudaram",
            $"Os dados mudaram neste computador e também em \"{remoto.Dispositivo}\" (enviado em {Formatador.DataHora(remoto.GravadoEm.LocalDateTime)}) desde a última sincronização.\n\n" +
            "\"Juntar os dois\" traz para cá o que só existe na pasta e envia o resultado: nada é apagado, e um registro alterado nos dois lados fica " +
            "com a versão da pasta. O que foi excluído desde a última sincronização, aqui ou no outro computador, volta: exclua de novo depois. \"Manter deste computador\" substitui a cópia da pasta; " +
            "\"Usar a da pasta\" substitui os dados daqui. Antes de mudar os dados daqui, o estado atual vai para a pasta de segurança.",
            "Juntar os dois", "Manter deste computador", "Usar a da pasta", "Decidir depois");
        return escolha switch
        {
            0 => EscolhaConflito.Juntar,
            1 => EscolhaConflito.ManterDesteComputador,
            2 => EscolhaConflito.UsarDaPasta,
            _ => EscolhaConflito.Cancelar
        };
    }

    private void EscolherPastaSincronizacao()
    {
        var atual = _contexto.ConfigurarSincronizacao().Obter().Pasta;
        var pasta = SelecionarPasta("Pasta sincronizada com a nuvem (OneDrive, Google Drive, Dropbox…)", atual);
        if (pasta is null)
        {
            return;
        }

        if (_contexto.DestinoBackupConflitaComDados(pasta))
        {
            throw new InvalidOperationException("a pasta de sincronização não pode ficar dentro da pasta de dados do Assetly.");
        }

        _contexto.ConfigurarSincronizacao().Ativar(pasta);
        Sincronizar(manual: true);
    }

    private void DesligarSincronizacao()
    {
        _contexto.ConfigurarSincronizacao().Desativar();
        _falhaSincronizacao = null;
        _avisoSincronizacao = null;
        _atualizarTela();
    }
}
