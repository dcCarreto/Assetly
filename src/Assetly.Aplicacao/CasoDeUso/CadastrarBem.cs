using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;

namespace Assetly.Aplicacao.CasoDeUso;

public sealed class CadastrarBem(IRepositorioBem repositorioBem, TimeProvider? relogio = null)
{
    private readonly IRepositorioBem _repositorioBem = repositorioBem ?? throw new ArgumentNullException(nameof(repositorioBem), "repositório de bens é obrigatório");

    public Bem Executar(CadastrarBemComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var nome = new NomeBem(comando.Nome);

        var bem = Bem.Criar(nome, comando.Tipo);
        bem.AtualizarCompra(comando.CompradoEm, ApoioCasosUso.DinheiroOpcional(comando.PrecoCompra, comando.CodigoMoeda));
        bem.AtualizarObservacoes(comando.Observacoes);
        ApoioCasosUso.AplicarDetalhes(bem, comando.Inventario, comando.ValorAtual, comando.ValorAtualEm, comando.CodigoMoeda, comando.TaxaDepreciacao,
            DateOnly.FromDateTime((relogio ?? TimeProvider.System).GetLocalNow().DateTime));
        bem.DefinirResponsavel(ApoioCasosUso.ExigirResponsavel(_repositorioBem, comando.Responsavel, bem.Id));
        _repositorioBem.Salvar(bem);
        return bem;
    }
}
