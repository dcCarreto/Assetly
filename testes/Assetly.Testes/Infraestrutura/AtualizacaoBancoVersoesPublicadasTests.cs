using Assetly.Apresentacao;
using Microsoft.Data.Sqlite;
using Shouldly;

namespace Assetly.Testes.Infraestrutura;

/// <summary>
/// Abre, com o programa atual, bancos criados (com os dados fictícios) pelas versões já publicadas: todas as migrações
/// novas rodam sobre dados de verdade, como na primeira abertura depois de uma atualização. Ao publicar uma versão que
/// muda o banco, gere o banco dela e acrescente aqui.
/// </summary>
public class AtualizacaoBancoVersoesPublicadasTests
{
    private static readonly string[] Tabelas = ["bens", "garantias", "manutencoes", "documentos", "saude", "gastos_saude", "veiculos", "imoveis", "despesas", "abastecimentos"];

    [Theory]
    [InlineData("2026.11.23")]
    [InlineData("2026.11.25.2")]
    public void BancoDeUmaVersaoPublicadaAtualizaSemPerderNada(string versao)
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}");
        var banco = Path.Combine(pasta, "banco", "assetly.sqlite3");
        Directory.CreateDirectory(Path.GetDirectoryName(banco)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Bancos", $"assetly-{versao}.sqlite3"), banco);
        var antes = Contar(banco);

        var contexto = ContextoAplicacao.Isolado(pasta, semearDadosFicticios: false);

        Contar(banco).ShouldBe(antes);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        contexto.ListarBens().Executar().Count.ShouldBe((int)antes["bens"]);
        contexto.GerarAlertasAutomaticos().Executar(hoje);
        contexto.CalcularPatrimonio().Executar(hoje).ShouldNotBeNull();
        contexto.AgendaVencimentos().Eventos(hoje.AddYears(-1), hoje.AddYears(1)).ShouldNotBeEmpty();
        contexto.LivroCaixa().Movimentos().ShouldNotBeEmpty(); // as contas antigas entram no livro-caixa
        contexto.ExportarDados().Executar().ShouldContain("\"bens\"");
        SqliteConnection.ClearAllPools();
    }

    private static Dictionary<string, long> Contar(string banco)
    {
        using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Pooling = false }.ToString());
        conexao.Open();
        var contagens = new Dictionary<string, long>();
        foreach (var tabela in Tabelas)
        {
            using var comando = conexao.CreateCommand();
            comando.CommandText = $"SELECT COUNT(*) FROM {tabela}";
            contagens[tabela] = (long)comando.ExecuteScalar()!;
        }

        return contagens;
    }
}
