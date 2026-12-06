using Assetly.Aplicacao.CasoDeUso;

namespace Assetly.Apresentacao.Visao;

/// <summary>Exclusões que podem ser desfeitas: o que a ação apagar (com o que for junto) fica guardado por
/// <see cref="ExclusoesRecentes.DiasRetencao"/> dias, e a tela principal mostra "Desfazer" logo em seguida.</summary>
internal static class ExclusaoApoio
{
    /// <summary>Definido pela tela principal: mostra o aviso "… foi para a lixeira · Desfazer" com o que desfaz a exclusão.</summary>
    internal static Action<string, Action>? AoExcluir { get; set; }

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
            AoExcluir?.Invoke(descricao, () => Desfazer(contexto, lote));
        }
    }

    /// <summary>Exclui o bem (vai com o que é dele para a lixeira de bens) e oferece o Desfazer, que o devolve de lá.</summary>
    internal static void ExcluirBem(ContextoAplicacao contexto, Dominio.Bem.BemId id, string nome)
    {
        var antes = contexto.LixeiraBens().Listar().Select(i => i.Id).ToHashSet();
        contexto.ExcluirBem().Executar(id);
        if (contexto.LixeiraBens().Listar().FirstOrDefault(i => !antes.Contains(i.Id)) is { } item)
        {
            AoExcluir?.Invoke(nome, () =>
            {
                contexto.LixeiraBens().Restaurar(item.Id);
                contexto.NotificarAlteracao();
            });
        }
    }

    internal static void Desfazer(ContextoAplicacao contexto, Guid lote)
    {
        contexto.ExclusoesRecentes().Desfazer(lote);
        contexto.NotificarAlteracao();
    }
}
