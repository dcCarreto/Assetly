namespace Assetly.Aplicacao.Servico;

/// <summary>Informações buscadas fora do computador (além das atualizações do programa e das cotações). Cada uma só é
/// consultada pelo botão onde é usada ou, se o usuário ligar em Configurações, sozinha.</summary>
public enum ServicoOnline
{
    Cep,
    Cnpj,
    Fipe,
    Cambio,
    Feriados
}

public sealed record EnderecoCep(string Cep, string Logradouro, string Complemento, string Bairro, string Cidade, string Uf);

public sealed record EmpresaCnpj(string Cnpj, string RazaoSocial, string NomeFantasia)
{
    public string Nome => NomeFantasia.Length > 0 ? NomeFantasia : RazaoSocial;
}

public enum TipoVeiculoFipe
{
    Carro,
    Moto,
    Caminhao
}

public sealed record OpcaoFipe(string Codigo, string Nome);

public sealed record PrecoFipe(string CodigoFipe, string Marca, string Modelo, int AnoModelo, string Combustivel, decimal Valor, string MesReferencia);

/// <summary>Quanto vale 1 unidade da moeda em reais (PTAX de venda do Banco Central).</summary>
public sealed record CotacaoCambio(string Moeda, decimal Valor, DateOnly Data);

public sealed record Feriado(DateOnly Data, string Nome);

public interface IConsultasOnline
{
    /// <summary>O que é enviado e a quem, mostrado antes da primeira consulta e em Configurações.</summary>
    string Declaracao(ServicoOnline servico);

    Task<EnderecoCep?> CepAsync(string cep, CancellationToken cancelamento);

    Task<EmpresaCnpj?> CnpjAsync(string cnpj, CancellationToken cancelamento);

    Task<IReadOnlyList<OpcaoFipe>> MarcasFipeAsync(TipoVeiculoFipe tipo, CancellationToken cancelamento);

    Task<IReadOnlyList<OpcaoFipe>> ModelosFipeAsync(TipoVeiculoFipe tipo, string marca, CancellationToken cancelamento);

    Task<IReadOnlyList<OpcaoFipe>> AnosFipeAsync(TipoVeiculoFipe tipo, string marca, string modelo, CancellationToken cancelamento);

    /// <summary>Anos e combustíveis de um código FIPE (ex.: 001004-9 → "2014-1" = 2014 gasolina).</summary>
    Task<IReadOnlyList<OpcaoFipe>> AnosPorCodigoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, CancellationToken cancelamento);

    Task<PrecoFipe?> PrecoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, string ano, CancellationToken cancelamento);

    /// <summary>Preço escolhendo marca, modelo e ano (o resultado traz o código FIPE).</summary>
    Task<PrecoFipe?> PrecoFipeModeloAsync(TipoVeiculoFipe tipo, string marca, string modelo, string ano, CancellationToken cancelamento);

    /// <summary>Última cotação de cada moeda até a data (as que falharem ficam de fora).</summary>
    Task<IReadOnlyList<CotacaoCambio>> CambioAsync(IReadOnlyCollection<string> moedas, DateOnly ate, CancellationToken cancelamento);

    Task<IReadOnlyList<Feriado>> FeriadosAsync(int ano, CancellationToken cancelamento);
}
