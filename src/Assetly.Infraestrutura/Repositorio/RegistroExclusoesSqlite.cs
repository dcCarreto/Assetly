using System.Globalization;
using System.Text.Json;
using Assetly.Aplicacao.Repositorio;
using Assetly.Infraestrutura.Banco;
using Microsoft.Data.Sqlite;

namespace Assetly.Infraestrutura.Repositorio;

/// <summary>
/// Desfazer exclusões com gatilhos do SQLite: enquanto um lote está ativo, todo DELETE e UPDATE nas tabelas de dados grava a
/// linha antiga (em JSON) em <c>exclusoes_registros</c> — inclusive o que o banco apaga ou anula em cascata. Desfazer insere
/// de volta o apagado e repõe o alterado, numa transação com as chaves estrangeiras conferidas só no fim.
/// </summary>
public sealed class RegistroExclusoesSqlite(FabricaConexaoSqlite fabricaConexao) : IRegistroExclusoes
{
    /// <summary>Tabelas que não são dados do usuário (configurações, caches de serviços online, controle interno).</summary>
    private static readonly HashSet<string> Ignoradas = new(StringComparer.OrdinalIgnoreCase)
    {
        "exclusoes", "exclusoes_registros", "historico", "dispositivo_atual", "schema_migrations", "lixeira", "antecedencias", "cambio", "feriados",
        "indices_economicos", "servicos_online", "configuracao_backup", "configuracao_preferencias", "configuracao_sincronizacao"
    };

    /// <summary>Tabelas que mudam sozinhas o tempo todo (geradas pelo programa): ficam fora do histórico.</summary>
    private static readonly HashSet<string> ForaDoHistorico = new(StringComparer.OrdinalIgnoreCase) { "alertas", "documentos_texto" };

    /// <summary>Histórico guardado (o mais antigo é apagado a cada abertura).</summary>
    public const int AnosHistorico = 2;

    private readonly FabricaConexaoSqlite _fabrica = fabricaConexao ?? throw new ArgumentNullException(nameof(fabricaConexao));
    private Guid? _loteAtivo;

    /// <summary>Recria os gatilhos com as colunas atuais de cada tabela (rodar depois das migrações) e encerra um lote que
    /// ficou ativo porque o programa caiu no meio de uma exclusão.</summary>
    public static void InstalarGatilhos(FabricaConexaoSqlite fabrica, string? dispositivo = null)
    {
        using var conexao = fabrica.Abrir();
        using var transacao = conexao.BeginTransaction();
        Executar(conexao, transacao, "INSERT INTO dispositivo_atual (id, nome) VALUES (1, $nome) ON CONFLICT(id) DO UPDATE SET nome = excluded.nome",
            ("$nome", dispositivo ?? Environment.MachineName));
        Executar(conexao, transacao, $"DELETE FROM historico WHERE em < datetime('now', '-{AnosHistorico} years')");
        foreach (var tabela in Tabelas(conexao, transacao).Where(t => !Ignoradas.Contains(t)))
        {
            var colunas = Colunas(conexao, transacao, tabela);
            var linha = "json_object(" + string.Join(", ", colunas.Select(c => $"'{c.Nome}', OLD.\"{c.Nome}\"")) + ")";
            if (!ForaDoHistorico.Contains(tabela))
            {
                InstalarHistorico(conexao, transacao, tabela, colunas);
            }

            foreach (var (acao, evento) in new[] { ("d", "DELETE"), ("u", "UPDATE") })
            {
                Executar(conexao, transacao, $"DROP TRIGGER IF EXISTS desfazer_{acao}_{tabela}");
                Executar(conexao, transacao, $"""
                    CREATE TRIGGER desfazer_{acao}_{tabela} AFTER {evento} ON "{tabela}"
                    WHEN EXISTS (SELECT 1 FROM exclusoes WHERE ativo = 1)
                    BEGIN
                        INSERT INTO exclusoes_registros (lote, tabela, acao, linha)
                        SELECT lote, '{tabela}', '{acao.ToUpperInvariant()}', {linha} FROM exclusoes WHERE ativo = 1;
                    END
                    """);
            }
        }

        Executar(conexao, transacao, "UPDATE exclusoes SET ativo = 0 WHERE ativo = 1");
        transacao.Commit();
    }

