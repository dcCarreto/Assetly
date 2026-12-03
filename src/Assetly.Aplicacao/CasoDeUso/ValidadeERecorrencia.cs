using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Manutencao;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Validade de um documento (CNH, passaporte, apólice...): avisa antes de vencer.</summary>
public sealed class DefinirValidadeDocumento(IRepositorioDocumento repositorio)
{
    public void Executar(DocumentoId id, DateOnly? validoAte)
    {
        var documento = repositorio.BuscarPorId(id) ?? throw new Excecao.RecursoNaoEncontradoExcecao("documento não encontrado.");
        documento.DefinirValidade(validoAte);
        repositorio.Salvar(documento);
    }
}

/// <summary>Repetição de uma manutenção a cada tantos meses: ao concluir, a próxima é agendada sozinha.</summary>
public sealed class DefinirRecorrenciaManutencao(IRepositorioManutencao repositorio)
{
    public void Executar(ManutencaoId id, int? meses)
    {
        var manutencao = ApoioCasosUso.ExigirManutencao(repositorio, id);
        manutencao.DefinirRecorrencia(meses);
        repositorio.Salvar(manutencao);
    }
}
