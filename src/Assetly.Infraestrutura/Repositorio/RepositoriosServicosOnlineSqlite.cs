using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioServicosOnlineSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioServicosOnline
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public ConfiguracaoServicoOnline Obter(ServicoOnline servico) =>
        _executor.Consultar("SELECT * FROM servicos_online WHERE servico = $servico", leitor => new ConfiguracaoServicoOnline(servico,
                leitor.GetInt64(leitor.GetOrdinal("automatico")) != 0, leitor.GetInt64(leitor.GetOrdinal("aviso_aceito")) != 0,
                ConversorSqlite.DataHora(leitor, "atualizado_em"), ConversorSqlite.DataHora(leitor, "falhou_em"),
                leitor.IsDBNull(leitor.GetOrdinal("ultima_falha")) ? null : leitor.GetString(leitor.GetOrdinal("ultima_falha"))),
            "Não foi possível ler a configuração do serviço online", ("$servico", ConversorSqlite.EnumParaTexto(servico))).FirstOrDefault()
        ?? new ConfiguracaoServicoOnline(servico);

    public void Salvar(ConfiguracaoServicoOnline configuracao) =>
        _executor.Executar("""
            INSERT INTO servicos_online (servico, automatico, aviso_aceito, atualizado_em, falhou_em, ultima_falha)
            VALUES ($servico, $automatico, $aviso, $atualizado, $falhouEm, $ultimaFalha)
            ON CONFLICT(servico) DO UPDATE SET automatico = excluded.automatico, aviso_aceito = excluded.aviso_aceito, atualizado_em = excluded.atualizado_em,
                falhou_em = excluded.falhou_em, ultima_falha = excluded.ultima_falha
            """, "Não foi possível salvar a configuração do serviço online",
            ("$servico", ConversorSqlite.EnumParaTexto(configuracao.Servico)),
            ("$automatico", configuracao.Automatico ? 1 : 0),
            ("$aviso", configuracao.AvisoAceito ? 1 : 0),
            ("$atualizado", ConversorSqlite.Nulo(ConversorSqlite.Texto(configuracao.AtualizadoEm))),
            ("$falhouEm", ConversorSqlite.Nulo(ConversorSqlite.Texto(configuracao.FalhouEm))),
            ("$ultimaFalha", ConversorSqlite.Nulo(configuracao.UltimaFalha)));
}

public sealed class RepositorioCambioSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioCambio
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyDictionary<string, CotacaoCambio> Listar() =>
        _executor.Consultar("SELECT * FROM cambio", leitor => new CotacaoCambio(leitor.GetString(leitor.GetOrdinal("moeda")),
                ConversorSqlite.DecimalOpcional(leitor, "valor") ?? 0m, ConversorSqlite.Data(leitor, "data")!.Value), "Não foi possível ler o câmbio")
            .ToDictionary(c => c.Moeda, StringComparer.OrdinalIgnoreCase);

    public void Salvar(IEnumerable<CotacaoCambio> cotacoes) =>
        _executor.ExecutarEmLote("""
            INSERT INTO cambio (moeda, valor, data) VALUES ($moeda, $valor, $data)
            ON CONFLICT(moeda) DO UPDATE SET valor = excluded.valor, data = excluded.data
            """, "Não foi possível salvar o câmbio",
            cotacoes.Select(c => new (string, object)[] { ("$moeda", c.Moeda), ("$valor", ConversorSqlite.Texto(c.Valor)!), ("$data", ConversorSqlite.Texto(c.Data)!) }));
}

public sealed class RepositorioFeriadosSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioFeriados
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Feriado> Listar() =>
        _executor.Consultar("SELECT * FROM feriados ORDER BY data", leitor => new Feriado(ConversorSqlite.Data(leitor, "data")!.Value,
            leitor.GetString(leitor.GetOrdinal("nome"))), "Não foi possível ler os feriados");

    public void Salvar(int ano, IEnumerable<Feriado> feriados)
    {
        _executor.Executar("DELETE FROM feriados WHERE data LIKE $ano", "Não foi possível atualizar os feriados", ("$ano", $"{ano}-%"));
        _executor.ExecutarEmLote("INSERT OR REPLACE INTO feriados (data, nome) VALUES ($data, $nome)", "Não foi possível salvar os feriados",
            feriados.Select(f => new (string, object)[] { ("$data", ConversorSqlite.Texto(f.Data)!), ("$nome", f.Nome) }));
    }
}

public sealed class RepositorioFipeSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioFipe
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<VinculoFipe> Listar() =>
        _executor.Consultar("SELECT * FROM fipe_veiculos", leitor => new VinculoFipe(
            new BemId(Guid.Parse(leitor.GetString(leitor.GetOrdinal("bem_id")))),
            ConversorSqlite.EnumDeTexto<TipoVeiculoFipe>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            leitor.GetString(leitor.GetOrdinal("codigo_fipe")),
            leitor.GetString(leitor.GetOrdinal("ano")),
            leitor.GetString(leitor.GetOrdinal("descricao")),
            ConversorSqlite.DecimalOpcional(leitor, "valor"),
            leitor.GetString(leitor.GetOrdinal("mes_referencia")),
            ConversorSqlite.Data(leitor, "consultado_em")), "Não foi possível ler os veículos ligados à FIPE");

    public void Salvar(VinculoFipe vinculo) =>
        _executor.Executar("""
            INSERT INTO fipe_veiculos (bem_id, tipo, codigo_fipe, ano, descricao, valor, mes_referencia, consultado_em)
            VALUES ($bem, $tipo, $codigo, $ano, $descricao, $valor, $mes, $consultado)
            ON CONFLICT(bem_id) DO UPDATE SET tipo = excluded.tipo, codigo_fipe = excluded.codigo_fipe, ano = excluded.ano, descricao = excluded.descricao,
                valor = excluded.valor, mes_referencia = excluded.mes_referencia, consultado_em = excluded.consultado_em
            """, "Não foi possível salvar o veículo na FIPE",
            ("$bem", vinculo.Bem.Valor.ToString()),
            ("$tipo", ConversorSqlite.EnumParaTexto(vinculo.Tipo)),
            ("$codigo", vinculo.CodigoFipe),
            ("$ano", vinculo.Ano),
            ("$descricao", vinculo.Descricao),
            ("$valor", ConversorSqlite.Nulo(ConversorSqlite.Texto(vinculo.Valor))),
            ("$mes", vinculo.MesReferencia),
            ("$consultado", ConversorSqlite.Nulo(ConversorSqlite.Texto(vinculo.ConsultadoEm))));

    public void Excluir(BemId bem) =>
        _executor.Executar("DELETE FROM fipe_veiculos WHERE bem_id = $bem", "Não foi possível desligar o veículo da FIPE", ("$bem", bem.Valor.ToString()));
}
