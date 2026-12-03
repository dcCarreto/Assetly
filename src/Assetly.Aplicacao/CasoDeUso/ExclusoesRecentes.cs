using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Documento;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>
/// Desfazer exclusões (lançamentos, investimentos, empréstimos, garantias, documentos, convênios...) por
/// <see cref="DiasRetencao"/> dias. Os bens têm a própria lixeira (<see cref="LixeiraBens"/>); aqui fica todo o resto.
/// </summary>
public sealed class ExclusoesRecentes(IRegistroExclusoes registro, IRepositorioDocumento documentos, IArmazenamentoDocumento armazenamento)
{
    public const int DiasRetencao = 30;

    public ExclusaoEmAndamento Iniciar(string descricao, DateTimeOffset agora) => registro.Iniciar(descricao, agora);

    public IReadOnlyList<ExclusaoRecente> Listar() => registro.Listar();

    public void Desfazer(Guid lote) => registro.Desfazer(lote);

    /// <summary>Apaga de vez: o lote some e os arquivos que ninguém mais usa são removidos.</summary>
    public void ExcluirDefinitivamente(Guid lote)
    {
        foreach (var arquivo in registro.Esquecer(lote))
        {
            ApoioCasosUso.RemoverArquivoSemReferencia(documentos, armazenamento, new CaminhoDocumentoLocal(arquivo));
        }
    }

    public int EsvaziarVencidas(DateTimeOffset agora)
    {
        var vencidas = registro.Listar().Where(e => e.Em.AddDays(DiasRetencao) <= agora).ToList();
        vencidas.ForEach(e => ExcluirDefinitivamente(e.Lote));
        return vencidas.Count;
    }

    /// <summary>Arquivos que uma exclusão ainda pode precisar (a limpeza da pasta de documentos não pode apagá-los).</summary>
    public IReadOnlyList<string> ArquivosGuardados() => registro.Listar().SelectMany(e => e.Arquivos).ToList();
}
