namespace Assetly.Dominio.Financeiro;

public readonly record struct ContaFinanceiraId(Guid Valor)
{
    public static ContaFinanceiraId Nova() => new(Guid.NewGuid());
}

public readonly record struct CategoriaId(Guid Valor)
{
    public static CategoriaId Nova() => new(Guid.NewGuid());
}

public readonly record struct LancamentoId(Guid Valor)
{
    public static LancamentoId Novo() => new(Guid.NewGuid());
}

public readonly record struct OrcamentoId(Guid Valor)
{
    public static OrcamentoId Novo() => new(Guid.NewGuid());
}

public readonly record struct MetaId(Guid Valor)
{
    public static MetaId Nova() => new(Guid.NewGuid());
}

public readonly record struct AtivoId(Guid Valor)
{
    public static AtivoId Novo() => new(Guid.NewGuid());
}

public readonly record struct OperacaoInvestimentoId(Guid Valor)
{
    public static OperacaoInvestimentoId Nova() => new(Guid.NewGuid());
}

public readonly record struct EmprestimoId(Guid Valor)
{
    public static EmprestimoId Novo() => new(Guid.NewGuid());
}

public readonly record struct RegraCategorizacaoId(Guid Valor)
{
    public static RegraCategorizacaoId Nova() => new(Guid.NewGuid());
}
