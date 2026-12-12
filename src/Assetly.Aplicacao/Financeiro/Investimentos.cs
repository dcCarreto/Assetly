using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public sealed record AtivoComando(string? Nome, string? Codigo, ClasseAtivo Classe, string? Moeda, ContaFinanceiraId? Conta, BemId? Titular,
    Indexador? Indexador = null, decimal? Taxa = null, DateOnly? Vencimento = null, bool IsentoIr = false, string? Cnpj = null);

public sealed record OperacaoComando(AtivoId Ativo, TipoOperacao Tipo, DateOnly Data, decimal Quantidade, decimal Valor, decimal Custos = 0,
    decimal ImpostoRetido = 0, bool DayTrade = false, string? Observacao = null);

/// <summary>Investimentos: cadastro, operações (compra, venda, proventos), cotação informada e a carteira.</summary>
public sealed class Investimentos(FonteFinanceira fonte, IRepositorioIndice indices)
{
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    private readonly IRepositorioIndice _indices = indices ?? throw new ArgumentNullException(nameof(indices));

    public Ativo CriarAtivo(AtivoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ativo = Ativo.Criar(comando.Nome, comando.Codigo, comando.Classe, comando.Moeda, Conta(comando.Conta), Titular(comando.Titular));
        Completar(ativo, comando);
        _fonte.Ativos.Salvar(ativo);
        return ativo;
    }

    public Ativo EditarAtivo(AtivoId id, AtivoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ativo = Exigir(id);
        ativo.Atualizar(comando.Nome, comando.Codigo, comando.Classe, comando.Moeda, Conta(comando.Conta), Titular(comando.Titular));
        Completar(ativo, comando);
        _fonte.Ativos.Salvar(ativo);
        return ativo;
    }

    public void Arquivar(AtivoId id, bool arquivar)
    {
        var ativo = Exigir(id);
        ativo.Arquivar(arquivar);
        _fonte.Ativos.Salvar(ativo);
    }

    public void ExcluirAtivo(AtivoId id)
    {
        var ativo = Exigir(id);
        if (_fonte.Operacoes.Listar().Any(o => o.AtivoId == id))
        {
            throw new InvalidOperationException($"\"{ativo.Nome}\" tem operações. Exclua as operações antes ou arquive o investimento (o histórico é usado no imposto de renda).");
        }

        _fonte.Ativos.Excluir(id);
    }

    /// <summary>Preço atual informado pelo usuário (nulo volta ao cálculo pelo indexador ou pelo custo).</summary>
    public void InformarCotacao(AtivoId id, decimal? preco, DateTimeOffset agora)
    {
        var ativo = Exigir(id);
        if (preco is { } valor)
        {
            ativo.DefinirCotacao(valor, agora, "manual");
        }
        else
        {
            ativo.LimparCotacao();
        }

        _fonte.Ativos.Salvar(ativo);
    }

    public OperacaoInvestimento RegistrarOperacao(OperacaoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var operacao = OperacaoInvestimento.Criar(comando.Ativo, comando.Tipo, comando.Data, comando.Quantidade, comando.Valor, comando.Custos,
            comando.ImpostoRetido, comando.DayTrade, comando.Observacao);
        Validar(operacao, null);
        _fonte.Operacoes.Salvar(operacao);
        return operacao;
    }

