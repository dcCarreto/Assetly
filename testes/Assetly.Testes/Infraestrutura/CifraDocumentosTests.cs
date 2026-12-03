using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Assetly.Infraestrutura.Armazenamento;
using Assetly.Infraestrutura.Seguranca;
using Shouldly;

namespace Assetly.Testes.Infraestrutura;

public class CifraDocumentosTests
{
    [Fact]
    public void DocumentoCifradoNoDiscoSaiLegivelNoBackupENaAbertura()
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}");
        var contexto = ContextoAplicacao.Isolado(pasta, semearDadosFicticios: false);
        var tv = contexto.CadastrarBem().Executar(new CadastrarBemComando("TV", TipoBem.Eletronico, null, null, null, null));
        var legivel = Path.Combine(Path.GetTempPath(), $"antes-{Guid.NewGuid()}.txt");
        File.WriteAllText(legivel, "nota de antes");
        var antigo = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(tv.Id, TipoDocumento.NotaFiscal, "Antes", legivel, new DateOnly(2026, 1, 1)));
        CifraDocumentos.EstaCifrado(antigo.CaminhoLocal.Valor).ShouldBeFalse();

        contexto.CifraDocumentos.Ativar();
        contexto.ProtegerDocumentosRecebidos().ShouldBe(1); // o que já existia
        var novoOrigem = Path.Combine(Path.GetTempPath(), $"depois-{Guid.NewGuid()}.txt");
        File.WriteAllText(novoOrigem, "nota de depois");
        var novo = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(tv.Id, TipoDocumento.NotaFiscal, "Depois", novoOrigem, new DateOnly(2026, 1, 2)));

        foreach (var arquivo in new[] { antigo.CaminhoLocal.Valor, novo.CaminhoLocal.Valor })
        {
            CifraDocumentos.EstaCifrado(arquivo).ShouldBeTrue();
            File.ReadAllText(arquivo).ShouldNotContain("nota de");
        }

        File.ReadAllText(CifraDocumentos.CopiaLegivel(novo.CaminhoLocal.Valor, Path.Combine(pasta, "abertos"))).ShouldBe("nota de depois");

        var servico = new ServicoBackupLocal();
        var arquivoBackup = Path.Combine(pasta, "backup.assetly");
        servico.GerarArquivo(contexto.ArquivoBanco, contexto.DiretorioDocumentos, arquivoBackup, "senha-forte-123");
        var conteudos = servico.Ler(arquivoBackup, contexto.DiretorioDocumentos, "senha-forte-123",
            (_, documentos) => Directory.GetFiles(documentos).Select(File.ReadAllText).Order().ToList());
        conteudos.ShouldBe(["nota de antes", "nota de depois"]);

        CifraDocumentos.DecifrarTodos(contexto.DiretorioDocumentos).ShouldBe(2);
        File.ReadAllText(novo.CaminhoLocal.Valor).ShouldBe("nota de depois");
    }
}
