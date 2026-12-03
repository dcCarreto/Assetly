namespace Assetly.Dominio.Compartilhado;

/// <summary>Dia útil = segunda a sexta que não é feriado nacional. Os feriados vêm do serviço online (quando o usuário
/// obtém); sem eles, só sábados e domingos ficam de fora.</summary>
public static class DiasUteis
{
    private static IReadOnlySet<DateOnly> _feriados = new HashSet<DateOnly>();

    public static int QuantidadeFeriados => _feriados.Count;

    public static void DefinirFeriados(IEnumerable<DateOnly> feriados) => _feriados = feriados.ToHashSet();

    public static bool EhUtil(DateOnly dia) => dia.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_feriados.Contains(dia);

    /// <summary>Dias úteis depois de <paramref name="de"/> até <paramref name="ate"/> (inclusive).</summary>
    public static int Entre(DateOnly de, DateOnly ate)
    {
        var uteis = 0;
        for (var dia = de.AddDays(1); dia <= ate; dia = dia.AddDays(1))
        {
            uteis += EhUtil(dia) ? 1 : 0;
        }

        return uteis;
    }

    public static DateOnly UltimoDoMes(DateOnly mes)
    {
        var dia = new DateOnly(mes.Year, mes.Month, DateTime.DaysInMonth(mes.Year, mes.Month));
        while (!EhUtil(dia))
        {
            dia = dia.AddDays(-1);
        }

        return dia;
    }
}
