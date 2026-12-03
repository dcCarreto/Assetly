using Assetly.Aplicacao.CasoDeUso;

namespace Assetly.Apresentacao.Visao;

/// <summary>Exclusões que podem ser desfeitas: o que a ação apagar (com o que for junto) fica guardado por
/// <see cref="ExclusoesRecentes.DiasRetencao"/> dias, e a tela principal mostra "Desfazer" logo em seguida.</summary>
internal static class ExclusaoApoio
{
    /// <summary>Definido pela tela principal: mostra o aviso "Excluído · Desfazer" do lote.</summary>
    internal static Action<string, Guid>? AoExcluir { get; set; }

    internal const string Aviso = "Dá para desfazer por 30 dias (Lixeira).";

    internal static void Excluir(ContextoAplicacao contexto, string descricao, Action excluir)
    {
        var exclusoes = contexto.ExclusoesRecentes();
        Guid lote;
        using (var exclusao = exclusoes.Iniciar(descricao, DateTimeOffset.Now))
        {
            lote = exclusao.Lote;
            excluir();
        }

        if (exclusoes.Listar().Any(e => e.Lote == lote))
        {
            AoExcluir?.Invoke(descricao, lote);
        }
    }

    internal static void Desfazer(ContextoAplicacao contexto, Guid lote)
    {
        contexto.ExclusoesRecentes().Desfazer(lote);
        contexto.NotificarAlteracao();
    }
}
