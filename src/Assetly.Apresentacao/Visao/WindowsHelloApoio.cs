using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.Security.Credentials.UI;

namespace Assetly.Apresentacao.Visao;

/// <summary>Windows Hello (rosto, digital ou PIN do Windows) para desbloquear o Assetly. Nada sai do computador: quem confere é o
/// próprio Windows.</summary>
internal static class WindowsHelloApoio
{
    internal static bool Disponivel()
    {
        try
        {
            return Esperar(UserConsentVerifier.CheckAvailabilityAsync().AsTask()) == UserConsentVerifierAvailability.Available;
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Verdadeiro só quando o Windows confirmou a pessoa; cancelar, falhar ou não ter Hello dá falso.</summary>
    internal static bool Verificar(string mensagem)
    {
        try
        {
            var dono = DialogoApoio.DonoDialogo();
            var operacao = dono is null
                ? UserConsentVerifier.RequestVerificationAsync(mensagem).AsTask()
                : UserConsentVerifierInterop.RequestVerificationForWindowAsync(new WindowInteropHelper(dono).Handle, mensagem).AsTask();
            return Esperar(operacao) == UserConsentVerificationResult.Verified;
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Espera sem travar a janela (o Windows mostra o próprio diálogo enquanto isso).</summary>
    private static T Esperar<T>(Task<T> tarefa)
    {
        if (!tarefa.IsCompleted && Application.Current?.Dispatcher is { } despachante && despachante.CheckAccess())
        {
            var quadro = new DispatcherFrame();
            tarefa.ContinueWith(_ => quadro.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(quadro);
        }

        return tarefa.GetAwaiter().GetResult();
    }
}
