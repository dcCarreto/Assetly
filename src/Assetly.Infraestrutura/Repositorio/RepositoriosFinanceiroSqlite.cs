using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Banco;
using Microsoft.Data.Sqlite;

namespace Assetly.Infraestrutura.Repositorio;

internal static class LeituraFinanceira
{
    internal static Guid? Guid(SqliteDataReader leitor, string coluna) =>
        ConversorSqlite.TextoColuna(leitor, coluna) is { Length: > 0 } texto ? System.Guid.Parse(texto) : null;

    internal static BemId? Bem(SqliteDataReader leitor, string coluna) => Guid(leitor, coluna) is { } id ? new BemId(id) : null;

    internal static ContaFinanceiraId? Conta(SqliteDataReader leitor, string coluna) => Guid(leitor, coluna) is { } id ? new ContaFinanceiraId(id) : null;

    internal static CategoriaId? Categoria(SqliteDataReader leitor, string coluna) => Guid(leitor, coluna) is { } id ? new CategoriaId(id) : null;

    internal static object Texto(Guid? id) => ConversorSqlite.Nulo(id?.ToString());
}

public sealed class RepositorioContaFinanceiraSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioContaFinanceira
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<ContaFinanceira> Listar() =>
        _executor.Consultar("SELECT * FROM contas_financeiras ORDER BY arquivada, nome", Mapear, "Não foi possível listar as contas");

    public ContaFinanceira? BuscarPorId(ContaFinanceiraId id) =>
        _executor.Consultar("SELECT * FROM contas_financeiras WHERE id = $id", Mapear, "Não foi possível buscar a conta", ("$id", id.Valor.ToString())).FirstOrDefault();

    public void Salvar(ContaFinanceira conta) =>
        _executor.Executar("""
            INSERT INTO contas_financeiras (id, nome, tipo, instituicao, moeda, saldo_inicial, saldo_inicial_em, titular_id, arquivada, limite,
                dia_fechamento, dia_vencimento, conta_pagamento_id)
            VALUES ($id, $nome, $tipo, $instituicao, $moeda, $saldo, $saldoEm, $titular, $arquivada, $limite, $fechamento, $vencimento, $pagamento)
            ON CONFLICT(id) DO UPDATE SET nome = excluded.nome, tipo = excluded.tipo, instituicao = excluded.instituicao, moeda = excluded.moeda,
                saldo_inicial = excluded.saldo_inicial, saldo_inicial_em = excluded.saldo_inicial_em, titular_id = excluded.titular_id,
                arquivada = excluded.arquivada, limite = excluded.limite, dia_fechamento = excluded.dia_fechamento,
                dia_vencimento = excluded.dia_vencimento, conta_pagamento_id = excluded.conta_pagamento_id
            """, "Não foi possível salvar a conta",
            ("$id", conta.Id.Valor.ToString()),
            ("$nome", conta.Nome),
            ("$tipo", ConversorSqlite.EnumParaTexto(conta.Tipo)),
            ("$instituicao", conta.Instituicao),
            ("$moeda", conta.Moeda),
            ("$saldo", ConversorSqlite.Texto(conta.SaldoInicial)!),
            ("$saldoEm", ConversorSqlite.Texto(conta.SaldoInicialEm)!),
            ("$titular", LeituraFinanceira.Texto(conta.TitularId?.Valor)),
            ("$arquivada", conta.Arquivada ? 1 : 0),
            ("$limite", ConversorSqlite.Nulo(ConversorSqlite.Texto(conta.Limite))),
            ("$fechamento", ConversorSqlite.Nulo(conta.DiaFechamento)),
            ("$vencimento", ConversorSqlite.Nulo(conta.DiaVencimento)),
            ("$pagamento", LeituraFinanceira.Texto(conta.ContaPagamentoId?.Valor)));

    public void Excluir(ContaFinanceiraId id) =>
        _executor.Executar("DELETE FROM contas_financeiras WHERE id = $id", "Não foi possível excluir a conta", ("$id", id.Valor.ToString()));

    private static ContaFinanceira Mapear(SqliteDataReader leitor) =>
        ContaFinanceira.Restaurar(
            new ContaFinanceiraId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("nome")),
            ConversorSqlite.EnumDeTexto<TipoConta>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            leitor.GetString(leitor.GetOrdinal("instituicao")),
            leitor.GetString(leitor.GetOrdinal("moeda")),
            ConversorSqlite.DecimalOpcional(leitor, "saldo_inicial") ?? 0m,
            ConversorSqlite.Data(leitor, "saldo_inicial_em")!.Value,
            LeituraFinanceira.Bem(leitor, "titular_id"),
            leitor.GetInt64(leitor.GetOrdinal("arquivada")) != 0,
            ConversorSqlite.DecimalOpcional(leitor, "limite"),
            ConversorSqlite.InteiroOpcional(leitor, "dia_fechamento"),
            ConversorSqlite.InteiroOpcional(leitor, "dia_vencimento"),
            LeituraFinanceira.Conta(leitor, "conta_pagamento_id"));
}