    /// <summary>Tira os gatilhos (antes das migrações: um gatilho que cita uma coluna impede o ALTER TABLE que a remove).</summary>
    public static void RemoverGatilhos(FabricaConexaoSqlite fabrica)
    {
        using var conexao = fabrica.Abrir();
        var gatilhos = new List<string>();
        using (var comando = conexao.CreateCommand())
        {
            comando.CommandText = "SELECT name FROM sqlite_master WHERE type = 'trigger' AND (name LIKE 'desfazer!_%' ESCAPE '!' OR name LIKE 'historico!_%' ESCAPE '!')";
            using var leitor = comando.ExecuteReader();
            while (leitor.Read())
            {
                gatilhos.Add(leitor.GetString(0));
            }
        }

        foreach (var gatilho in gatilhos)
        {
            Executar(conexao, $"DROP TRIGGER IF EXISTS \"{gatilho}\"");
        }
    }

    /// <summary>Gatilhos que anotam quem (qual computador) criou, alterou ou excluiu cada registro, e quando.</summary>
    private static void InstalarHistorico(SqliteConnection conexao, SqliteTransaction transacao, string tabela, List<(string Nome, bool Chave)> colunas)
    {
        var chave = colunas.Where(c => c.Chave).Select(c => c.Nome).ToList();
        if (chave.Count == 0)
        {
            return;
        }

        string Id(string linha) => string.Join(" || '|' || ", chave.Select(c => $"{linha}.\"{c}\""));
        string Bem(string linha) => colunas.Any(c => c.Nome == "bem_id") ? $"{linha}.\"bem_id\"" : tabela == "bens" ? $"{linha}.\"id\"" : "NULL";
        foreach (var (acao, evento, linha) in new[] { ("i", "INSERT", "NEW"), ("u", "UPDATE", "NEW"), ("d", "DELETE", "OLD") })
        {
            Executar(conexao, transacao, $"DROP TRIGGER IF EXISTS historico_{acao}_{tabela}");
            Executar(conexao, transacao, $"""
                CREATE TRIGGER historico_{acao}_{tabela} AFTER {evento} ON "{tabela}"
                BEGIN
                    INSERT INTO historico (tabela, registro_id, bem_id, acao, em, dispositivo)
                    VALUES ('{tabela}', {Id(linha)}, {Bem(linha)}, '{acao.ToUpperInvariant()}', strftime('%Y-%m-%dT%H:%M:%SZ', 'now'),
                        COALESCE((SELECT nome FROM dispositivo_atual WHERE id = 1), ''));
                END
                """);
        }
    }

    public ExclusaoEmAndamento Iniciar(string descricao, DateTimeOffset agora)
    {
        var lote = Guid.NewGuid();
        using (var conexao = _fabrica.Abrir())
        {
            Executar(conexao, "UPDATE exclusoes SET ativo = 0 WHERE ativo = 1");
            Executar(conexao, "INSERT INTO exclusoes (lote, descricao, em, ativo) VALUES ($lote, $descricao, $em, 1)",
                ("$lote", lote.ToString()), ("$descricao", descricao), ("$em", agora.ToString("O", CultureInfo.InvariantCulture)));
        }

        _loteAtivo = lote;
        return new ExclusaoEmAndamento(lote, () =>
        {
            _loteAtivo = null;
            using var conexao = _fabrica.Abrir();
            Executar(conexao, "UPDATE exclusoes SET ativo = 0 WHERE lote = $lote", ("$lote", lote.ToString()));
            Executar(conexao, """
                DELETE FROM exclusoes WHERE lote = $lote AND arquivos = ''
                AND NOT EXISTS (SELECT 1 FROM exclusoes_registros WHERE lote = $lote)
                """, ("$lote", lote.ToString()));
        });
    }

