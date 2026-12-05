using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record PessoaLinha(BemId Id, string Nome, string Parentesco, string Idade, string ImpostoRenda, Bem Origem, DadosPessoa Dados);

/// <summary>Pessoas da família (Configurações): quem é responsável pelos bens e titular de contas e convênios. São cadastradas
/// como bens do tipo Pessoa, por isso o formulário, a ficha e a exclusão são os de <see cref="ModuloBens"/>.</summary>
internal sealed class PaginaPessoas : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly ModuloBens _bens;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<PessoaLinha> _filtro;

    public string Titulo => "Pessoas da família";
    public UIElement Conteudo { get; }

    internal PaginaPessoas(ContextoAplicacao contexto, ModuloBens bens)
    {
        _contexto = contexto;
        _bens = bens;
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Nome", nameof(PessoaLinha.Nome), Estrela(2), estiloBase: "CelulaDestaqueStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Parentesco", nameof(PessoaLinha.Parentesco), Estrela(1), estiloBase: "CelulaSecundariaStyle"));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Idade", nameof(PessoaLinha.Idade), new DataGridLength(100)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Imposto de Renda", nameof(PessoaLinha.ImpostoRenda), new DataGridLength(160), estiloBase: "CelulaSecundariaStyle"));
        TabelaApoio.ConfigurarLinhas<PessoaLinha>(_tabela, _ => "linha-ok", l => _bens.MenuContextoBem(l.Origem),
            aoAbrir: l => ExecutarComTratamento(() => _bens.AbrirFicha(l.Origem)));

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar por nome ou parentesco", "Nova pessoa", Nova);
        _filtro = new FiltroTabela<PessoaLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Parentesco}",
        [
            new("Todas", _ => true),
            new("Dependentes no IR", l => l.Dados.DependenteIr)
        ]) { TextoSemRegistros = "Nenhuma pessoa cadastrada. Cadastre quem é da família para indicar o responsável por cada bem, conta e convênio." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Pessoas da família", "Responsáveis pelos bens e titulares de contas e convênios. Clique numa pessoa para ver a ficha.", direita,
            _filtro.Barra, _tabela, null, null);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, Nova,
            () => _bens.AbrirDialogoBem(Selecionada().Origem), () => _bens.ExcluirBem(Selecionada().Origem));
    }

    private void Nova() => _bens.AbrirDialogoBem(null, TipoBem.Pessoa);

    private PessoaLinha Selecionada() => Selecionado<PessoaLinha>(_tabela, "Selecione uma pessoa.");

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var hoje = ContextoApoio.Hoje();
        var familia = _contexto.Familia();
        _filtro.AtualizarDados(_contexto.ListarBens().Executar().Where(b => b.Tipo == TipoBem.Pessoa).Select(pessoa =>
        {
            var dados = familia.Dados(pessoa.Id);
            return new PessoaLinha(pessoa.Id, pessoa.Nome.Valor, Formatador.TextoOuTraco(dados.Parentesco),
                dados.IdadeEm(hoje) is { } idade ? $"{idade} anos" : "—", dados.DependenteIr ? "Dependente" : "—", pessoa, dados);
        }).ToList());
    }
}
