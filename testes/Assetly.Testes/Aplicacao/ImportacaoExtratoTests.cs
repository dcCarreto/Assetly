using System.Text;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ImportacaoExtratoTests
{
    private const string OfxSgml = """
        OFXHEADER:100
        DATA:OFXSGML
        CHARSET:1252

        <OFX>
        <BANKMSGSRSV1><STMTTRNRS><STMTRS><CURDEF>BRL
        <BANKTRANLIST>
        <STMTTRN>
        <TRNTYPE>DEBIT
        <DTPOSTED>20260305120000[-3:BRT]
        <TRNAMT>-45,90
        <FITID>202603050001
        <MEMO>PAG*IFOOD São Paulo
        </STMTTRN>
        <STMTTRN>
        <TRNTYPE>CREDIT
        <DTPOSTED>20260306
        <TRNAMT>5000.00
        <FITID>202603060002
        <NAME>SALARIO EMPRESA
        </STMTTRN>
        </BANKTRANLIST>
        </STMTRS></STMTTRNRS></BANKMSGSRSV1>
        </OFX>
        """;

    [Fact]
    public void LeOfxSgmlEmWindows1252EOfxXml()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var linhas = LeitorExtrato.Ler("extrato.ofx", Encoding.GetEncoding(1252).GetBytes(OfxSgml));

        linhas.Count.ShouldBe(2);
        linhas[0].ShouldBe(new LinhaExtrato(new DateOnly(2026, 3, 5), "PAG*IFOOD São Paulo", -45.90m, "ofx:202603050001"));
        linhas[1].Valor.ShouldBe(5000m);
        linhas[1].Descricao.ShouldBe("SALARIO EMPRESA");

        var xml = LeitorExtrato.LerOfx("<OFX><BANKTRANLIST><STMTTRN><TRNTYPE>DEBIT</TRNTYPE><DTPOSTED>20260310</DTPOSTED><TRNAMT>-12.5</TRNAMT><FITID>X1</FITID><NAME>Padaria</NAME><MEMO>Padaria &amp; Café</MEMO></STMTTRN></BANKTRANLIST></OFX>");
        xml.Single().Descricao.ShouldBe("Padaria & Café");
    }

    [Fact]
    public void LeCsvComValorUnicoOuCreditoEDebito()
    {
        var csv = "Extrato conta\nData;Histórico;Valor\n01/03/2026;SALDO ANTERIOR;1.000,00\n02/03/2026;UBER *TRIP;-23,40\n02/03/2026;UBER *TRIP;-23,40\n03/03/2026;\"PIX RECEBIDO; JOÃO\";150,00\n";
        var linhas = LeitorExtrato.Ler("extrato.csv", Encoding.UTF8.GetBytes(csv));

        linhas.Count.ShouldBe(3); // saldo fica de fora
        linhas[0].Valor.ShouldBe(-23.40m);
        linhas[0].IdExterno.ShouldNotBe(linhas[1].IdExterno); // duas corridas iguais no mesmo dia são dois lançamentos
        linhas[2].Descricao.ShouldBe("PIX RECEBIDO; JOÃO");

        var colunas = LeitorExtrato.LerCsv("data,descricao,credito,debito\n2026-03-04,Mercado,,89.90\n2026-03-05,Estorno,10.00,\n");
        colunas.Select(l => l.Valor).ShouldBe([-89.90m, 10m]);
        LeitorExtrato.Ler("extrato.csv", Encoding.UTF8.GetBytes(csv)).Select(l => l.IdExterno).ShouldBe(linhas.Select(l => l.IdExterno));
        Should.Throw<ArgumentException>(() => LeitorExtrato.Ler("vazio.csv", Encoding.UTF8.GetBytes("nada aqui")));
    }

    [Fact]
    public void ImportarDeNovoNaoDuplicaECategorizaPorRegraEHistorico()
    {
        var (fonte, importar) = Novo();
        var conta = new GerenciarContas(fonte).Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", 0, new DateOnly(2026, 1, 1), null));
        var lancamentos = new Lancamentos(fonte);
        var alimentacao = CategoriasPadrao.Todas.Single(d => d.Nome == "Alimentação").Chave;
        var delivery = CategoriasPadrao.Todas.Single(d => d.Nome == "Delivery").Chave;
        // Histórico: o salário já foi lançado antes com categoria; e uma conta de luz digitada à mão (para detectar repetição).
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Receita, conta.Id, null, 5000m, new DateOnly(2026, 2, 6), new DateOnly(2026, 2, 6),
            "Salario Empresa", CategoriasPadrao.Id(CategoriasPadrao.Salario)));
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 45.90m, new DateOnly(2026, 3, 4), new DateOnly(2026, 3, 4),
            "iFood almoço", CategoriasPadrao.Id(alimentacao)));
        importar.CriarRegra("ifood", CategoriasPadrao.Id(delivery), null);
        Should.Throw<InvalidOperationException>(() => importar.CriarRegra("IFOOD", CategoriasPadrao.Id(delivery), null));
        Should.Throw<ArgumentException>(() => importar.CriarRegra("ab", CategoriasPadrao.Id(delivery), null));

        var linhas = LeitorExtrato.LerOfx(OfxSgml);
        var previa = importar.Previa(conta.Id, linhas);

        previa[0].Categoria.ShouldBe(CategoriasPadrao.Id(delivery)); // regra
        previa[0].Situacao.ShouldBe(SituacaoImportacao.PossivelDuplicada); // o iFood digitado à mão, um dia antes
        previa[1].Categoria.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.Salario)); // histórico, sem diferença de maiúsculas
        previa[1].Situacao.ShouldBe(SituacaoImportacao.Nova);

        importar.Importar(conta.Id, previa.Select(p => new ItemParaImportar(p.Linha, p.Categoria))).ShouldBe(2);
        var importados = fonte.Lancamentos.Listar().Where(l => l.Origem == OrigemLancamento.Importacao).ToList();
        importados.Count.ShouldBe(2);
        importados.ShouldAllBe(l => l.PagoEm == l.Data && l.IdExterno.StartsWith("ofx:", StringComparison.Ordinal));
        importados.Single(l => l.Tipo == TipoLancamento.Despesa).Valor.Valor.ShouldBe(45.90m);

        importar.Previa(conta.Id, linhas).ShouldAllBe(p => p.Situacao == SituacaoImportacao.JaImportada);
    }

    private static (FonteFinanceira, ImportarExtrato) Novo()
    {
        var banco = new BancoDadosAssetly(new FabricaConexaoSqlite(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}", "assetly.sqlite3")));
        banco.Inicializar();
        var fabrica = banco.FabricaConexao;
        var fonte = new FonteFinanceira(new RepositorioContaFinanceiraSqlite(fabrica), new RepositorioCategoriaSqlite(fabrica),
            new RepositorioLancamentoSqlite(fabrica), new RepositorioVinculoFinanceiroSqlite(fabrica), new RepositorioConfiguracaoFinanceiraSqlite(fabrica),
            new RepositorioBemSqlite(fabrica), new RepositorioDespesaSqlite(fabrica), new RepositorioManutencaoSqlite(fabrica),
            new RepositorioAbastecimentoSqlite(fabrica), new RepositorioGastoSaudeSqlite(fabrica), new RepositorioAtivoSqlite(fabrica),
            new RepositorioOperacaoInvestimentoSqlite(fabrica));
        new GerenciarCategorias(fonte.Categorias, fonte.Lancamentos, fonte.Vinculos).GarantirPadrao();
        return (fonte, new ImportarExtrato(fonte, new RepositorioRegraCategorizacaoSqlite(fabrica)));
    }
}
