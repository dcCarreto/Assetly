using System.Globalization;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Infraestrutura.Banco;

namespace Assetly.Infraestrutura.Repositorio;

public sealed class RepositorioPessoasSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioPessoas
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<DadosPessoa> Listar() =>
        _executor.Consultar("SELECT * FROM pessoas", l => new DadosPessoa(new BemId(Guid.Parse(l.GetString(l.GetOrdinal("bem_id")))),
            l.GetString(l.GetOrdinal("cpf")), ConversorSqlite.Data(l, "nascimento"), l.GetString(l.GetOrdinal("parentesco")),
            l.GetInt64(l.GetOrdinal("dependente_ir")) != 0), "Não foi possível ler os dados das pessoas");

    public void Salvar(DadosPessoa dados) =>
        _executor.Executar("""
            INSERT INTO pessoas (bem_id, cpf, nascimento, parentesco, dependente_ir) VALUES ($bem, $cpf, $nascimento, $parentesco, $dependente)
            ON CONFLICT(bem_id) DO UPDATE SET cpf = excluded.cpf, nascimento = excluded.nascimento, parentesco = excluded.parentesco,
                dependente_ir = excluded.dependente_ir
            """, "Não foi possível salvar os dados da pessoa",
            ("$bem", dados.Pessoa.Valor.ToString()), ("$cpf", dados.Cpf), ("$nascimento", ConversorSqlite.Nulo(ConversorSqlite.Texto(dados.Nascimento))),
            ("$parentesco", dados.Parentesco), ("$dependente", dados.DependenteIr ? 1 : 0));
}

public sealed class RepositorioCompromissosSaudeSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioCompromissosSaude
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<CompromissoSaude> Listar() =>
        _executor.Consultar("SELECT * FROM compromissos_saude ORDER BY data", l => new CompromissoSaude(Guid.Parse(l.GetString(l.GetOrdinal("id"))),
            new BemId(Guid.Parse(l.GetString(l.GetOrdinal("bem_id")))), Enum.Parse<TipoCompromissoSaude>(l.GetString(l.GetOrdinal("tipo"))),
            l.GetString(l.GetOrdinal("descricao")), ConversorSqlite.Data(l, "data")!.Value, ConversorSqlite.Data(l, "valido_ate"), l.GetString(l.GetOrdinal("local")),
            l.GetInt64(l.GetOrdinal("concluido")) != 0), "Não foi possível ler os compromissos de saúde");

    public void Salvar(CompromissoSaude c) =>
        _executor.Executar("""
            INSERT INTO compromissos_saude (id, bem_id, tipo, descricao, data, valido_ate, local, concluido)
            VALUES ($id, $bem, $tipo, $descricao, $data, $valido, $local, $concluido)
            ON CONFLICT(id) DO UPDATE SET bem_id = excluded.bem_id, tipo = excluded.tipo, descricao = excluded.descricao, data = excluded.data,
                valido_ate = excluded.valido_ate, local = excluded.local, concluido = excluded.concluido
            """, "Não foi possível salvar o compromisso de saúde",
            ("$id", c.Id.ToString()), ("$bem", c.Pessoa.Valor.ToString()), ("$tipo", c.Tipo.ToString()), ("$descricao", c.Descricao),
            ("$data", ConversorSqlite.Texto(c.Data)!), ("$valido", ConversorSqlite.Nulo(ConversorSqlite.Texto(c.ValidoAte))), ("$local", c.Local),
            ("$concluido", c.Concluido ? 1 : 0));

    public void Excluir(Guid id) =>
        _executor.Executar("DELETE FROM compromissos_saude WHERE id = $id", "Não foi possível excluir o compromisso de saúde", ("$id", id.ToString()));
}

public sealed class RepositorioHistoricoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioHistorico
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<EntradaHistorico> Listar(string? registro = null, BemId? bem = null, int limite = 300)
    {
        var filtro = registro is not null ? "WHERE registro_id = $registro" : bem is not null ? "WHERE bem_id = $bem OR registro_id = $bem" : string.Empty;
        return _executor.Consultar($"SELECT * FROM historico {filtro} ORDER BY seq DESC LIMIT $limite", l => new EntradaHistorico(
                l.GetString(l.GetOrdinal("tabela")), l.GetString(l.GetOrdinal("registro_id")),
                l.IsDBNull(l.GetOrdinal("bem_id")) || !Guid.TryParse(l.GetString(l.GetOrdinal("bem_id")), out var b) ? null : new BemId(b),
                l.GetString(l.GetOrdinal("acao"))[0],
                DateTimeOffset.Parse(l.GetString(l.GetOrdinal("em")), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                l.GetString(l.GetOrdinal("dispositivo"))), "Não foi possível ler o histórico",
            ("$registro", (object?)registro ?? DBNull.Value), ("$bem", bem is null ? DBNull.Value : bem.Value.Valor.ToString()), ("$limite", limite));
    }
}
