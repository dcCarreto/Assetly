using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Saude;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Pedido de reembolso de um gasto de saúde e quanto o plano devolveu (zero = negado).</summary>
public sealed class DefinirReembolsoGastoSaude(IRepositorioGastoSaude repositorio)
{
    public GastoSaude Executar(GastoSaudeId id, DateOnly? pedidoEm, decimal? valorReembolsado)
    {
        var gasto = ApoioCasosUso.ExigirGastoSaude(repositorio, id);
        gasto.DefinirReembolso(pedidoEm, valorReembolsado);
        repositorio.Salvar(gasto);
        return gasto;
    }
}

/// <summary>Mensalidade, beneficiários, carências e CNPJ da operadora de um convênio.</summary>
public sealed class DefinirPlanoConvenio(IRepositorioSaude repositorio)
{
    public Saude Executar(SaudeId id, PlanoConvenio plano)
    {
        var convenio = ApoioCasosUso.ExigirSaude(repositorio, id);
        convenio.DefinirPlano(plano);
        repositorio.Salvar(convenio);
        return convenio;
    }
}

/// <summary>
/// Lança como gasto de saúde (tipo plano de saúde, dedutível, com a operadora como prestador) cada mensalidade de convênio
/// que já venceu e ainda não foi lançada. Roda ao abrir o programa e no ciclo de atualização; como o convênio guarda até
/// que mês já lançou, excluir uma mensalidade não a faz voltar.
/// </summary>
public sealed class LancarMensalidadesConvenios(IRepositorioSaude convenios, IRepositorioGastoSaude gastos)
{
    public int Executar(DateOnly hoje)
    {
        var lancadas = 0;
        foreach (var convenio in convenios.Listar())
        {
            var devidas = convenio.MensalidadesDevidas(hoje);
            foreach (var vencimento in devidas)
            {
                var operadora = convenio.Fornecedor.Length > 0 ? convenio.Fornecedor : "plano de saúde";
                var gasto = GastoSaude.Registrar(convenio.BemId, TipoGastoSaude.PlanoDeSaude,
                    $"Mensalidade {operadora} {vencimento:MM/yyyy}", vencimento, convenio.Plano.Mensalidade!);
                gasto.DefinirPrestador(convenio.Fornecedor, convenio.Plano.CnpjOperadora);
                gastos.Salvar(gasto);
                convenio.RegistrarMensalidadeLancada(vencimento);
                convenios.Salvar(convenio); // a cada mês: uma falha no meio não duplica o que já foi lançado
                lancadas++;
            }
        }

        return lancadas;
    }
}
