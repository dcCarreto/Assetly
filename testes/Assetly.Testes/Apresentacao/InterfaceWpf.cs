using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace Assetly.Testes.Apresentacao;

/// <summary>Uma thread STA com a aplicação do Assetly carregada (tema e estilos de App.xaml), sem janela — os testes da
/// camada de interface rodam nela, como o autoteste do programa. O programa em si nunca é iniciado e diálogos são
/// bloqueados: nada aparece na tela e nada toca nos dados do usuário.</summary>
internal static class InterfaceWpf
{
    private static readonly Lazy<Dispatcher> Despachante = new(Iniciar);

    internal static void Executar(Action acao)
    {
        ExceptionDispatchInfo? falha = null;
        Despachante.Value.Invoke(() =>
        {
            try
            {
                acao();
            }
            catch (Exception excecao)
            {
                falha = ExceptionDispatchInfo.Capture(excecao);
            }
        });
        falha?.Throw();
    }

    private static Dispatcher Iniciar()
    {
        Dispatcher? despachante = null;
        using var pronto = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            // Application comum, só com o tema: criar o App do Assetly agenda o OnStartup dele, que inicializaria o programa de
            // verdade (ambiente de produção, banco do usuário, janela, chamar a instância já aberta para a frente).
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var tema in new[] { "Cores.xaml", "Tema.xaml" })
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Assetly;component/Temas/{tema}") });
            }

            // Erros registrados pelos testes vão para uma pasta temporária, não para o log de produção do usuário.
            Assetly.Apresentacao.RegistroErros.DiretorioLogs = Path.Combine(Path.GetTempPath(), "assetly-testes-logs");
            // Teste nunca abre janela na área de trabalho de quem roda: um diálogo (erro, confirmação...) falha o teste.
            Assetly.Apresentacao.Visao.DialogoApoio.InterceptarDialogo = janela =>
                throw new InvalidOperationException($"o teste tentou abrir o diálogo \"{janela.Title}\" na tela");
            despachante = Dispatcher.CurrentDispatcher;
            pronto.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Testes de interface (STA)"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        pronto.Wait();
        return despachante!;
    }
}