    public bool GuardarArquivo(string caminho)
    {
        if (_loteAtivo is not { } lote)
        {
            return false;
        }

        using var conexao = _fabrica.Abrir();
        Executar(conexao, "UPDATE exclusoes SET arquivos = CASE arquivos WHEN '' THEN $caminho ELSE arquivos || '|' || $caminho END WHERE lote = $lote",
            ("$lote", lote.ToString()), ("$caminho", caminho));
        return true;
    }

    public IReadOnlyList<ExclusaoRecente> Listar()
    {
        using var conexao = _fabrica.Abrir();
        using var comando = conexao.CreateCommand();
        comando.CommandText = """
            SELECT e.lote, e.descricao, e.em, e.arquivos, (SELECT COUNT(*) FROM exclusoes_registros r WHERE r.lote = e.lote AND r.acao = 'D')
            FROM exclusoes e WHERE e.ativo = 0 ORDER BY e.em DESC
            """;
        using var leitor = comando.ExecuteReader();
        var itens = new List<ExclusaoRecente>();
        while (leitor.Read())
        {
            itens.Add(new ExclusaoRecente(Guid.Parse(leitor.GetString(0)), leitor.GetString(1),
                DateTimeOffset.Parse(leitor.GetString(2), CultureInfo.InvariantCulture), leitor.GetInt32(4),
                leitor.GetString(3).Split('|', StringSplitOptions.RemoveEmptyEntries)));
        }

        return itens;
    }

