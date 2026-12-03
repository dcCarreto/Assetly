namespace Assetly.Aplicacao.Repositorio;

/// <summary>Uma exclusão feita pelo usuário que ainda pode ser desfeita: o que foi apagado (com o que foi em cascata) e os
/// arquivos de documento que ficaram guardados.</summary>
public sealed record ExclusaoRecente(Guid Lote, string Descricao, DateTimeOffset Em, int Registros, IReadOnlyList<string> Arquivos);

/// <summary>Exclusão em andamento: o que for apagado até o <see cref="IDisposable.Dispose"/> entra no lote.</summary>
public sealed class ExclusaoEmAndamento(Guid lote, Action encerrar) : IDisposable
{
    private bool _encerrada;

    public Guid Lote { get; } = lote;

    public void Dispose()
    {
        if (!_encerrada)
        {
            _encerrada = true;
            encerrar();
        }
    }
}

public interface IRegistroExclusoes
{
    ExclusaoEmAndamento Iniciar(string descricao, DateTimeOffset agora);

    /// <summary>Com uma exclusão em andamento, guarda o arquivo no lote (em vez de apagá-lo) e devolve verdadeiro.</summary>
    bool GuardarArquivo(string caminho);

    IReadOnlyList<ExclusaoRecente> Listar();

    /// <summary>Devolve tudo o que o lote apagou ou alterou, numa transação.</summary>
    void Desfazer(Guid lote);

    /// <summary>Esquece o lote (não dá mais para desfazer) e devolve os arquivos que ele guardava.</summary>
    IReadOnlyList<string> Esquecer(Guid lote);
}
