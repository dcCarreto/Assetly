using Assetly.Infraestrutura.Seguranca;
using Shouldly;

namespace Assetly.Testes.Infraestrutura;

public class BloqueioWindowsHelloTests
{
    [Fact]
    public void EscolhaDoWindowsHelloFicaComOPinESobreviveATroca()
    {
        var bloqueio = new BloqueioPin(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}", "bloqueio.json"));
        Should.Throw<InvalidOperationException>(() => bloqueio.DefinirWindowsHello(true)); // sem PIN, não
        bloqueio.WindowsHello.ShouldBeFalse();

        bloqueio.Definir("1234", "1234");
        bloqueio.DefinirWindowsHello(true);
        bloqueio.WindowsHello.ShouldBeTrue();
        bloqueio.Conferir("1234").ShouldBeTrue();

        bloqueio.Definir("98765", "98765");
        bloqueio.WindowsHello.ShouldBeTrue();
        bloqueio.Conferir("98765").ShouldBeTrue();

        bloqueio.Remover();
        bloqueio.WindowsHello.ShouldBeFalse();
    }
}
