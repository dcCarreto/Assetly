using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Dominio.Backup;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class JuntarSincronizacaoTests
{
    [Fact]
    public void JuntarTrazOQueSoExisteNaPastaSemPerderOQueSoExisteAqui()
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"assetly-nuvem-{Guid.NewGuid()}");
        Directory.CreateDirectory(pasta);
        var casa = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        var trabalho = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
        casa.ConfigurarSincronizacao().Ativar(pasta);
        trabalho.ConfigurarSincronizacao().Ativar(pasta);

        casa.CadastrarBem().Executar(new CadastrarBemComando("Geladeira", TipoBem.Eletrodomestico, null, null, null, null));
        casa.SincronizarDados().Executar(_ => EscolhaConflito.Cancelar).Acao.ShouldBe(AcaoSincronizacao.Enviar);
        trabalho.SincronizarDados().Executar(_ => EscolhaConflito.Cancelar).Acao.ShouldBe(AcaoSincronizacao.Receber);

        // Os dois mudam: a casa cadastra um notebook com a nota; o trabalho, uma bicicleta.
        var notebook = casa.CadastrarBem().Executar(new CadastrarBemComando("Notebook", TipoBem.Eletronico, null, null, null, null));
        var nota = Path.Combine(Path.GetTempPath(), $"nota-{Guid.NewGuid()}.pdf");
        File.WriteAllText(nota, "nota do notebook");
        casa.RegistrarDocumento().Executar(new RegistrarDocumentoComando(notebook.Id, TipoDocumento.NotaFiscal, "Nota", nota, DateOnly.FromDateTime(DateTime.Today)));
        casa.SincronizarDados().Executar(_ => EscolhaConflito.Cancelar).Acao.ShouldBe(AcaoSincronizacao.Enviar);
        trabalho.CadastrarBem().Executar(new CadastrarBemComando("Bicicleta", TipoBem.Outro, null, null, null, null));

        trabalho.SincronizarDados().Executar(_ => EscolhaConflito.Juntar).Executada.ShouldBeTrue();

        trabalho.ListarBens().Executar().Select(b => b.Nome.Valor).Order().ShouldBe(["Bicicleta", "Geladeira", "Notebook"]);
        var documento = trabalho.ListarDocumentos().Executar().Single();
        documento.Status.ShouldNotBe(StatusDocumento.Ausente);
        File.ReadAllText(documento.CaminhoLocal.Valor).ShouldBe("nota do notebook");

        // A casa recebe o resultado juntado, sem conflito.
        casa.SincronizarDados().Executar(_ => EscolhaConflito.Cancelar).Acao.ShouldBe(AcaoSincronizacao.Receber);
        casa.ListarBens().Executar().Count.ShouldBe(3);
    }
}
