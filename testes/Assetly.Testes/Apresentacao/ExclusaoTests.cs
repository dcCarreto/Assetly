using Assetly.Apresentacao;
using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class ExclusaoTests
{
    /// <summary>Excluir um bem oferece o Desfazer (o aviso e o Ctrl+Z da tela principal), e desfazer devolve o bem da lixeira.</summary>
    [Fact]
    public void ExcluirBemOfereceDesfazerQueDevolveOBem() => InterfaceWpf.Executar(() =>
    {
        var contexto = ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: true);
        var bem = contexto.RepositorioBem.Listar().First();
        var anterior = ExclusaoApoio.AoExcluir;
        (string Descricao, Action Desfazer)? aviso = null;
        ExclusaoApoio.AoExcluir = (descricao, desfazer) => aviso = (descricao, desfazer);
        try
        {
            ExclusaoApoio.ExcluirBem(contexto, bem.Id, bem.Nome.Valor);
            contexto.RepositorioBem.Listar().ShouldNotContain(b => b.Id == bem.Id);
            aviso.ShouldNotBeNull().Descricao.ShouldBe(bem.Nome.Valor);

            aviso.Value.Desfazer();
            contexto.RepositorioBem.Listar().ShouldContain(b => b.Id == bem.Id);
            contexto.LixeiraBens().Listar().ShouldBeEmpty();
        }
        finally
        {
            ExclusaoApoio.AoExcluir = anterior;
        }
    });
}
