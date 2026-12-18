using System.IO.Compression;
using System.Text;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Imovel;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ImpostosAluguelTests
{
    private static ContextoAplicacao Contexto() =>
        ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);

    [Theory]
    [InlineData(2025, 6, 2000, 0, 0)]
    [InlineData(2025, 6, 3000, 55.84, 0)]        // 3.000 × 15% − 394,16
    [InlineData(2026, 6, 3000, 55.84, 55.84)]    // 2026: zerado até R$ 5 mil
    [InlineData(2026, 6, 6000, 741.27, 179.75)]  // redução 978,62 − 0,133145 × 6.000
    [InlineData(2026, 6, 8000, 1291.27, 0)]      // acima de R$ 7.350, sem redução
    public void TabelaMensalComORedutorDe2026(int ano, int mes, double baseCalculo, double imposto, double reducao)
    {
        var (calculado, reduzido) = TabelaIrMensal.Calcular(new DateOnly(ano, mes, 1), (decimal)baseCalculo, (decimal)baseCalculo);
        calculado.ShouldBe((decimal)imposto);
        reduzido.ShouldBe((decimal)reducao);
    }

    [Fact]
    public void ReajustePeloIgpmECarneLeaoDoAluguel()
    {
        var contexto = Contexto();
        var apartamento = contexto.CadastrarBem().Executar(new CadastrarBemComando("Apartamento", TipoBem.Imovel, null, null, null, null));
        contexto.CadastrarImovel().Executar(new CadastrarImovelComando(apartamento.Id, null, null, null, null, new DadosImovel(TipoImovel.Apartamento, SituacaoImovel.AlugadoParaTerceiros, "Rua A", "10",
            null, null, "São Paulo", "SP", null, null, null, null, null, null, null, null, null, null, null, "João", Dinheiro.De(3000m, "BRL"), null)));
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, new DateOnly(2025, 1, 1), null));
        contexto.Lancamentos().ProgramarAluguel(apartamento.Id, conta.Id, 3000m, new DateOnly(2026, 4, 5), "João");
        var aluguel = contexto.AluguelImovel();
        aluguel.SalvarContrato(new ContratoAluguel(apartamento.Id, new DateOnly(2025, 3, 10), IndiceReajuste.Igpm, null, false));

        aluguel.SeriesNecessarias().ShouldBe([(SerieIndice.Igpm, new DateOnly(2025, 2, 10))]);
        aluguel.CalcularReajuste(apartamento.Id)!.Completo.ShouldBeFalse();
        // IGP-M de 03/2025 a 02/2026: 0,5% em cada mês.
        contexto.RepositorioIndice.Salvar(SerieIndice.Igpm, Enumerable.Range(0, 12).Select(i => new ValorIndice(new DateOnly(2025, 3, 1).AddMonths(i), 0.5m)));
        var reajuste = aluguel.CalcularReajuste(apartamento.Id)!;
        reajuste.Completo.ShouldBeTrue();
        reajuste.Aniversario.ShouldBe(new DateOnly(2026, 3, 10));
        reajuste.NovoValor.ShouldBe(Math.Round(3000m * (decimal)Math.Pow(1.005, 12), 2));

        aluguel.AplicarReajuste(apartamento.Id, reajuste.NovoValor, reajuste.Aniversario);
        contexto.RepositorioImovel.BuscarPorBem(apartamento.Id)!.ValorAluguel!.Valor.ShouldBe(reajuste.NovoValor);
        contexto.FonteFinanceira().Lancamentos.Listar().Single(l => l.Recorrente).Valor.Valor.ShouldBe(reajuste.NovoValor);
        aluguel.Contrato(apartamento.Id)!.ProximoReajuste.ShouldBe(new DateOnly(2027, 3, 10));

        // Carnê-leão: aluguel de 6.000 recebido em junho/2026, IPTU de 400 pago pelo locador.
        contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Receita, conta.Id, null, 6000m, new DateOnly(2026, 6, 5), new DateOnly(2026, 6, 5),
            "Aluguel junho", CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido), Bem: apartamento.Id));
        contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 400m, new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 10),
            "IPTU", CategoriasPadrao.Id(CategoriasPadrao.Iptu), Bem: apartamento.Id));
        var junho = aluguel.CarneLeao(2026, contexto.LivroCaixa().Movimentos()).Single(m => m.Mes.Month == 6);
        junho.Recebido.ShouldBe(6000m);
        junho.Deducoes.ShouldBe(400m);
        junho.Base.ShouldBe(5600m);
        var (tabela, reducao) = TabelaIrMensal.Calcular(junho.Mes, 5600m, 5600m);
        junho.Imposto.ShouldBe(tabela - reducao);
        junho.Darf.ShouldBe(junho.Imposto);
        junho.Vencimento.ShouldBe(new DateOnly(2026, 7, 31));

        aluguel.SalvarContrato(aluguel.Contrato(apartamento.Id)! with { InquilinoPessoaJuridica = true });
        aluguel.CarneLeao(2026, contexto.LivroCaixa().Movimentos()).Sum(m => m.Recebido).ShouldBe(0); // empresa retém na fonte
    }

    /// <summary>IPTU pago pelo financeiro sem o bem: ligado depois pela ficha do imóvel, passa a deduzir no carnê-leão; solto, deixa.</summary>
    [Fact]
    public void LancamentoLigadoDepoisAoImovelEntraNoCarneLeao()
    {
        var contexto = Contexto();
        var casa = contexto.CadastrarBem().Executar(new CadastrarBemComando("Casa", TipoBem.Imovel, null, null, null, null));
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, new DateOnly(2025, 1, 1), null));
        contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Receita, conta.Id, null, 3000m, new DateOnly(2026, 6, 5), new DateOnly(2026, 6, 5),
            "Aluguel junho", CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido), Bem: casa.Id));
        var iptu = contexto.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 400m, new DateOnly(2026, 6, 10),
            new DateOnly(2026, 6, 10), "IPTU", CategoriasPadrao.Id(CategoriasPadrao.Iptu))).Single();
        var aluguelId = contexto.RepositorioLancamento.Listar().Single(l => l.BemId == casa.Id).Id;
        decimal DeducaoJunho() => contexto.AluguelImovel().CarneLeao(2026, contexto.LivroCaixa().Movimentos()).Single(m => m.Mes.Month == 6).Deducoes;
        DeducaoJunho().ShouldBe(0);

        contexto.Lancamentos().LigarAoBem(casa.Id, [aluguelId, iptu.Id]).ShouldBe(1);
        contexto.RepositorioLancamento.BuscarPorId(iptu.Id)!.BemId.ShouldBe(casa.Id);
        DeducaoJunho().ShouldBe(400m);

        contexto.Lancamentos().LigarAoBem(casa.Id, [aluguelId]).ShouldBe(1);
        contexto.RepositorioLancamento.BuscarPorId(iptu.Id)!.BemId.ShouldBeNull();
        DeducaoJunho().ShouldBe(0);
    }

    [Fact]
    public void VendaComGanhoDeCapitalEOutrasDeducoes()
    {
        var contexto = Contexto();
        var carro = contexto.CadastrarBem().Executar(new CadastrarBemComando("Moto", TipoBem.Veiculo, new DateOnly(2020, 1, 1), 20000m, "BRL", null));
        var quadro = contexto.CadastrarBem().Executar(new CadastrarBemComando("Quadro", TipoBem.Outro, new DateOnly(2020, 1, 1), 10000m, "BRL", null));
        var ganho = contexto.GanhoCapital();
        ganho.RegistrarVenda(carro.Id, new DateOnly(2025, 5, 10), 18000m, new DateOnly(2026, 1, 1));
        ganho.RegistrarVenda(quadro.Id, new DateOnly(2025, 5, 20), 50000m, new DateOnly(2026, 1, 1));

        var vendas = ganho.DoAno(2025);
        vendas.Single(v => v.Bem == "Moto").Isento.ShouldBeTrue(); // vendeu por menos
        var arte = vendas.Single(v => v.Bem == "Quadro");
        arte.Ganho.ShouldBe(40000m);
        arte.Isento.ShouldBeFalse(); // acima de R$ 35 mil no mês
        arte.Imposto.ShouldBe(6000m);
        arte.Vencimento.ShouldBe(new DateOnly(2025, 6, 30));
        GanhoCapital.Imposto(6_000_000m).ShouldBe(5_000_000m * 0.15m + 1_000_000m * 0.175m);

        // "Bens e Direitos" de 2025: vendidos saem com zero; no de 2024 ainda eram seus.
        contexto.GerarRelatorioIrpf().Executar(2025).Bens.Single(b => b.Discriminacao.StartsWith("Quadro", StringComparison.Ordinal)).SituacaoAno.ShouldBe(0);
        contexto.GerarRelatorioIrpf().Executar(2024).Bens.Single(b => b.Discriminacao.StartsWith("Quadro", StringComparison.Ordinal)).SituacaoAno.ShouldBe(10000m);

        var ana = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ana", TipoBem.Pessoa, null, null, null, null));
        var conta = contexto.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, new DateOnly(2025, 1, 1), null));
        void Pagar(string categoria, decimal valor, TipoLancamento tipo = TipoLancamento.Despesa) =>
            contexto.Lancamentos().Registrar(new LancamentoComando(tipo, conta.Id, null, valor, new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 1), categoria,
                CategoriasPadrao.Id(categoria), Titular: ana.Id));
        Pagar(CategoriasPadrao.Escola, 5000m);
        Pagar(CategoriasPadrao.PrevidenciaPgbl, 10000m);
        Pagar(CategoriasPadrao.Salario, 60000m, TipoLancamento.Receita);
        var deducoes = OutrasDeducoesIr.Calcular(2025, contexto.LivroCaixa().Movimentos(), _ => "Ana");
        deducoes.Educacao.Single().Dedutivel.ShouldBe(OutrasDeducoesIr.LimiteEducacao);
        deducoes.PgblDedutivel.ShouldBe(7200m); // 12% de 60 mil
        deducoes.ParaTexto().ShouldContain("Instrução — Ana");
    }

    private static byte[] Xlsx(params string[][] linhas)
    {
        string Coluna(int i) => ((char)('A' + i)).ToString();
        var planilha = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        for (var l = 0; l < linhas.Length; l++)
        {
            planilha.Append($"<row r=\"{l + 1}\">");
            for (var c = 0; c < linhas[l].Length; c++)
            {
                var valor = System.Security.SecurityElement.Escape(linhas[l][c]);
                planilha.Append(decimal.TryParse(linhas[l][c], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _)
                    ? $"<c r=\"{Coluna(c)}{l + 1}\"><v>{valor}</v></c>"
                    : $"<c r=\"{Coluna(c)}{l + 1}\" t=\"inlineStr\"><is><t>{valor}</t></is></c>");
            }

            planilha.Append("</row>");
        }

        planilha.Append("</sheetData></worksheet>");
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entrada(string nome, string conteudo)
            {
                using var escritor = new StreamWriter(zip.CreateEntry(nome).Open());
                escritor.Write(conteudo);
            }

            Entrada("xl/workbook.xml", """<?xml version="1.0"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Negociação" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Entrada("xl/_rels/workbook.xml.rels", """<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Target="worksheets/sheet1.xml" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"/></Relationships>""");
            Entrada("xl/worksheets/sheet1.xml", planilha.ToString());
        }

        return memoria.ToArray();
    }

    [Fact]
    public void PlanilhasDaB3ViramOperacoesSemRepetir()
    {
        var contexto = Contexto();
        var corretora = contexto.GerenciarContas().Criar(new ContaComando("Corretora", TipoConta.ContaCorrente, null, "BRL", 0, new DateOnly(2025, 1, 1), null));
        var negociacao = Xlsx(
            ["Data do Negócio", "Tipo de Movimentação", "Mercado", "Prazo/Vencimento", "Instituição", "Código de Negociação", "Quantidade", "Preço", "Valor"],
            ["10/02/2025", "Compra", "Mercado à Vista", "-", "CORRETORA X", "PETR4", "100", "35.5", "3550"],
            ["11/02/2025", "Compra", "Mercado Fracionário", "-", "CORRETORA X", "HGLG11F", "3", "160", "480"],
            ["20/03/2025", "Venda", "Mercado à Vista", "-", "CORRETORA X", "PETR4", "50", "40", "2000"]);
        var movimentacao = Xlsx(
            ["Entrada/Saída", "Data", "Movimentação", "Produto", "Instituição", "Quantidade", "Preço unitário", "Valor da Operação"],
            ["Credito", "15/04/2025", "Dividendo", "PETR4 - PETROLEO BRASILEIRO S.A. PETROBRAS", "CORRETORA X", "50", "0.9", "45"],
            ["Credito", "15/04/2025", "Transferência - Liquidação", "PETR4 - PETROLEO BRASILEIRO S.A. PETROBRAS", "CORRETORA X", "50", "-", "-"]);
        var importacao = contexto.ImportacaoB3();

        int Importar(byte[] arquivo, out PlanoImportacaoB3 plano)
        {
            var (operacoes, ignoradas) = ImportacaoB3.Interpretar(ImportacaoB3.LerXlsx(new MemoryStream(arquivo)));
            plano = importacao.Planejar(operacoes, ignoradas);
            return importacao.Executar(plano, corretora.Id, null);
        }

        Importar(negociacao, out var primeiro).ShouldBe(3);
        primeiro.Novas.Single(n => n.Operacao.Codigo == "HGLG11").Classe.ShouldBe(ClasseAtivo.Fii);
        Importar(movimentacao, out var proventos).ShouldBe(1);
        proventos.Ignoradas.ShouldBe(1);
        Importar(negociacao, out var repetido).ShouldBe(0);
        repetido.JaRegistradas.ShouldBe(3);

        var petr4 = contexto.Investimentos().Carteira(new DateOnly(2025, 12, 31)).Single(p => p.Ativo.Codigo == "PETR4");
        petr4.Quantidade.ShouldBe(50m);
        contexto.RepositorioOperacaoInvestimento.Listar().Count(o => o.Tipo == TipoOperacao.Dividendo).ShouldBe(1);
    }
}
