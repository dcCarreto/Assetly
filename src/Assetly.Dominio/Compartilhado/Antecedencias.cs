namespace Assetly.Dominio.Compartilhado;

/// <summary>Com quantos dias de antecedência cada vencimento vira aviso. O usuário ajusta em Configurações; estes são os padrões.</summary>
public sealed record AntecedenciaAvisos(
    int Garantias = 30,
    int Manutencoes = 7,
    int ContasDeBens = 7,
    int LicenciamentoESeguroVeiculo = 30,
    int RevisaoVeiculo = 15,
    int SeguroImovel = 30,
    int ContratoAluguel = 60,
    int Convenios = 30,
    int Documentos = 30,
    int Financeiro = 3)
{
    public const int Maximo = 365;

    public AntecedenciaAvisos Validar()
    {
        var valores = new[] { Garantias, Manutencoes, ContasDeBens, LicenciamentoESeguroVeiculo, RevisaoVeiculo, SeguroImovel, ContratoAluguel, Convenios, Documentos, Financeiro };
        return valores.Any(v => v is < 0 or > Maximo) ? throw new ArgumentException($"a antecedência dos avisos deve ser de 0 a {Maximo} dias.") : this;
    }
}

/// <summary>As antecedências em uso (carregadas da configuração do usuário ao abrir e ao salvar).</summary>
public static class Antecedencias
{
    public static AntecedenciaAvisos Atual { get; private set; } = new();

    public static void Definir(AntecedenciaAvisos antecedencias) => Atual = (antecedencias ?? new AntecedenciaAvisos()).Validar();
}