public sealed class RepositorioCategoriaSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioCategoria
{
    private const string SqlSalvar = """
        INSERT INTO categorias_financeiras (id, nome, tipo, pai_id, sistema, oculta) VALUES ($id, $nome, $tipo, $pai, $sistema, $oculta)
        ON CONFLICT(id) DO UPDATE SET nome = excluded.nome, tipo = excluded.tipo, pai_id = excluded.pai_id, sistema = excluded.sistema, oculta = excluded.oculta
        """;

    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Categoria> Listar() =>
        _executor.Consultar("SELECT * FROM categorias_financeiras ORDER BY nome", leitor => Categoria.Restaurar(
            new CategoriaId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("nome")),
            ConversorSqlite.EnumDeTexto<TipoCategoria>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            LeituraFinanceira.Categoria(leitor, "pai_id"),
            leitor.GetInt64(leitor.GetOrdinal("sistema")) != 0,
            leitor.GetInt64(leitor.GetOrdinal("oculta")) != 0), "Não foi possível listar as categorias");

    public void Salvar(Categoria categoria) => _executor.Executar(SqlSalvar, "Não foi possível salvar a categoria", Parametros(categoria));

    public void SalvarTodos(IEnumerable<Categoria> categorias) =>
        _executor.ExecutarEmLote(SqlSalvar, "Não foi possível salvar as categorias", categorias.Select(Parametros));

    public void Excluir(CategoriaId id) =>
        _executor.Executar("DELETE FROM categorias_financeiras WHERE id = $id", "Não foi possível excluir a categoria", ("$id", id.Valor.ToString()));

    private static (string, object)[] Parametros(Categoria categoria) =>
    [
        ("$id", categoria.Id.Valor.ToString()),
        ("$nome", categoria.Nome),
        ("$tipo", ConversorSqlite.EnumParaTexto(categoria.Tipo)),
        ("$pai", LeituraFinanceira.Texto(categoria.PaiId?.Valor)),
        ("$sistema", categoria.Sistema ? 1 : 0),
        ("$oculta", categoria.Oculta ? 1 : 0)
    ];
}

public sealed class RepositorioLancamentoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioLancamento
{
    private const string SqlSalvar = """
        INSERT INTO lancamentos (id, tipo, conta_id, conta_destino_id, valor, moeda, data, pago_em, descricao, categoria_id, titular_id, bem_id,
            observacoes, parcela, total_parcelas, grupo_id, recorrente, id_externo, fatura_referencia, origem_tipo, origem_id)
        VALUES ($id, $tipo, $conta, $destino, $valor, $moeda, $data, $pagoEm, $descricao, $categoria, $titular, $bem, $observacoes, $parcela,
            $totalParcelas, $grupo, $recorrente, $idExterno, $fatura, $origemTipo, $origemId)
        ON CONFLICT(id) DO UPDATE SET tipo = excluded.tipo, conta_id = excluded.conta_id, conta_destino_id = excluded.conta_destino_id,
            valor = excluded.valor, moeda = excluded.moeda, data = excluded.data, pago_em = excluded.pago_em, descricao = excluded.descricao,
            categoria_id = excluded.categoria_id, titular_id = excluded.titular_id, bem_id = excluded.bem_id, observacoes = excluded.observacoes,
            parcela = excluded.parcela, total_parcelas = excluded.total_parcelas, grupo_id = excluded.grupo_id, recorrente = excluded.recorrente,
            id_externo = excluded.id_externo, fatura_referencia = excluded.fatura_referencia, origem_tipo = excluded.origem_tipo,
            origem_id = excluded.origem_id
        """;

    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Lancamento> Listar() =>
        _executor.Consultar("SELECT * FROM lancamentos ORDER BY data DESC", Mapear, "Não foi possível listar os lançamentos");

