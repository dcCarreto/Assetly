using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Veiculo;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Registra o abastecimento e, se a quilometragem informada for maior que a da ficha,
/// atualiza a quilometragem do veículo: o hodômetro anotado no posto é a leitura mais frequente.</summary>
public sealed class RegistrarAbastecimento(IRepositorioVeiculo repositorioVeiculo, IRepositorioAbastecimento repositorioAbastecimento)
{
    private readonly IRepositorioVeiculo _repositorioVeiculo = repositorioVeiculo ?? throw new ArgumentNullException(nameof(repositorioVeiculo));
    private readonly IRepositorioAbastecimento _repositorioAbastecimento = repositorioAbastecimento ?? throw new ArgumentNullException(nameof(repositorioAbastecimento));

    public Abastecimento Executar(RegistrarAbastecimentoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var veiculo = ApoioCasosUso.ExigirVeiculo(_repositorioVeiculo, comando.BemId);
        var abastecimento = Abastecimento.Registrar(comando.BemId, comando.Data, comando.Quilometragem, comando.Litros,
            Dinheiro.De(comando.Valor, comando.CodigoMoeda), comando.Combustivel, comando.TanqueCheio, comando.Posto);
        _repositorioAbastecimento.Salvar(abastecimento);

        if (veiculo.AvancarQuilometragem(comando.Quilometragem))
        {
            _repositorioVeiculo.Salvar(veiculo);
        }

        return abastecimento;
    }

    /// <summary>Salto de mais que isto desde o abastecimento anterior parece erro de digitação (um zero a mais).</summary>
    public const int SaltoSuspeitoKm = 5000;

    /// <summary>Aviso antes de salvar quando o hodômetro destoa do abastecimento anterior (ou da ficha, no primeiro): menor que
    /// ele ou um salto grande. Nulo quando parece certo.</summary>
    public static string? AvisoHodometro(IEnumerable<Abastecimento> doVeiculo, DateOnly data, int km, AbastecimentoId? editando, int kmFicha)
    {
        var anterior = doVeiculo.Where(a => a.Id != editando && a.Data <= data).OrderByDescending(a => a.Data).ThenByDescending(a => a.Quilometragem)
            .FirstOrDefault();
        if (anterior is not null)
        {
            return km < anterior.Quilometragem
                ? $"o hodômetro ({km:N0} km) é menor que o do abastecimento de {anterior.Data:dd/MM/yyyy} ({anterior.Quilometragem:N0} km)."
                : km - anterior.Quilometragem > SaltoSuspeitoKm
                    ? $"são {km - anterior.Quilometragem:N0} km desde o abastecimento de {anterior.Data:dd/MM/yyyy} ({anterior.Quilometragem:N0} km). Um zero a mais?"
                    : null;
        }

        return kmFicha > 0 && km - kmFicha > SaltoSuspeitoKm
            ? $"são {km - kmFicha:N0} km a mais que a ficha do veículo ({kmFicha:N0} km). Um zero a mais?"
            : null;
    }
}
