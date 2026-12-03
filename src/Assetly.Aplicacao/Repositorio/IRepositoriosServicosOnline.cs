using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;

namespace Assetly.Aplicacao.Repositorio;

/// <summary>Escolha do usuário para um serviço online neste computador. Desligado por padrão.</summary>
/// <param name="AvisoAceito">Já viu e aceitou o aviso do que é enviado e a quem.</param>
public sealed record ConfiguracaoServicoOnline(ServicoOnline Servico, bool Automatico = false, bool AvisoAceito = false, DateTimeOffset? AtualizadoEm = null,
    DateTimeOffset? FalhouEm = null, string? UltimaFalha = null)
{
    /// <summary>A última tentativa falhou (e não houve sucesso depois).</summary>
    public bool ComFalha => FalhouEm is { } falha && (AtualizadoEm is null || falha > AtualizadoEm);
}

public interface IRepositorioServicosOnline
{
    ConfiguracaoServicoOnline Obter(ServicoOnline servico);

    void Salvar(ConfiguracaoServicoOnline configuracao);
}

public interface IRepositorioCambio
{
    IReadOnlyDictionary<string, CotacaoCambio> Listar();

    void Salvar(IEnumerable<CotacaoCambio> cotacoes);
}

public interface IRepositorioFeriados
{
    IReadOnlyList<Feriado> Listar();

    void Salvar(int ano, IEnumerable<Feriado> feriados);
}

/// <summary>Veículo ligado à tabela FIPE: o código e o ano escolhidos e o último valor consultado.</summary>
public sealed record VinculoFipe(BemId Bem, TipoVeiculoFipe Tipo, string CodigoFipe, string Ano, string Descricao, decimal? Valor, string MesReferencia,
    DateOnly? ConsultadoEm);

public interface IRepositorioFipe
{
    IReadOnlyList<VinculoFipe> Listar();

    void Salvar(VinculoFipe vinculo);

    void Excluir(BemId bem);
}