    public Lancamento? BuscarPorId(LancamentoId id) =>
        _executor.Consultar("SELECT * FROM lancamentos WHERE id = $id", Mapear, "Não foi possível buscar o lançamento", ("$id", id.Valor.ToString())).FirstOrDefault();

    public void Salvar(Lancamento lancamento) => _executor.Executar(SqlSalvar, "Não foi possível salvar o lançamento", Parametros(lancamento));

    public void SalvarTodos(IEnumerable<Lancamento> lancamentos) =>
        _executor.ExecutarEmLote(SqlSalvar, "Não foi possível salvar os lançamentos", lancamentos.Select(Parametros));

    public void Excluir(LancamentoId id) =>
        _executor.Executar("DELETE FROM lancamentos WHERE id = $id", "Não foi possível excluir o lançamento", ("$id", id.Valor.ToString()));

    public void ExcluirTodos(IEnumerable<LancamentoId> ids) =>
        _executor.ExecutarEmLote("DELETE FROM lancamentos WHERE id = $id", "Não foi possível excluir os lançamentos",
            ids.Select(id => new (string, object)[] { ("$id", id.Valor.ToString()) }));

    private static (string, object)[] Parametros(Lancamento l) =>
    [
        ("$id", l.Id.Valor.ToString()),
        ("$tipo", ConversorSqlite.EnumParaTexto(l.Tipo)),
        ("$conta", l.ContaId.Valor.ToString()),
        ("$destino", LeituraFinanceira.Texto(l.ContaDestinoId?.Valor)),
        ("$valor", ConversorSqlite.Valor(l.Valor)!),
        ("$moeda", l.Valor.CodigoMoeda),
        ("$data", ConversorSqlite.Texto(l.Data)!),
        ("$pagoEm", ConversorSqlite.Nulo(ConversorSqlite.Texto(l.PagoEm))),
        ("$descricao", l.Descricao),
        ("$categoria", LeituraFinanceira.Texto(l.CategoriaId?.Valor)),
        ("$titular", LeituraFinanceira.Texto(l.TitularId?.Valor)),
        ("$bem", LeituraFinanceira.Texto(l.BemId?.Valor)),
        ("$observacoes", l.Observacoes),
        ("$parcela", ConversorSqlite.Nulo(l.Parcela)),
        ("$totalParcelas", ConversorSqlite.Nulo(l.TotalParcelas)),
        ("$grupo", LeituraFinanceira.Texto(l.GrupoId)),
        ("$recorrente", l.Recorrente ? 1 : 0),
        ("$idExterno", l.IdExterno),
        ("$fatura", ConversorSqlite.Nulo(ConversorSqlite.Texto(l.FaturaReferencia))),
        ("$origemTipo", ConversorSqlite.Nulo(l.Origem is { } origem ? ConversorSqlite.EnumParaTexto(origem) : null)),
        ("$origemId", LeituraFinanceira.Texto(l.OrigemId))
    ];

