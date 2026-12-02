using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Apresentacao.Semeadura;

/// <summary>Finanças do ambiente de teste: contas, cartão com parcelas, salário recorrente, orçamento, metas, investimentos
/// (com venda e proventos), um financiamento e uma regra de importação. Só na primeira vez (sem nenhuma conta).</summary>
internal static class DadosFicticiosFinanceiro
{
    internal static void PopularSeNecessario(ContextoAplicacao contexto, DateOnly hoje, Bem titular)
    {
        if (contexto.RepositorioContaFinanceira.Listar().Count > 0)
        {
            return;
        }

        var contas = contexto.GerenciarContas();
        var inicio = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-3);
        var corrente = contas.Criar(new ContaComando("Conta corrente demo", TipoConta.ContaCorrente, "Banco Demo", "BRL", 4500m, inicio, titular.Id));
        var poupanca = contas.Criar(new ContaComando("Poupança demo", TipoConta.Poupanca, "Banco Demo", "BRL", 8000m, inicio, titular.Id));
        var cartao = contas.Criar(new ContaComando("Cartão demo", TipoConta.CartaoCredito, "Banco Demo", "BRL", 0, inicio, titular.Id, 6000m, 3, 10, corrente.Id));
        var corretora = contas.Criar(new ContaComando("Corretora demo", TipoConta.Investimento, "Corretora Demo", "BRL", 2000m, inicio, titular.Id));
        var lancamentos = contexto.Lancamentos();
        lancamentos.DefinirContaPadrao(corrente.Id);

        CategoriaId Cat(string chave) => CategoriasPadrao.Id(chave);
        void Pagar(Lancamento l, DateOnly data) => lancamentos.Pagar(OrigemMovimento.Lancamento, l.Id.Valor, data);