    public void Desfazer(Guid lote)
    {
        try
        {
            using var conexao = _fabrica.Abrir();
            using var transacao = conexao.BeginTransaction();
            Executar(conexao, transacao, "PRAGMA defer_foreign_keys = ON");
            var registros = new List<(string Tabela, string Acao, string Linha)>();
            using (var comando = conexao.CreateCommand())
            {
                comando.Transaction = transacao;
                comando.CommandText = "SELECT tabela, acao, linha FROM exclusoes_registros WHERE lote = $lote ORDER BY seq";
                comando.Parameters.AddWithValue("$lote", lote.ToString());
                using var leitor = comando.ExecuteReader();
                while (leitor.Read())
                {
                    registros.Add((leitor.GetString(0), leitor.GetString(1), leitor.GetString(2)));
                }
            }

            using var existe = conexao.CreateCommand();
            existe.Transaction = transacao;
            existe.CommandText = "SELECT COUNT(*) FROM exclusoes WHERE lote = $lote";
            existe.Parameters.AddWithValue("$lote", lote.ToString());
            if ((long)existe.ExecuteScalar()! == 0)
            {
                throw new Aplicacao.Excecao.RecursoNaoEncontradoExcecao("essa exclusão não pode mais ser desfeita (já foi desfeita ou passou do prazo).");
            }

            var colunas = new Dictionary<string, List<(string Nome, bool Chave)>>();
            List<(string Nome, bool Chave)> ColunasDe(string tabela) => colunas.TryGetValue(tabela, out var lista) ? lista : colunas[tabela] = Colunas(conexao, transacao, tabela);

            // Primeiro o que foi apagado (no estado em que estava ao ser apagado); depois, do mais recente para o mais antigo,
            // o que foi alterado — assim cada linha termina como estava antes da exclusão.
            foreach (var (tabela, _, linha) in registros.Where(r => r.Acao == "D"))
            {
                var valores = Valores(linha, ColunasDe(tabela));
                if (valores.Count > 0)
                {
                    Executar(conexao, transacao, $"INSERT OR IGNORE INTO \"{tabela}\" ({string.Join(", ", valores.Select(v => $"\"{v.Nome}\""))}) " +
                        $"VALUES ({string.Join(", ", valores.Select((_, i) => $"$p{i}"))})", valores.Select((v, i) => ($"$p{i}", v.Valor)).ToArray());
                }
            }

            foreach (var (tabela, _, linha) in registros.Where(r => r.Acao == "U").Reverse())
            {
                var definicao = ColunasDe(tabela);
                var valores = Valores(linha, definicao);
                var chaves = valores.Where(v => definicao.Any(c => c.Chave && c.Nome == v.Nome)).ToList();
                if (chaves.Count == 0)
                {
                    continue;
                }

                var parametros = valores.Select((v, i) => ($"$p{i}", v.Valor)).ToArray();
                var atribuicoes = string.Join(", ", valores.Select((v, i) => $"\"{v.Nome}\" = $p{i}"));
                var filtro = string.Join(" AND ", chaves.Select(c => $"\"{c.Nome}\" = $p{valores.IndexOf(c)}"));
                Executar(conexao, transacao, $"UPDATE \"{tabela}\" SET {atribuicoes} WHERE {filtro}", parametros);
            }

            Executar(conexao, transacao, "DELETE FROM exclusoes WHERE lote = $lote", ("$lote", lote.ToString()));
            transacao.Commit();
        }
        catch (SqliteException excecao)
        {
            throw new ExcecaoBancoDados("Não foi possível desfazer a exclusão (algo ligado a ela foi apagado depois)", excecao);
        }
    }

    public IReadOnlyList<string> Esquecer(Guid lote)
    {
        var arquivos = Listar().FirstOrDefault(e => e.Lote == lote)?.Arquivos ?? [];
        using var conexao = _fabrica.Abrir();
        Executar(conexao, "DELETE FROM exclusoes WHERE lote = $lote", ("$lote", lote.ToString()));
        return arquivos;
    }

    private static List<(string Nome, object Valor)> Valores(string linha, List<(string Nome, bool Chave)> colunas)
    {
        using var documento = JsonDocument.Parse(linha);
        var valores = new List<(string Nome, object Valor)>();
        foreach (var propriedade in documento.RootElement.EnumerateObject())
        {
            if (!colunas.Any(c => c.Nome == propriedade.Name))
            {
                continue; // coluna que deixou de existir numa migração
            }

            object valor = propriedade.Value.ValueKind switch
            {
                JsonValueKind.String => propriedade.Value.GetString()!,
                JsonValueKind.Number when propriedade.Value.TryGetInt64(out var inteiro) => inteiro,
                JsonValueKind.Number => propriedade.Value.GetDouble(),
                JsonValueKind.True => 1L,
                JsonValueKind.False => 0L,
                _ => DBNull.Value
            };
            valores.Add((propriedade.Name, valor));
        }

        return valores;
    }

    private static List<string> Tabelas(SqliteConnection conexao, SqliteTransaction transacao)
    {
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
        using var leitor = comando.ExecuteReader();
        var tabelas = new List<string>();
        while (leitor.Read())
        {
            tabelas.Add(leitor.GetString(0));
        }

        return tabelas;
    }

    private static List<(string Nome, bool Chave)> Colunas(SqliteConnection conexao, SqliteTransaction transacao, string tabela)
    {
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = $"PRAGMA table_info(\"{tabela}\")";
        using var leitor = comando.ExecuteReader();
        var colunas = new List<(string, bool)>();
        while (leitor.Read())
        {
            colunas.Add((leitor.GetString(1), leitor.GetInt64(5) > 0));
        }

        return colunas;
    }

    private static void Executar(SqliteConnection conexao, string sql, params (string Nome, object Valor)[] parametros) =>
        Executar(conexao, null, sql, parametros);

    private static void Executar(SqliteConnection conexao, SqliteTransaction? transacao, string sql, params (string Nome, object Valor)[] parametros)
    {
        using var comando = conexao.CreateCommand();
        comando.Transaction = transacao;
        comando.CommandText = sql;
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        comando.ExecuteNonQuery();
    }
}