    private static Lancamento Mapear(SqliteDataReader leitor) =>
        Lancamento.Restaurar(
            new LancamentoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            ConversorSqlite.EnumDeTexto<TipoLancamento>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            new ContaFinanceiraId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("conta_id")))),
            LeituraFinanceira.Conta(leitor, "conta_destino_id"),
            ConversorSqlite.LerDinheiro(leitor, "valor", "moeda")!,
            ConversorSqlite.Data(leitor, "data")!.Value,
            ConversorSqlite.Data(leitor, "pago_em"),
            leitor.GetString(leitor.GetOrdinal("descricao")),
            LeituraFinanceira.Categoria(leitor, "categoria_id"),
            LeituraFinanceira.Bem(leitor, "titular_id"),
            LeituraFinanceira.Bem(leitor, "bem_id"),
            leitor.GetString(leitor.GetOrdinal("observacoes")),
            ConversorSqlite.InteiroOpcional(leitor, "parcela"),
            ConversorSqlite.InteiroOpcional(leitor, "total_parcelas"),
            LeituraFinanceira.Guid(leitor, "grupo_id"),
            leitor.GetInt64(leitor.GetOrdinal("recorrente")) != 0,
            leitor.GetString(leitor.GetOrdinal("id_externo")),
            ConversorSqlite.Data(leitor, "fatura_referencia"),
            ConversorSqlite.TextoColuna(leitor, "origem_tipo") is { Length: > 0 } origem ? ConversorSqlite.EnumDeTexto<OrigemLancamento>(origem) : null,
            LeituraFinanceira.Guid(leitor, "origem_id"));
}

public sealed class RepositorioVinculoFinanceiroSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioVinculoFinanceiro
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<VinculoFinanceiro> Listar() =>
        _executor.Consultar("SELECT * FROM vinculos_financeiros", leitor => new VinculoFinanceiro(
            ConversorSqlite.EnumDeTexto<OrigemMovimento>(leitor.GetString(leitor.GetOrdinal("origem_tipo"))),
            System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("origem_id"))),
            LeituraFinanceira.Conta(leitor, "conta_id"),
            LeituraFinanceira.Categoria(leitor, "categoria_id"),
            LeituraFinanceira.Bem(leitor, "titular_id")), "Não foi possível ler os vínculos do financeiro");

    public void Salvar(VinculoFinanceiro vinculo) =>
        _executor.Executar("""
            INSERT INTO vinculos_financeiros (origem_tipo, origem_id, conta_id, categoria_id, titular_id) VALUES ($origem, $id, $conta, $categoria, $titular)
            ON CONFLICT(origem_tipo, origem_id) DO UPDATE SET conta_id = excluded.conta_id, categoria_id = excluded.categoria_id, titular_id = excluded.titular_id
            """, "Não foi possível salvar o vínculo do financeiro",
            ("$origem", ConversorSqlite.EnumParaTexto(vinculo.Origem)),
            ("$id", vinculo.OrigemId.ToString()),
            ("$conta", LeituraFinanceira.Texto(vinculo.Conta?.Valor)),
            ("$categoria", LeituraFinanceira.Texto(vinculo.Categoria?.Valor)),
            ("$titular", LeituraFinanceira.Texto(vinculo.Titular?.Valor)));
}

public sealed class RepositorioConfiguracaoFinanceiraSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioConfiguracaoFinanceira
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public ConfiguracaoFinanceira Obter() =>
        _executor.Consultar("SELECT * FROM configuracao_financeira WHERE id = 1", leitor => new ConfiguracaoFinanceira(
                LeituraFinanceira.Conta(leitor, "conta_padrao_id"),
                leitor.GetInt64(leitor.GetOrdinal("cotacoes_automaticas")) != 0,
                leitor.GetInt64(leitor.GetOrdinal("aviso_cotacoes_aceito")) != 0,
                ConversorSqlite.DataHora(leitor, "cotacoes_atualizadas_em")),
            "Não foi possível ler a configuração do financeiro").FirstOrDefault() ?? new ConfiguracaoFinanceira(null);

    public void Salvar(ConfiguracaoFinanceira configuracao) =>
        _executor.Executar("""
            INSERT INTO configuracao_financeira (id, conta_padrao_id, cotacoes_automaticas, aviso_cotacoes_aceito, cotacoes_atualizadas_em)
            VALUES (1, $conta, $automaticas, $aviso, $atualizadas)
            ON CONFLICT(id) DO UPDATE SET conta_padrao_id = excluded.conta_padrao_id, cotacoes_automaticas = excluded.cotacoes_automaticas,
                aviso_cotacoes_aceito = excluded.aviso_cotacoes_aceito, cotacoes_atualizadas_em = excluded.cotacoes_atualizadas_em
            """, "Não foi possível salvar a configuração do financeiro",
            ("$conta", LeituraFinanceira.Texto(configuracao.ContaPadrao?.Valor)),
            ("$automaticas", configuracao.CotacoesAutomaticas ? 1 : 0),
            ("$aviso", configuracao.AvisoCotacoesAceito ? 1 : 0),
            ("$atualizadas", ConversorSqlite.Nulo(ConversorSqlite.Texto(configuracao.CotacoesAtualizadasEm))));
}

