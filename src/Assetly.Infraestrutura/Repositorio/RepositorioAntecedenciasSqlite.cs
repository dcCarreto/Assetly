using System.Text.Json;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Dominio.Compartilhado;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

/// <summary>Uma linha com as antecedências em JSON: um campo novo no futuro entra com o valor padrão.</summary>
public sealed class RepositorioAntecedenciasSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioAntecedencias
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public AntecedenciaAvisos Obter()
    {
        var json = _executor.Consultar("SELECT json FROM antecedencias WHERE id = 1", leitor => leitor.GetString(0), "Não foi possível ler os avisos").FirstOrDefault();
        try
        {
            return json is null ? new AntecedenciaAvisos() : (JsonSerializer.Deserialize<AntecedenciaAvisos>(json) ?? new AntecedenciaAvisos()).Validar();
        }
        catch (Exception excecao) when (excecao is JsonException or ArgumentException)
        {
            return new AntecedenciaAvisos();
        }
    }

    public void Salvar(AntecedenciaAvisos antecedencias) =>
        _executor.Executar("INSERT INTO antecedencias (id, json) VALUES (1, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json",
            "Não foi possível salvar os avisos", ("$json", JsonSerializer.Serialize(antecedencias)));
}
