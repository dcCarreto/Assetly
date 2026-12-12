using System.Globalization;
using System.Text;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>
/// A família: dados de cada pessoa (CPF, nascimento, parentesco, dependente no IR) e a agenda de saúde de cada uma —
/// consultas e exames marcados, vacinas e receitas com validade.
/// </summary>
public sealed class Familia(IRepositorioBem bens, IRepositorioPessoas pessoas, IRepositorioCompromissosSaude compromissos)
{
    /// <summary>Filho ou enteado é dependente até 21 anos (24 se faz faculdade ou escola técnica).</summary>
    public const int IdadeLimiteDependente = 21;
    public const int IdadeLimiteDependenteEstudante = 24;

    public DadosPessoa Dados(BemId pessoa) =>
        pessoas.Listar().FirstOrDefault(p => p.Pessoa == pessoa) ?? new DadosPessoa(pessoa, string.Empty, null, string.Empty, false);

    public IReadOnlyList<DadosPessoa> Todas() => pessoas.Listar();

    public void SalvarDados(DadosPessoa dados, DateOnly hoje)
    {
        var bem = bens.BuscarPorId(dados.Pessoa) ?? throw new Excecao.RecursoNaoEncontradoExcecao("pessoa não encontrada.");
        if (bem.Tipo != TipoBem.Pessoa)
        {
            throw new ArgumentException("dados de pessoa só valem para cadastros do tipo Pessoa.");
        }

        pessoas.Salvar(Validar(dados, hoje));
    }

    /// <summary>CPF, nascimento e parentesco conferidos e normalizados, sem gravar: o cadastro da pessoa valida antes de criar o bem.</summary>
    public static DadosPessoa Validar(DadosPessoa dados, DateOnly hoje)
    {
        var cpf = CpfCnpj.Normalizar(dados.Cpf, "CPF");
        if (cpf.Length is not (0 or 11))
        {
            throw new ArgumentException("informe um CPF (11 números).");
        }

        var nascimento = dados.Nascimento is { } n ? Validacao.ExigirDataNaoFutura(n, "data de nascimento", hoje) : (DateOnly?)null;
        return dados with { Cpf = cpf, Nascimento = nascimento, Parentesco = Validacao.TextoOpcional(dados.Parentesco, "parentesco", 60) };
    }

    public int DependentesNoIr() => pessoas.Listar().Count(p => p.DependenteIr);

    public IReadOnlyList<CompromissoSaude> Compromissos() => compromissos.Listar();

    public CompromissoSaude SalvarCompromisso(CompromissoSaude compromisso)
    {
        var pessoa = bens.BuscarPorId(compromisso.Pessoa) ?? throw new Excecao.RecursoNaoEncontradoExcecao("escolha a pessoa.");
        _ = pessoa;
        var salvo = compromisso with
        {
            Id = compromisso.Id == Guid.Empty ? Guid.NewGuid() : compromisso.Id,
            Descricao = Validacao.ExigirTexto(compromisso.Descricao, "descrição", 200),
            Local = Validacao.TextoOpcional(compromisso.Local, "local ou profissional", 160)
        };
        if (salvo.ValidoAte is { } validade && validade < salvo.Data)
        {
            throw new ArgumentException("a validade não pode ser antes da data.");
        }

        compromissos.Salvar(salvo);
        return salvo;
    }

    public void ExcluirCompromisso(Guid id) => compromissos.Excluir(id);

    /// <summary>Texto dos dependentes para o relatório do IR (com CPF, que a Receita exige de todo dependente).</summary>
    public string DependentesParaTexto(int ano)
    {
        var nomes = bens.Listar().ToDictionary(b => b.Id, b => b.Nome.Valor);
        var dependentes = pessoas.Listar().Where(p => p.DependenteIr && nomes.ContainsKey(p.Pessoa)).ToList();
        var texto = new StringBuilder();
        texto.AppendLine();
        texto.AppendLine("DEPENDENTES");
        texto.AppendLine(new string('-', 78));
        if (dependentes.Count == 0)
        {
            texto.AppendLine("Nenhuma pessoa marcada como dependente no IR (Bens › pessoa › Editar).");
            return texto.ToString();
        }

        var fim = new DateOnly(ano, 12, 31);
        foreach (var d in dependentes)
        {
            var idade = d.IdadeEm(fim) is { } i ? $"{i} anos em 31/12/{ano}" : "nascimento não informado";
            texto.AppendLine($"{nomes[d.Pessoa]} — {Formatador(d.Cpf)} · {Texto(d.Parentesco)} · {idade}");
        }

        texto.AppendLine($"Cada dependente reduz a base em R$ 2.275,08 no ano. Filhos contam até {IdadeLimiteDependente} anos ({IdadeLimiteDependenteEstudante} se estudam).");
        return texto.ToString();

        static string Formatador(string cpf) => cpf.Length == 11 ? CpfCnpj.Formatar(cpf) : "CPF NÃO INFORMADO";
        static string Texto(string t) => t.Length > 0 ? t : "parentesco não informado";
    }
}