public sealed class RepositorioOrcamentoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioOrcamento
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Orcamento> Listar() =>
        _executor.Consultar("SELECT * FROM orcamentos", leitor => Orcamento.Restaurar(
            new OrcamentoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            new CategoriaId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("categoria_id")))),
            LeituraFinanceira.Bem(leitor, "titular_id"),
            ConversorSqlite.DecimalOpcional(leitor, "limite_mensal") ?? 0m), "Não foi possível listar os orçamentos");

    public void Salvar(Orcamento orcamento) =>
        _executor.Executar("""
            INSERT INTO orcamentos (id, categoria_id, titular_id, limite_mensal) VALUES ($id, $categoria, $titular, $limite)
            ON CONFLICT(id) DO UPDATE SET categoria_id = excluded.categoria_id, titular_id = excluded.titular_id, limite_mensal = excluded.limite_mensal
            """, "Não foi possível salvar o orçamento",
            ("$id", orcamento.Id.Valor.ToString()),
            ("$categoria", orcamento.CategoriaId.Valor.ToString()),
            ("$titular", LeituraFinanceira.Texto(orcamento.TitularId?.Valor)),
            ("$limite", ConversorSqlite.Texto(orcamento.LimiteMensal)!));

    public void Excluir(OrcamentoId id) =>
        _executor.Executar("DELETE FROM orcamentos WHERE id = $id", "Não foi possível excluir o orçamento", ("$id", id.Valor.ToString()));
}

public sealed class RepositorioMetaSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioMeta
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Meta> Listar() =>
        _executor.Consultar("SELECT * FROM metas ORDER BY nome", leitor => Meta.Restaurar(
            new MetaId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("nome")),
            ConversorSqlite.DecimalOpcional(leitor, "valor_alvo") ?? 0m,
            ConversorSqlite.Data(leitor, "prazo"),
            LeituraFinanceira.Conta(leitor, "conta_id"),
            ConversorSqlite.DecimalOpcional(leitor, "guardado") ?? 0m), "Não foi possível listar as metas");

    public void Salvar(Meta meta) =>
        _executor.Executar("""
            INSERT INTO metas (id, nome, valor_alvo, prazo, conta_id, guardado) VALUES ($id, $nome, $alvo, $prazo, $conta, $guardado)
            ON CONFLICT(id) DO UPDATE SET nome = excluded.nome, valor_alvo = excluded.valor_alvo, prazo = excluded.prazo,
                conta_id = excluded.conta_id, guardado = excluded.guardado
            """, "Não foi possível salvar a meta",
            ("$id", meta.Id.Valor.ToString()),
            ("$nome", meta.Nome),
            ("$alvo", ConversorSqlite.Texto(meta.ValorAlvo)!),
            ("$prazo", ConversorSqlite.Nulo(ConversorSqlite.Texto(meta.Prazo))),
            ("$conta", LeituraFinanceira.Texto(meta.ContaId?.Valor)),
            ("$guardado", ConversorSqlite.Texto(meta.Guardado)!));

    public void Excluir(MetaId id) =>
        _executor.Executar("DELETE FROM metas WHERE id = $id", "Não foi possível excluir a meta", ("$id", id.Valor.ToString()));
}

