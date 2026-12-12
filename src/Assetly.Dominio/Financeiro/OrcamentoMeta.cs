using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

/// <summary>Limite mensal de gasto numa categoria (com as subcategorias dela), da família toda ou de uma pessoa. Em reais.</summary>
public sealed class Orcamento
{
    public OrcamentoId Id { get; }
    public CategoriaId CategoriaId { get; private set; }

    /// <summary>Nulo = o gasto de todos conta; senão, só o desta pessoa.</summary>
    public BemId? TitularId { get; private set; }

    public decimal LimiteMensal { get; private set; }

    private Orcamento(OrcamentoId id) => Id = id;

    public static Orcamento Criar(CategoriaId categoria, BemId? titular, decimal limiteMensal)
    {
        var orcamento = new Orcamento(OrcamentoId.Novo());
        orcamento.Atualizar(categoria, titular, limiteMensal);
        return orcamento;
    }

    public static Orcamento Restaurar(OrcamentoId id, CategoriaId categoria, BemId? titular, decimal limiteMensal)
    {
        var orcamento = new Orcamento(id);
        orcamento.Atualizar(categoria, titular, limiteMensal);
        return orcamento;
    }

    public void Atualizar(CategoriaId categoria, BemId? titular, decimal limiteMensal)
    {
        if (limiteMensal <= 0)
        {
            throw new ArgumentException("o limite do orçamento deve ser maior que zero.");
        }

        CategoriaId = categoria;
        TitularId = titular;
        LimiteMensal = Math.Round(limiteMensal, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Objetivo de dinheiro guardado (reserva de emergência, viagem, entrada do apartamento). O quanto já foi guardado
/// vem do saldo da conta ligada a ela; sem conta, o usuário informa.</summary>
public sealed class Meta
{
    public const int TamanhoMaximoNome = 80;

    public MetaId Id { get; }
    public string Nome { get; private set; } = string.Empty;
    public decimal ValorAlvo { get; private set; }
    public DateOnly? Prazo { get; private set; }
    public ContaFinanceiraId? ContaId { get; private set; }

    /// <summary>Usado só quando não há conta ligada.</summary>
    public decimal Guardado { get; private set; }

    private Meta(MetaId id) => Id = id;

    public static Meta Criar(string? nome, decimal valorAlvo, DateOnly? prazo, ContaFinanceiraId? conta, decimal guardado)
    {
        var meta = new Meta(MetaId.Nova());
        meta.Atualizar(nome, valorAlvo, prazo, conta, guardado);
        return meta;
    }

    public static Meta Restaurar(MetaId id, string nome, decimal valorAlvo, DateOnly? prazo, ContaFinanceiraId? conta, decimal guardado)
    {
        var meta = new Meta(id);
        meta.Atualizar(nome, valorAlvo, prazo, conta, guardado);
        return meta;
    }

    public void Atualizar(string? nome, decimal valorAlvo, DateOnly? prazo, ContaFinanceiraId? conta, decimal guardado)
    {
        if (valorAlvo <= 0)
        {
            throw new ArgumentException("o valor da meta deve ser maior que zero.");
        }

        Nome = Validacao.ExigirTexto(nome, "nome da meta", TamanhoMaximoNome);
        ValorAlvo = Math.Round(valorAlvo, 2, MidpointRounding.AwayFromZero);
        Prazo = prazo;
        ContaId = conta;
        // Com conta ligada o valor informado não é usado, mas fica guardado: desligar a conta não pode perdê-lo.
        Guardado = Math.Round(Validacao.ExigirNaoNegativo(guardado, "valor guardado"), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Quanto falta guardar por mês, a partir de <paramref name="hoje"/>, para chegar ao alvo no prazo (nulo sem prazo).</summary>
    public decimal? PorMes(decimal atual, DateOnly hoje)
    {
        if (Prazo is not { } prazo || atual >= ValorAlvo)
        {
            return Prazo is null ? null : 0;
        }

        var meses = Math.Max(1, (prazo.Year - hoje.Year) * 12 + prazo.Month - hoje.Month);
        return Math.Round((ValorAlvo - atual) / meses, 2, MidpointRounding.AwayFromZero);
    }
}
