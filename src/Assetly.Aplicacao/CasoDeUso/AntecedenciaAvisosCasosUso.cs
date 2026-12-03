using Assetly.Dominio.Compartilhado;

namespace Assetly.Aplicacao.CasoDeUso;

public interface IRepositorioAntecedencias
{
    AntecedenciaAvisos Obter();

    void Salvar(AntecedenciaAvisos antecedencias);
}

/// <summary>Salva as antecedências dos avisos e passa a usá-las (os alertas são refeitos no próximo ciclo).</summary>
public sealed class DefinirAntecedencias(IRepositorioAntecedencias repositorio)
{
    public AntecedenciaAvisos Executar(AntecedenciaAvisos antecedencias)
    {
        ArgumentNullException.ThrowIfNull(antecedencias);
        antecedencias.Validar();
        repositorio.Salvar(antecedencias);
        Antecedencias.Definir(antecedencias);
        return antecedencias;
    }
}