public sealed class RepositorioAtivoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioAtivo
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Ativo> Listar() =>
        _executor.Consultar("SELECT * FROM ativos ORDER BY arquivado, nome", Mapear, "Não foi possível listar os investimentos");

    public Ativo? BuscarPorId(AtivoId id) =>
        _executor.Consultar("SELECT * FROM ativos WHERE id = $id", Mapear, "Não foi possível buscar o investimento", ("$id", id.Valor.ToString())).FirstOrDefault();

    public void Salvar(Ativo ativo) =>
        _executor.Executar("""
            INSERT INTO ativos (id, nome, codigo, classe, moeda, conta_id, titular_id, indexador, taxa, vencimento, isento_ir, cnpj, cotacao, cotacao_em,
                fonte_cotacao, arquivado)
            VALUES ($id, $nome, $codigo, $classe, $moeda, $conta, $titular, $indexador, $taxa, $vencimento, $isento, $cnpj, $cotacao, $cotacaoEm, $fonte, $arquivado)
            ON CONFLICT(id) DO UPDATE SET nome = excluded.nome, codigo = excluded.codigo, classe = excluded.classe, moeda = excluded.moeda,
                conta_id = excluded.conta_id, titular_id = excluded.titular_id, indexador = excluded.indexador, taxa = excluded.taxa,
                vencimento = excluded.vencimento, isento_ir = excluded.isento_ir, cnpj = excluded.cnpj, cotacao = excluded.cotacao,
                cotacao_em = excluded.cotacao_em, fonte_cotacao = excluded.fonte_cotacao, arquivado = excluded.arquivado
            """, "Não foi possível salvar o investimento",
            ("$id", ativo.Id.Valor.ToString()),
            ("$nome", ativo.Nome),
            ("$codigo", ativo.Codigo),
            ("$classe", ConversorSqlite.EnumParaTexto(ativo.Classe)),
            ("$moeda", ativo.Moeda),
            ("$conta", LeituraFinanceira.Texto(ativo.ContaId?.Valor)),
            ("$titular", LeituraFinanceira.Texto(ativo.TitularId?.Valor)),
            ("$indexador", ConversorSqlite.Nulo(ativo.Indexador is { } indexador ? ConversorSqlite.EnumParaTexto(indexador) : null)),
            ("$taxa", ConversorSqlite.Nulo(ConversorSqlite.Texto(ativo.Taxa))),
            ("$vencimento", ConversorSqlite.Nulo(ConversorSqlite.Texto(ativo.Vencimento))),
            ("$isento", ativo.IsentoIr ? 1 : 0),
            ("$cnpj", ativo.Cnpj),
            ("$cotacao", ConversorSqlite.Nulo(ConversorSqlite.Texto(ativo.Cotacao))),
            ("$cotacaoEm", ConversorSqlite.Nulo(ConversorSqlite.Texto(ativo.CotacaoEm))),
            ("$fonte", ativo.FonteCotacao),
            ("$arquivado", ativo.Arquivado ? 1 : 0));

    public void Excluir(AtivoId id) =>
        _executor.Executar("DELETE FROM ativos WHERE id = $id", "Não foi possível excluir o investimento", ("$id", id.Valor.ToString()));

    private static Ativo Mapear(SqliteDataReader leitor) =>
        Ativo.Restaurar(
            new AtivoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("nome")),
            leitor.GetString(leitor.GetOrdinal("codigo")),
            ConversorSqlite.EnumDeTexto<ClasseAtivo>(leitor.GetString(leitor.GetOrdinal("classe"))),
            leitor.GetString(leitor.GetOrdinal("moeda")),
            LeituraFinanceira.Conta(leitor, "conta_id"),
            LeituraFinanceira.Bem(leitor, "titular_id"),
            ConversorSqlite.TextoColuna(leitor, "indexador") is { Length: > 0 } indexador ? ConversorSqlite.EnumDeTexto<Indexador>(indexador) : null,
            ConversorSqlite.DecimalOpcional(leitor, "taxa"),
            ConversorSqlite.Data(leitor, "vencimento"),
            leitor.GetInt64(leitor.GetOrdinal("isento_ir")) != 0,
            leitor.GetString(leitor.GetOrdinal("cnpj")),
            ConversorSqlite.DecimalOpcional(leitor, "cotacao"),
            ConversorSqlite.DataHora(leitor, "cotacao_em"),
            leitor.GetString(leitor.GetOrdinal("fonte_cotacao")),
            leitor.GetInt64(leitor.GetOrdinal("arquivado")) != 0);
}

public sealed class RepositorioOperacaoInvestimentoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioOperacaoInvestimento
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<OperacaoInvestimento> Listar() =>
        _executor.Consultar("SELECT * FROM operacoes_investimento ORDER BY data", leitor => OperacaoInvestimento.Restaurar(
            new OperacaoInvestimentoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            new AtivoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("ativo_id")))),
            ConversorSqlite.EnumDeTexto<TipoOperacao>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            ConversorSqlite.Data(leitor, "data")!.Value,
            ConversorSqlite.DecimalOpcional(leitor, "quantidade") ?? 0m,
            ConversorSqlite.DecimalOpcional(leitor, "valor") ?? 0m,
            ConversorSqlite.DecimalOpcional(leitor, "custos") ?? 0m,
            ConversorSqlite.DecimalOpcional(leitor, "imposto_retido") ?? 0m,
            leitor.GetInt64(leitor.GetOrdinal("day_trade")) != 0,
            leitor.GetString(leitor.GetOrdinal("observacao"))), "Não foi possível listar as operações");

    public void Salvar(OperacaoInvestimento o) =>
        _executor.Executar("""
            INSERT INTO operacoes_investimento (id, ativo_id, tipo, data, quantidade, valor, custos, imposto_retido, day_trade, observacao)
            VALUES ($id, $ativo, $tipo, $data, $quantidade, $valor, $custos, $imposto, $dayTrade, $observacao)
            ON CONFLICT(id) DO UPDATE SET ativo_id = excluded.ativo_id, tipo = excluded.tipo, data = excluded.data, quantidade = excluded.quantidade,
                valor = excluded.valor, custos = excluded.custos, imposto_retido = excluded.imposto_retido, day_trade = excluded.day_trade,
                observacao = excluded.observacao
            """, "Não foi possível salvar a operação",
            ("$id", o.Id.Valor.ToString()),
            ("$ativo", o.AtivoId.Valor.ToString()),
            ("$tipo", ConversorSqlite.EnumParaTexto(o.Tipo)),
            ("$data", ConversorSqlite.Texto(o.Data)!),
            ("$quantidade", ConversorSqlite.Texto(o.Quantidade)!),
            ("$valor", ConversorSqlite.Texto(o.Valor)!),
            ("$custos", ConversorSqlite.Texto(o.Custos)!),
            ("$imposto", ConversorSqlite.Texto(o.ImpostoRetido)!),
            ("$dayTrade", o.DayTrade ? 1 : 0),
            ("$observacao", o.Observacao));

    public void Excluir(OperacaoInvestimentoId id) =>
        _executor.Executar("DELETE FROM operacoes_investimento WHERE id = $id", "Não foi possível excluir a operação", ("$id", id.Valor.ToString()));
}

public sealed class RepositorioIndiceSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioIndice
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<ValorIndice> Listar(SerieIndice serie) =>
        _executor.Consultar("SELECT data, valor FROM indices_economicos WHERE serie = $serie ORDER BY data", leitor => new ValorIndice(
            ConversorSqlite.Data(leitor, "data")!.Value, ConversorSqlite.DecimalOpcional(leitor, "valor") ?? 0m),
            "Não foi possível ler os índices", ("$serie", (int)serie));

    public void Salvar(SerieIndice serie, IEnumerable<ValorIndice> valores) =>
        _executor.ExecutarEmLote("""
            INSERT INTO indices_economicos (serie, data, valor) VALUES ($serie, $data, $valor)
            ON CONFLICT(serie, data) DO UPDATE SET valor = excluded.valor
            """, "Não foi possível salvar os índices",
            valores.Select(v => new (string, object)[] { ("$serie", (int)serie), ("$data", ConversorSqlite.Texto(v.Data)!), ("$valor", ConversorSqlite.Texto(v.Valor)!) }));
}

