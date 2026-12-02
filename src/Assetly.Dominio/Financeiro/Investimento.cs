using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

public enum ClasseAtivo
{
    Acao,
    Fii,
    Etf,
    Bdr,
    RendaFixa,
    TesouroDireto,
    Fundo,
    Cripto,
    Previdencia,
    Outro
}

/// <summary>Como uma aplicação de renda fixa (ou título do Tesouro) rende: taxa fixa ao ano, percentual do CDI ou da Selic,
/// ou IPCA mais uma taxa ao ano.</summary>
public enum Indexador
{
    Prefixado,
    Cdi,
    Selic,
    Ipca
}

public enum TipoOperacao
{
    Compra,
    Venda,
    Dividendo,
    Jcp,
    Rendimento,
    Amortizacao
}

/// <summary>
/// Um investimento: ação, FII, ETF, BDR, renda fixa (CDB, LCI, LCA, debênture...), Tesouro Direto, fundo, cripto, previdência.
/// A conta é a da corretora ou banco, de onde sai e para onde volta o dinheiro das operações.
/// </summary>
public sealed class Ativo
{
    public const int TamanhoMaximoNome = 80;
    public const int TamanhoMaximoCodigo = 30;

    public AtivoId Id { get; }
    public string Nome { get; private set; } = string.Empty;

    /// <summary>Código de negociação (PETR4, HGLG11, IVVB11, BTC-BRL...), usado para obter a cotação online. Vazio na renda fixa.</summary>
    public string Codigo { get; private set; } = string.Empty;

    public ClasseAtivo Classe { get; private set; }
    public string Moeda { get; private set; } = "BRL";
    public ContaFinanceiraId? ContaId { get; private set; }
    public BemId? TitularId { get; private set; }
    public Indexador? Indexador { get; private set; }

    /// <summary>Prefixado e IPCA+: % ao ano. CDI e Selic: % do índice (110 = 110% do CDI).</summary>
    public decimal? Taxa { get; private set; }

    public DateOnly? Vencimento { get; private set; }

    /// <summary>Isento de IR (LCI, LCA, CRI, CRA, debênture incentivada, poupança): vai para "rendimentos isentos" no IRPF.</summary>
    public bool IsentoIr { get; private set; }

    /// <summary>CNPJ do emissor, do fundo ou da corretora (o IRPF pede em Bens e Direitos).</summary>
    public string Cnpj { get; private set; } = string.Empty;

    public decimal? Cotacao { get; private set; }
    public DateTimeOffset? CotacaoEm { get; private set; }

    /// <summary>"manual" ou o serviço de onde veio a cotação.</summary>
    public string FonteCotacao { get; private set; } = string.Empty;

    public bool Arquivado { get; private set; }

    public bool EhRendaVariavel => Classe is ClasseAtivo.Acao or ClasseAtivo.Fii or ClasseAtivo.Etf or ClasseAtivo.Bdr;

    public bool UsaIndexador => Classe is ClasseAtivo.RendaFixa or ClasseAtivo.TesouroDireto;

    private Ativo(AtivoId id) => Id = id;

    public static Ativo Criar(string? nome, string? codigo, ClasseAtivo classe, string? moeda, ContaFinanceiraId? conta, BemId? titular)
    {
        var ativo = new Ativo(AtivoId.Novo());
        ativo.Atualizar(nome, codigo, classe, moeda, conta, titular);
        return ativo;
    }

    public static Ativo Restaurar(AtivoId id, string nome, string codigo, ClasseAtivo classe, string moeda, ContaFinanceiraId? conta, BemId? titular,
        Indexador? indexador, decimal? taxa, DateOnly? vencimento, bool isentoIr, string cnpj, decimal? cotacao, DateTimeOffset? cotacaoEm,
        string fonteCotacao, bool arquivado)
    {
        var ativo = new Ativo(id);
        ativo.Atualizar(nome, codigo, classe, moeda, conta, titular);
        ativo.DefinirRendaFixa(indexador, taxa, vencimento, isentoIr);
        ativo.Cnpj = cnpj;
        ativo.Cotacao = cotacao;
        ativo.CotacaoEm = cotacaoEm;
        ativo.FonteCotacao = fonteCotacao;
        ativo.Arquivado = arquivado;
        return ativo;
    }

    public void Atualizar(string? nome, string? codigo, ClasseAtivo classe, string? moeda, ContaFinanceiraId? conta, BemId? titular)
    {
        Nome = Validacao.ExigirTexto(nome, "nome do investimento", TamanhoMaximoNome);
        Codigo = Validacao.TextoOpcional(codigo, "código", TamanhoMaximoCodigo).ToUpperInvariant();
        Classe = classe;
        Moeda = Dinheiro.Zero(string.IsNullOrWhiteSpace(moeda) ? "BRL" : moeda).CodigoMoeda;
        ContaId = conta;
        TitularId = titular;
        if (!UsaIndexador)
        {
            Indexador = null;
            Taxa = null;
        }
    }