        // Salário e streaming recorrentes: pagar cada mês gera o seguinte (o do mês que vem fica previsto).
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Receita, corrente.Id, null, 6500m, inicio.AddDays(4), null, "Salário",
            Cat(CategoriasPadrao.Salario), Recorrente: true)).Single();
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, cartao.Id, null, 55.90m, inicio.AddDays(14), null, "Streaming de vídeo",
            Cat("lazer/assinaturas"), Recorrente: true)).Single();
        for (var mes = 0; mes <= 3; mes++)
        {
            var data = inicio.AddMonths(mes).AddDays(4);
            if (data <= hoje)
            {
                var atual = contexto.RepositorioLancamento.Listar().Single(l => l.Descricao == "Salário" && l.PagoEm is null);
                Pagar(atual, data);
            }
        }


        var compras = new (int DiasAtras, decimal Valor, string Descricao, string Categoria, bool Cartao)[]
        {
            (80, 612.40m, "Supermercado do bairro", "alimentacao/mercado", true),
            (52, 588.15m, "Supermercado do bairro", "alimentacao/mercado", true),
            (20, 640.70m, "Supermercado do bairro", "alimentacao/mercado", true),
            (3, 211.30m, "Hortifruti", "alimentacao/mercado", true),
            (12, 89.90m, "IFOOD *Restaurante", "alimentacao/delivery", true),
            (6, 142.00m, "Restaurante japonês", "alimentacao/restaurantes", true),
            (40, 349.90m, "Tênis de corrida", "compras/roupas", true),
            (25, 180.00m, "Academia", "pessoal", false),
            (9, 120.00m, "Ração e petiscos", "pets", true)
        };
        foreach (var (dias, valor, descricao, categoria, noCartao) in compras)
        {
            var data = hoje.AddDays(-dias);
            if (data < inicio)
            {
                continue;
            }

            lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, noCartao ? cartao.Id : corrente.Id, null, valor, data, noCartao ? null : data,
                descricao, Cat(categoria)));
        }

        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, cartao.Id, null, 3600m, hoje.AddDays(-45), null, "Notebook novo (10x)",
            Cat("compras/eletronicos"), Parcelas: 10));
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Transferencia, corrente.Id, poupanca.Id, 1000m, hoje.AddDays(-30), hoje.AddDays(-30),
            "Guardar na poupança", null));
        lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, corrente.Id, null, 1450m, hoje.AddDays(5), null, "Escola das crianças",
            Cat("educacao/escola"), Recorrente: true));

        // Paga a fatura que já fechou (se houver), como faria o usuário.
        var movimentos = contexto.LivroCaixa().Movimentos();
        foreach (var fatura in LivroCaixa.Faturas(contexto.RepositorioContaFinanceira.BuscarPorId(cartao.Id)!, movimentos, hoje)
                     .Where(f => f.Vencimento < hoje.AddDays(-15) && f.Restante > 0))
        {
            lancamentos.PagarFatura(cartao.Id, fatura.Vencimento, corrente.Id, fatura.Restante, fatura.Vencimento);
        }

        var planejamento = contexto.PlanejamentoFinanceiro();
        planejamento.DefinirOrcamento(null, Cat("alimentacao"), null, 1500m);
        planejamento.DefinirOrcamento(null, Cat("lazer"), null, 400m);
        planejamento.DefinirOrcamento(null, Cat("compras"), titular.Id, 300m);
        planejamento.SalvarMeta(null, "Reserva de emergência", 30000m, hoje.AddMonths(18), poupanca.Id, 0);
        planejamento.SalvarMeta(null, "Viagem de férias", 8000m, hoje.AddMonths(8), null, 2500m);

        var investimentos = contexto.Investimentos();
        var petr = investimentos.CriarAtivo(new AtivoComando("Petrobras PN", "PETR4", ClasseAtivo.Acao, "BRL", corretora.Id, titular.Id, Cnpj: "33.000.167/0001-01"));
        investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Compra, hoje.AddDays(-85), 100, 3500m, Custos: 4.90m));
        investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Compra, hoje.AddDays(-60), 50, 1900m, Custos: 4.90m));
        investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Venda, hoje.AddDays(-20), 30, 1260m, Custos: 4.90m, ImpostoRetido: 0.06m));
        investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Dividendo, hoje.AddDays(-10), 0, 145m));
        investimentos.InformarCotacao(petr.Id, 40.15m, DateTimeOffset.Now);
        var fii = investimentos.CriarAtivo(new AtivoComando("CSHG Logística", "HGLG11", ClasseAtivo.Fii, "BRL", corretora.Id, titular.Id));
        investimentos.RegistrarOperacao(new OperacaoComando(fii.Id, TipoOperacao.Compra, hoje.AddDays(-70), 10, 1600m));
        investimentos.RegistrarOperacao(new OperacaoComando(fii.Id, TipoOperacao.Rendimento, hoje.AddDays(-15), 0, 11m));
        investimentos.InformarCotacao(fii.Id, 158.40m, DateTimeOffset.Now);
        var cdb = investimentos.CriarAtivo(new AtivoComando("CDB Banco Demo 110% CDI", null, ClasseAtivo.RendaFixa, "BRL", corretora.Id, titular.Id,
            Indexador.Cdi, 110, hoje.AddYears(2)));
        investimentos.RegistrarOperacao(new OperacaoComando(cdb.Id, TipoOperacao.Compra, hoje.AddDays(-75), 1, 10000m));
        var lci = investimentos.CriarAtivo(new AtivoComando("LCI Banco Demo", null, ClasseAtivo.RendaFixa, "BRL", null, titular.Id, Indexador.Cdi, 92,
            hoje.AddYears(1), IsentoIr: true));
        investimentos.RegistrarOperacao(new OperacaoComando(lci.Id, TipoOperacao.Compra, hoje.AddDays(-50), 1, 5000m));

        var emprestimos = contexto.Emprestimos();
        var moto = emprestimos.Criar(new EmprestimoComando("Financiamento da moto", TipoEmprestimo.Financiamento, "Financeira Demo", SistemaAmortizacao.Price,
            15000m, 1.39m, 36, hoje.AddMonths(-2), corrente.Id, titular.Id));
        foreach (var parcela in contexto.RepositorioLancamento.Listar().Where(l => l.OrigemId == moto.Id.Valor && l.Data < hoje.AddDays(-5)))
        {
            Pagar(parcela, parcela.Data);
        }

        contexto.ImportarExtrato().CriarRegra("IFOOD", Cat("alimentacao/delivery"), null);
    }
}
