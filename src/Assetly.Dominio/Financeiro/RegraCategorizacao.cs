using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

/// <summary>Na importação de extratos: descrição que contém <see cref="Contem"/> (sem diferença de maiúsculas e acentos)
/// vai para a categoria (e, se escolhida, a pessoa).</summary>
public sealed class RegraCategorizacao
{
    public const int TamanhoMaximoTexto = 60;

    public RegraCategorizacaoId Id { get; }
    public string Contem { get; private set; } = string.Empty;
    public CategoriaId CategoriaId { get; private set; }
    public BemId? TitularId { get; private set; }

    private RegraCategorizacao(RegraCategorizacaoId id) => Id = id;

    public static RegraCategorizacao Criar(string? contem, CategoriaId categoria, BemId? titular)
    {
        var regra = new RegraCategorizacao(RegraCategorizacaoId.Nova());
        regra.Atualizar(contem, categoria, titular);
        return regra;
    }

    public static RegraCategorizacao Restaurar(RegraCategorizacaoId id, string contem, CategoriaId categoria, BemId? titular)
    {
        var regra = new RegraCategorizacao(id);
        regra.Atualizar(contem, categoria, titular);
        return regra;
    }

    public void Atualizar(string? contem, CategoriaId categoria, BemId? titular)
    {
        var texto = Validacao.ExigirTexto(contem, "texto da regra", TamanhoMaximoTexto);
        if (texto.Length < 3)
        {
            throw new ArgumentException("o texto da regra precisa ter pelo menos 3 letras (ex.: UBER, IFOOD, POSTO).");
        }

        Contem = texto;
        CategoriaId = categoria;
        TitularId = titular;
    }

    public bool Aplica(string descricaoNormalizada) => descricaoNormalizada.Contains(TextoNormalizado.De(Contem), StringComparison.Ordinal);
}

/// <summary>Maiúsculas, sem acentos, sem números e pontuação, espaços únicos: "Pag*Uber Trip 1234" → "PAG UBER TRIP".</summary>
public static class TextoNormalizado
{
    public static string De(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var semAcento = new string(texto.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        var letras = semAcento.ToUpperInvariant().Select(c => char.IsLetter(c) ? c : ' ');
        return string.Join(' ', new string(letras.ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