public sealed class RepositorioEmprestimoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioEmprestimo
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<Emprestimo> Listar() =>
        _executor.Consultar("SELECT * FROM emprestimos ORDER BY descricao", leitor => Emprestimo.Restaurar(
            new EmprestimoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("descricao")),
            ConversorSqlite.EnumDeTexto<TipoEmprestimo>(leitor.GetString(leitor.GetOrdinal("tipo"))),
            leitor.GetString(leitor.GetOrdinal("credor")),
            ConversorSqlite.EnumDeTexto<SistemaAmortizacao>(leitor.GetString(leitor.GetOrdinal("sistema"))),
            ConversorSqlite.DecimalOpcional(leitor, "valor_financiado") ?? 0m,
            ConversorSqlite.DecimalOpcional(leitor, "taxa_mensal") ?? 0m,
            (int)leitor.GetInt64(leitor.GetOrdinal("parcelas")),
            ConversorSqlite.Data(leitor, "primeiro_vencimento")!.Value,
            new ContaFinanceiraId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("conta_id")))),
            LeituraFinanceira.Bem(leitor, "titular_id"),
            LeituraFinanceira.Bem(leitor, "bem_id")), "Não foi possível listar os empréstimos");

    public void Salvar(Emprestimo e) =>
        _executor.Executar("""
            INSERT INTO emprestimos (id, descricao, tipo, credor, sistema, valor_financiado, taxa_mensal, parcelas, primeiro_vencimento, conta_id, titular_id, bem_id)
            VALUES ($id, $descricao, $tipo, $credor, $sistema, $valor, $taxa, $parcelas, $vencimento, $conta, $titular, $bem)
            ON CONFLICT(id) DO UPDATE SET descricao = excluded.descricao, tipo = excluded.tipo, credor = excluded.credor, sistema = excluded.sistema,
                valor_financiado = excluded.valor_financiado, taxa_mensal = excluded.taxa_mensal, parcelas = excluded.parcelas,
                primeiro_vencimento = excluded.primeiro_vencimento, conta_id = excluded.conta_id, titular_id = excluded.titular_id, bem_id = excluded.bem_id
            """, "Não foi possível salvar o empréstimo",
            ("$id", e.Id.Valor.ToString()),
            ("$descricao", e.Descricao),
            ("$tipo", ConversorSqlite.EnumParaTexto(e.Tipo)),
            ("$credor", e.Credor),
            ("$sistema", ConversorSqlite.EnumParaTexto(e.Sistema)),
            ("$valor", ConversorSqlite.Texto(e.ValorFinanciado)!),
            ("$taxa", ConversorSqlite.Texto(e.TaxaMensal)!),
            ("$parcelas", e.Parcelas),
            ("$vencimento", ConversorSqlite.Texto(e.PrimeiroVencimento)!),
            ("$conta", e.ContaId.Valor.ToString()),
            ("$titular", LeituraFinanceira.Texto(e.TitularId?.Valor)),
            ("$bem", LeituraFinanceira.Texto(e.BemId?.Valor)));

    public void Excluir(EmprestimoId id) =>
        _executor.Executar("DELETE FROM emprestimos WHERE id = $id", "Não foi possível excluir o empréstimo", ("$id", id.Valor.ToString()));
}

public sealed class RepositorioRegraCategorizacaoSqlite(FabricaConexaoSqlite fabricaConexao) : IRepositorioRegraCategorizacao
{
    private readonly ExecutorSqlite _executor = new(fabricaConexao);

    public IReadOnlyList<RegraCategorizacao> Listar() =>
        _executor.Consultar("SELECT * FROM regras_categorizacao ORDER BY contem", leitor => RegraCategorizacao.Restaurar(
            new RegraCategorizacaoId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("id")))),
            leitor.GetString(leitor.GetOrdinal("contem")),
            new CategoriaId(System.Guid.Parse(leitor.GetString(leitor.GetOrdinal("categoria_id")))),
            LeituraFinanceira.Bem(leitor, "titular_id")), "Não foi possível listar as regras de categorização");

    public void Salvar(RegraCategorizacao regra) =>
        _executor.Executar("""
            INSERT INTO regras_categorizacao (id, contem, categoria_id, titular_id) VALUES ($id, $contem, $categoria, $titular)
            ON CONFLICT(id) DO UPDATE SET contem = excluded.contem, categoria_id = excluded.categoria_id, titular_id = excluded.titular_id
            """, "Não foi possível salvar a regra de categorização",
            ("$id", regra.Id.Valor.ToString()),
            ("$contem", regra.Contem),
            ("$categoria", regra.CategoriaId.Valor.ToString()),
            ("$titular", LeituraFinanceira.Texto(regra.TitularId?.Valor)));

    public void Excluir(RegraCategorizacaoId id) =>
        _executor.Executar("DELETE FROM regras_categorizacao WHERE id = $id", "Não foi possível excluir a regra", ("$id", id.Valor.ToString()));
}
