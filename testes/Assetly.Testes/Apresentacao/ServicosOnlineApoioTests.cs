using System.Windows.Controls;
using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class ServicosOnlineApoioTests
{
    /// <summary>O botão Buscar do CEP lê o campo dentro da consulta: antes isso dava "o thread de chamada não pode acessar
    /// este objeto". A espera também não pode travar a tela (await sem ConfigureAwait).</summary>
    [Fact]
    public void ConsultaLeOCampoDaTelaSemTravar() => InterfaceWpf.Executar(() =>
    {
        var cep = new TextBox { Text = "13471-270" };
        var lido = ServicosOnlineApoio.Consultar(async () =>
        {
            var texto = cep.Text;
            await Task.Delay(1);
            return texto;
        });
        lido.ShouldBe("13471-270");
    });
}