    public OperacaoInvestimento EditarOperacao(OperacaoInvestimentoId id, OperacaoComando comando)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var operacao = _fonte.Operacoes.Listar().FirstOrDefault(o => o.Id == id) ?? throw new RecursoNaoEncontradoExcecao("operação não encontrada.");
        operacao.Atualizar(comando.Ativo, comando.Tipo, comando.Data, comando.Quantidade, comando.Valor, comando.Custos, comando.ImpostoRetido,
            comando.DayTrade, comando.Observacao);
        Validar(operacao, id);
        _fonte.Operacoes.Salvar(operacao);
        return operacao;
    }

    /// <summary>Exclui a operação; uma compra só sai se nenhuma venda depois dela ficar sem o que vender.</summary>
    public void ExcluirOperacao(OperacaoInvestimentoId id)
    {
        if (_fonte.Operacoes.Listar().FirstOrDefault(o => o.Id == id) is { MexeNaQuantidade: true } operacao)
        {
            ChecarQuantidade(Exigir(operacao.AtivoId).Nome, _fonte.Operacoes.Listar().Where(o => o.AtivoId == operacao.AtivoId && o.Id != id),
                "exclua antes a venda ou corrija a quantidade dela.");
        }

        _fonte.Operacoes.Excluir(id);
    }

    public IReadOnlyList<PosicaoAtivo> Carteira(DateOnly hoje)
    {
        var operacoes = _fonte.Operacoes.Listar();
        var indices = Indices();
        return _fonte.Ativos.Listar().Select(a => Financeiro.Carteira.Posicao(a, operacoes, indices, hoje)).ToList();
    }

    /// <summary>Imposto de renda do ano: apuração mensal, DARFs e o que vai para a declaração.</summary>
    public ResumoIrFinanceiro ResumoIr(int ano) =>
        ImpostoRenda.Resumir(ano, _fonte.Ativos.Listar(), _fonte.Operacoes.Listar(), _fonte.Contas.Listar(), new LivroCaixa(_fonte).Movimentos(), Indices());

    /// <summary>Séries guardadas, lidas uma vez por consulta.</summary>
    public Func<SerieIndice, IReadOnlyList<ValorIndice>> Indices()
    {
        var cache = new Dictionary<SerieIndice, IReadOnlyList<ValorIndice>>();
        return serie => cache.TryGetValue(serie, out var valores) ? valores : cache[serie] = _indices.Listar(serie);
    }

    /// <summary>Uma venda não pode deixar a quantidade negativa em nenhuma data (vender o que ainda não se tinha).</summary>
    private void Validar(OperacaoInvestimento operacao, OperacaoInvestimentoId? editada)
    {
        var ativo = Exigir(operacao.AtivoId);
        if (!operacao.MexeNaQuantidade)
        {
            return;
        }

        ChecarQuantidade(ativo.Nome, _fonte.Operacoes.Listar().Where(o => o.AtivoId == ativo.Id && o.Id != editada).Append(operacao),
            "registre antes a compra (ou a posição inicial).");
    }

    /// <summary>Percorre as operações por data e recusa a primeira venda que deixaria a quantidade negativa.</summary>
    public static void ChecarQuantidade(string nome, IEnumerable<OperacaoInvestimento> operacoes, string oQueFazer)
    {
        decimal quantidade = 0;
        foreach (var o in operacoes.Where(o => o.MexeNaQuantidade).OrderBy(o => o.Data).ThenBy(o => o.Tipo == TipoOperacao.Venda ? 1 : 0))
        {
            quantidade += o.Tipo == TipoOperacao.Compra ? o.Quantidade : -o.Quantidade;
            if (quantidade < 0)
            {
                throw new InvalidOperationException($"a venda de {o.Data:dd/MM/yyyy} deixaria \"{nome}\" com quantidade negativa: {oQueFazer}");
            }
        }
    }

    private static void Completar(Ativo ativo, AtivoComando comando)
    {
        ativo.DefinirRendaFixa(comando.Indexador, comando.Taxa, comando.Vencimento, comando.IsentoIr);
        ativo.DefinirCnpj(comando.Cnpj);
    }

    private Ativo Exigir(AtivoId id) => _fonte.Ativos.BuscarPorId(id) ?? throw new RecursoNaoEncontradoExcecao("investimento não encontrado.");

    private ContaFinanceiraId? Conta(ContaFinanceiraId? conta) =>
        conta is { } id && _fonte.Contas.BuscarPorId(id) is null ? throw new RecursoNaoEncontradoExcecao("conta não encontrada.") : conta;

    private BemId? Titular(BemId? titular) =>
        titular is null ? null : ApoioCasosUso.ExigirResponsavel(_fonte.Bens, titular, new BemId(Guid.Empty));
}

public sealed record ResultadoCotacoes(int Atualizadas, int IndicesNovos, IReadOnlyList<string> SemCotacao);