    public void DefinirRendaFixa(Indexador? indexador, decimal? taxa, DateOnly? vencimento, bool isentoIr)
    {
        if (UsaIndexador && indexador is not null && taxa is not > 0)
        {
            throw new ArgumentException(indexador is Financeiro.Indexador.Cdi or Financeiro.Indexador.Selic
                ? "informe o percentual do índice (ex.: 110 para 110% do CDI)."
                : "informe a taxa ao ano (ex.: 12,5).");
        }

        Indexador = UsaIndexador ? indexador : null;
        Taxa = UsaIndexador && indexador is not null ? taxa : null;
        Vencimento = vencimento;
        IsentoIr = isentoIr;
    }

    public void DefinirCnpj(string? cnpj) => Cnpj = CpfCnpj.Normalizar(cnpj, "CNPJ");

    public void DefinirCotacao(decimal preco, DateTimeOffset em, string fonte)
    {
        if (preco <= 0)
        {
            throw new ArgumentException("a cotação deve ser maior que zero.");
        }

        Cotacao = preco;
        CotacaoEm = em;
        FonteCotacao = Validacao.ExigirTexto(fonte, "fonte da cotação", 40);
    }

    public void LimparCotacao()
    {
        Cotacao = null;
        CotacaoEm = null;
        FonteCotacao = string.Empty;
    }

    public void Arquivar(bool arquivar) => Arquivado = arquivar;
}

/// <summary>
/// Uma operação num investimento. Compra e venda têm quantidade e valor total (quantidade × preço); proventos (dividendo, JCP,
/// rendimento de FII) e amortização têm só o valor recebido. Custos (corretagem, emolumentos) somam ao custo da compra e
/// reduzem o valor da venda. O imposto retido (JCP, "dedo-duro", IR da renda fixa) é descontado do que entra na conta.
/// </summary>
public sealed class OperacaoInvestimento
{
    public const int TamanhoMaximoObservacao = 200;

    public OperacaoInvestimentoId Id { get; }
    public AtivoId AtivoId { get; private set; }
    public TipoOperacao Tipo { get; private set; }
    public DateOnly Data { get; private set; }
    public decimal Quantidade { get; private set; }
    public decimal Valor { get; private set; }
    public decimal Custos { get; private set; }
    public decimal ImpostoRetido { get; private set; }

    /// <summary>Compra e venda no mesmo dia (day trade): 20% de IR, sem isenção.</summary>
    public bool DayTrade { get; private set; }

    public string Observacao { get; private set; } = string.Empty;

    public bool MexeNaQuantidade => Tipo is TipoOperacao.Compra or TipoOperacao.Venda;

    public decimal PrecoUnitario => Quantidade > 0 ? Valor / Quantidade : 0;

    /// <summary>O que entra (+) ou sai (−) da conta da corretora.</summary>
    public decimal EfeitoNaConta => Tipo switch
    {
        TipoOperacao.Compra => -(Valor + Custos),
        TipoOperacao.Venda => Valor - Custos - ImpostoRetido,
        _ => Valor - ImpostoRetido
    };

    private OperacaoInvestimento(OperacaoInvestimentoId id) => Id = id;

    public static OperacaoInvestimento Criar(AtivoId ativo, TipoOperacao tipo, DateOnly data, decimal quantidade, decimal valor, decimal custos = 0,
        decimal impostoRetido = 0, bool dayTrade = false, string? observacao = null)
    {
        var operacao = new OperacaoInvestimento(OperacaoInvestimentoId.Nova());
        operacao.Atualizar(ativo, tipo, data, quantidade, valor, custos, impostoRetido, dayTrade, observacao);
        return operacao;
    }

    public static OperacaoInvestimento Restaurar(OperacaoInvestimentoId id, AtivoId ativo, TipoOperacao tipo, DateOnly data, decimal quantidade,
        decimal valor, decimal custos, decimal impostoRetido, bool dayTrade, string observacao)
    {
        var operacao = new OperacaoInvestimento(id);
        operacao.Atualizar(ativo, tipo, data, quantidade, valor, custos, impostoRetido, dayTrade, observacao);
        return operacao;
    }

    public void Atualizar(AtivoId ativo, TipoOperacao tipo, DateOnly data, decimal quantidade, decimal valor, decimal custos, decimal impostoRetido,
        bool dayTrade, string? observacao)
    {
        var mexe = tipo is TipoOperacao.Compra or TipoOperacao.Venda;
        if (mexe && quantidade <= 0)
        {
            throw new ArgumentException("informe a quantidade comprada ou vendida.");
        }

        if (valor <= 0)
        {
            throw new ArgumentException("informe o valor da operação.");
        }

        AtivoId = ativo;
        Tipo = tipo;
        Data = data;
        Quantidade = mexe ? Math.Round(quantidade, 8, MidpointRounding.AwayFromZero) : 0;
        Valor = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        Custos = Math.Round(Validacao.ExigirNaoNegativo(custos, "custos"), 2, MidpointRounding.AwayFromZero);
        ImpostoRetido = tipo == TipoOperacao.Compra ? 0 : Math.Round(Validacao.ExigirNaoNegativo(impostoRetido, "imposto retido"), 2, MidpointRounding.AwayFromZero);
        DayTrade = mexe && dayTrade;
        Observacao = Validacao.TextoOpcional(observacao, "observação", TamanhoMaximoObservacao);
    }
}