/// <summary>Obtém na internet a cotação dos investimentos com código e os índices (CDI, Selic, IPCA) que a renda fixa usa.
/// Chamado pelo botão "Obter cotações" ou sozinho, se o usuário ligou isso em Configurações.</summary>
public sealed class ObterCotacoes(FonteFinanceira fonte, IRepositorioIndice indices, IServicoCotacoes servico,
    Func<IReadOnlyList<(SerieIndice Serie, DateOnly Desde)>>? outrasSeries = null)
{
    /// <summary>Séries pedidas por outros módulos (o IGP-M e o IPCA dos reajustes de aluguel).</summary>
    private IReadOnlyList<(SerieIndice Serie, DateOnly Desde)> OutrasSeries() => outrasSeries?.Invoke() ?? [];

    /// <summary>Cotações automáticas: no máximo uma vez a cada tantas horas.</summary>
    public const int IntervaloHoras = 6;

    public bool Devida(DateTimeOffset agora)
    {
        var configuracao = fonte.Configuracao.Obter();
        return configuracao.CotacoesAutomaticas && configuracao.AvisoCotacoesAceito
            && (configuracao.CotacoesAtualizadasEm is not { } ultima || agora - ultima >= TimeSpan.FromHours(IntervaloHoras))
            && (fonte.Ativos.Listar().Any(a => !a.Arquivado) || OutrasSeries().Count > 0);
    }

    /// <summary>O código no formato do serviço de cotações (PETR4 → PETR4.SA; BTC → BTC-USD, convertido depois pelo câmbio), ou
    /// nulo se não há cotação online.</summary>
    public static string? CodigoOnline(Ativo ativo)
    {
        ArgumentNullException.ThrowIfNull(ativo);
        var codigo = ativo.Codigo;
        if (codigo.Length == 0)
        {
            return null;
        }

        if (codigo.Contains('.', StringComparison.Ordinal) || codigo.Contains('-', StringComparison.Ordinal) || codigo.Contains('=', StringComparison.Ordinal))
        {
            return codigo;
        }

        return ativo.Classe switch
        {
            ClasseAtivo.Acao or ClasseAtivo.Fii or ClasseAtivo.Etf or ClasseAtivo.Bdr when ativo.Moeda == "BRL" => codigo + ".SA",
            ClasseAtivo.Acao or ClasseAtivo.Etf => codigo,
            ClasseAtivo.Cripto => $"{codigo}-USD",
            _ => null
        };
    }

    public async Task<ResultadoCotacoes> ExecutarAsync(DateTimeOffset agora, CancellationToken cancelamento)
    {
        var hoje = DateOnly.FromDateTime(agora.LocalDateTime);
        var ativos = fonte.Ativos.Listar().Where(a => !a.Arquivado).ToList();
        var porCodigo = ativos.Select(a => (Ativo: a, Codigo: CodigoOnline(a))).Where(x => x.Codigo is not null).ToLookup(x => x.Codigo!, x => x.Ativo);
        // Cripto vem em dólar: pede junto o câmbio para a moeda do investimento (USDBRL=X).
        var cambios = ativos.Where(a => a.Classe == ClasseAtivo.Cripto && a.Moeda != "USD" && CodigoOnline(a) is { } c && c.EndsWith("-USD", StringComparison.Ordinal))
            .Select(a => $"USD{a.Moeda}=X").Distinct().ToList();
        var pedidos = porCodigo.Select(g => g.Key).Concat(cambios).Distinct().ToList();
        var cotacoes = pedidos.Count == 0 ? [] : await servico.CotacoesAsync(pedidos, cancelamento).ConfigureAwait(false);
        var precos = cotacoes.ToDictionary(c => c.Codigo, c => c.Preco, StringComparer.OrdinalIgnoreCase);
        var atualizadas = 0;
        var atualizados = new HashSet<AtivoId>();
        foreach (var cotacao in cotacoes)
        {
            foreach (var ativo in porCodigo[cotacao.Codigo])
            {
                var mesmaMoeda = cotacao.Moeda.Length == 0 || cotacao.Moeda.Equals(ativo.Moeda, StringComparison.OrdinalIgnoreCase);
                decimal? preco = mesmaMoeda ? cotacao.Preco
                    : precos.TryGetValue($"{cotacao.Moeda}{ativo.Moeda}=X", out var cambio) ? Math.Round(cotacao.Preco * cambio, 8, MidpointRounding.AwayFromZero) : null;
                if (preco is { } valor)
                {
                    ativo.DefinirCotacao(valor, cotacao.Em, "Yahoo Finance");
                    fonte.Ativos.Salvar(ativo);
                    atualizados.Add(ativo.Id);
                    atualizadas++;
                }
            }
        }

        var semCotacao = porCodigo.SelectMany(g => g).Where(a => !atualizados.Contains(a.Id)).Select(a => a.Nome).ToList();

        var operacoes = fonte.Operacoes.Listar();
        var novos = 0;
        var outras = OutrasSeries();
        foreach (var (serie, indexador) in new[] { (SerieIndice.Cdi, Indexador.Cdi), (SerieIndice.Selic, Indexador.Selic), (SerieIndice.Ipca, Indexador.Ipca),
                     (SerieIndice.Igpm, (Indexador?)null) })
        {
            var usam = ativos.Where(a => a.UsaIndexador && indexador is not null && a.Indexador == indexador).Select(a => a.Id).ToHashSet();
            var primeira = operacoes.Where(o => usam.Contains(o.AtivoId)).Select(o => (DateOnly?)o.Data)
                .Concat(outras.Where(o => o.Serie == serie).Select(o => (DateOnly?)o.Desde)).Min();
            if (primeira is null)
            {
                continue;
            }

            var guardados = indices.Listar(serie);
            // A série guardada já cobre desde a primeira aplicação (o 1º valor vem no dia útil seguinte, por isso a folga): continua
            // de onde parou. Senão, busca desde a aplicação (o que já existe é só sobrescrito).
            var desde = guardados.Count > 0 && guardados[0].Data <= primeira.Value.AddDays(10) ? guardados[^1].Data.AddDays(1) : primeira.Value;
            if (serie is SerieIndice.Ipca or SerieIndice.Igpm)
            {
                desde = new DateOnly(desde.Year, desde.Month, 1);
            }

            if (desde > hoje)
            {
                continue;
            }

            var valores = await servico.IndiceAsync(serie, desde, hoje, cancelamento).ConfigureAwait(false);
            indices.Salvar(serie, valores);
            novos += valores.Count;
        }

        fonte.Configuracao.Salvar(fonte.Configuracao.Obter() with { CotacoesAtualizadasEm = agora });
        return new ResultadoCotacoes(atualizadas, novos, semCotacao);
    }
}
