using System.Security.Cryptography;
using System.Text;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Dominio.Financeiro;

public enum TipoCategoria
{
    Despesa,
    Receita
}

/// <summary>Categoria de receita ou despesa, com subcategorias (um nível: "Transporte › Combustível"). As do sistema
/// (<see cref="CategoriasPadrao"/>) podem ser renomeadas ou ocultadas, não excluídas; as do usuário, livremente.</summary>
public sealed class Categoria
{
    public const int TamanhoMaximoNome = 60;

    public CategoriaId Id { get; }
    public string Nome { get; private set; } = string.Empty;
    public TipoCategoria Tipo { get; private set; }
    public CategoriaId? PaiId { get; private set; }
    public bool Sistema { get; private set; }
    public bool Oculta { get; private set; }

    private Categoria(CategoriaId id) => Id = id;

    public static Categoria Criar(string? nome, TipoCategoria tipo, CategoriaId? pai)
    {
        var categoria = new Categoria(CategoriaId.Nova());
        categoria.Renomear(nome);
        categoria.Tipo = tipo;
        categoria.PaiId = pai;
        return categoria;
    }

    public static Categoria Restaurar(CategoriaId id, string nome, TipoCategoria tipo, CategoriaId? pai, bool sistema, bool oculta)
    {
        var categoria = new Categoria(id) { Tipo = tipo, PaiId = pai, Sistema = sistema, Oculta = oculta };
        categoria.Renomear(nome);
        return categoria;
    }

    public void Renomear(string? nome) => Nome = Validacao.ExigirTexto(nome, "nome da categoria", TamanhoMaximoNome);

    public void Ocultar() => Oculta = true;

    public void Mostrar() => Oculta = false;
}

/// <summary>
/// Categorias que todo Assetly tem, com o mesmo identificador em qualquer computador (derivado da chave) — a sincronização
/// e a exportação não as duplicam, e as contas de bens, abastecimentos e gastos de saúde são classificados nelas.
/// </summary>
public static class CategoriasPadrao
{
    public sealed record Definicao(string Chave, string Nome, TipoCategoria Tipo, string? ChavePai);

    public static CategoriaId Id(string chave) =>
        new(new Guid(MD5.HashData(Encoding.UTF8.GetBytes("assetly-categoria:" + chave))));

    // Chaves usadas para classificar o que vem dos outros módulos.
    public const string Moradia = "moradia", Aluguel = "moradia/aluguel", Condominio = "moradia/condominio", Iptu = "moradia/iptu",
        Energia = "moradia/energia", Agua = "moradia/agua", Gas = "moradia/gas", Internet = "moradia/internet",
        ManutencaoCasa = "moradia/manutencao", SeguroResidencial = "moradia/seguro", Reforma = "moradia/reforma",
        AdministracaoImovel = "moradia/administracao-aluguel";
    public const string Escola = "educacao/escola", Previdencia = "previdencia", PrevidenciaPgbl = "previdencia/pgbl", PrevidenciaVgbl = "previdencia/vgbl",
        PrevidenciaOficial = "previdencia/inss", Pensao = "pessoal/pensao", Doacoes = "doacoes";
    public const string Transporte = "transporte", Combustivel = "transporte/combustivel", Ipva = "transporte/ipva",
        Licenciamento = "transporte/licenciamento", SeguroVeiculo = "transporte/seguro", ManutencaoVeiculo = "transporte/manutencao",
        Multas = "transporte/multas", Pedagio = "transporte/pedagio", Estacionamento = "transporte/estacionamento",
        Lavagem = "transporte/lavagem", TransportePublico = "transporte/publico";
    public const string Saude = "saude", PlanoSaude = "saude/plano", Consultas = "saude/consultas", Exames = "saude/exames",
        Procedimentos = "saude/procedimentos", Farmacia = "saude/farmacia";
    public const string Financiamentos = "financiamentos", Parcelas = "financiamentos/parcelas", Juros = "financiamentos/juros";
    public const string Impostos = "impostos", ImpostoRenda = "impostos/ir", Darf = "impostos/darf", TaxasBancarias = "impostos/taxas",
        Iof = "impostos/iof", CustosInvestimento = "impostos/custos-investimento";
    public const string ManutencaoBens = "compras/manutencao-bens", Outros = "outros";
    public const string Salario = "receita/salario", AluguelRecebido = "receita/aluguel", Rendimentos = "receita/rendimentos",
        Dividendos = "receita/dividendos", VendaBens = "receita/venda-bens", Reembolsos = "receita/reembolsos", OutrasReceitas = "receita/outras";

    public static IReadOnlyList<Definicao> Todas { get; } =
    [
        new(Moradia, "Moradia", TipoCategoria.Despesa, null),
        new(Aluguel, "Aluguel", TipoCategoria.Despesa, Moradia),
        new(Condominio, "Condomínio", TipoCategoria.Despesa, Moradia),
        new(Iptu, "IPTU", TipoCategoria.Despesa, Moradia),
        new(Energia, "Energia", TipoCategoria.Despesa, Moradia),
        new(Agua, "Água", TipoCategoria.Despesa, Moradia),
        new(Gas, "Gás", TipoCategoria.Despesa, Moradia),
        new(Internet, "Internet, TV e telefone", TipoCategoria.Despesa, Moradia),
        new(ManutencaoCasa, "Manutenção da casa", TipoCategoria.Despesa, Moradia),
        new(SeguroResidencial, "Seguro residencial", TipoCategoria.Despesa, Moradia),
        new(Reforma, "Reforma", TipoCategoria.Despesa, Moradia),
        new(AdministracaoImovel, "Administração do imóvel alugado", TipoCategoria.Despesa, Moradia),

        new("alimentacao", "Alimentação", TipoCategoria.Despesa, null),
        new("alimentacao/mercado", "Supermercado", TipoCategoria.Despesa, "alimentacao"),
        new("alimentacao/restaurantes", "Restaurantes e lanches", TipoCategoria.Despesa, "alimentacao"),
        new("alimentacao/delivery", "Delivery", TipoCategoria.Despesa, "alimentacao"),

        new(Transporte, "Transporte", TipoCategoria.Despesa, null),
        new(Combustivel, "Combustível", TipoCategoria.Despesa, Transporte),
        new(Ipva, "IPVA", TipoCategoria.Despesa, Transporte),
        new(Licenciamento, "Licenciamento", TipoCategoria.Despesa, Transporte),
        new(SeguroVeiculo, "Seguro do veículo", TipoCategoria.Despesa, Transporte),
        new(ManutencaoVeiculo, "Manutenção do veículo", TipoCategoria.Despesa, Transporte),
        new(Multas, "Multas", TipoCategoria.Despesa, Transporte),
        new(Pedagio, "Pedágio", TipoCategoria.Despesa, Transporte),
        new(Estacionamento, "Estacionamento", TipoCategoria.Despesa, Transporte),
        new(Lavagem, "Lavagem", TipoCategoria.Despesa, Transporte),
        new(TransportePublico, "Transporte público e aplicativos", TipoCategoria.Despesa, Transporte),

        new(Saude, "Saúde", TipoCategoria.Despesa, null),
        new(PlanoSaude, "Plano de saúde", TipoCategoria.Despesa, Saude),
        new(Consultas, "Consultas", TipoCategoria.Despesa, Saude),
        new(Exames, "Exames", TipoCategoria.Despesa, Saude),
        new(Procedimentos, "Procedimentos", TipoCategoria.Despesa, Saude),
        new(Farmacia, "Farmácia", TipoCategoria.Despesa, Saude),

        new("educacao", "Educação", TipoCategoria.Despesa, null),
        new("educacao/escola", "Escola e faculdade", TipoCategoria.Despesa, "educacao"),
        new("educacao/cursos", "Cursos e livros", TipoCategoria.Despesa, "educacao"),

        new("lazer", "Lazer", TipoCategoria.Despesa, null),
        new("lazer/viagens", "Viagens", TipoCategoria.Despesa, "lazer"),
        new("lazer/assinaturas", "Streaming e assinaturas", TipoCategoria.Despesa, "lazer"),
        new("lazer/passeios", "Passeios e eventos", TipoCategoria.Despesa, "lazer"),

        new("compras", "Compras", TipoCategoria.Despesa, null),
        new("compras/roupas", "Roupas e calçados", TipoCategoria.Despesa, "compras"),
        new("compras/eletronicos", "Eletrônicos", TipoCategoria.Despesa, "compras"),
        new("compras/casa", "Casa e decoração", TipoCategoria.Despesa, "compras"),
        new(ManutencaoBens, "Manutenção de bens", TipoCategoria.Despesa, "compras"),

        new("pessoal", "Cuidados pessoais", TipoCategoria.Despesa, null),
        new(Pensao, "Pensão alimentícia (judicial)", TipoCategoria.Despesa, "pessoal"),
        new(Previdencia, "Previdência", TipoCategoria.Despesa, null),
        new(PrevidenciaPgbl, "Previdência privada PGBL", TipoCategoria.Despesa, Previdencia),
        new(PrevidenciaVgbl, "Previdência privada VGBL", TipoCategoria.Despesa, Previdencia),
        new(PrevidenciaOficial, "INSS (previdência oficial)", TipoCategoria.Despesa, Previdencia),
        new(Doacoes, "Doações incentivadas", TipoCategoria.Despesa, null),
        new("pets", "Pets", TipoCategoria.Despesa, null),

        new(Impostos, "Impostos e taxas", TipoCategoria.Despesa, null),
        new(ImpostoRenda, "Imposto de Renda", TipoCategoria.Despesa, Impostos),
        new(Darf, "DARF de investimentos", TipoCategoria.Despesa, Impostos),
        new(TaxasBancarias, "Tarifas bancárias", TipoCategoria.Despesa, Impostos),
        new(Iof, "IOF", TipoCategoria.Despesa, Impostos),
        new(CustosInvestimento, "Custos de investimentos", TipoCategoria.Despesa, Impostos),

        new(Financiamentos, "Financiamentos e empréstimos", TipoCategoria.Despesa, null),
        new(Parcelas, "Parcelas", TipoCategoria.Despesa, Financiamentos),
        new(Juros, "Juros e encargos", TipoCategoria.Despesa, Financiamentos),

        new(Outros, "Outras despesas", TipoCategoria.Despesa, null),

        new("receita", "Receitas", TipoCategoria.Receita, null),
        new(Salario, "Salário", TipoCategoria.Receita, "receita"),
        new("receita/13-ferias", "13º e férias", TipoCategoria.Receita, "receita"),
        new("receita/autonomo", "Pró-labore e trabalho autônomo", TipoCategoria.Receita, "receita"),
        new(AluguelRecebido, "Aluguel recebido", TipoCategoria.Receita, "receita"),
        new(Rendimentos, "Rendimentos de investimentos", TipoCategoria.Receita, "receita"),
        new(Dividendos, "Dividendos e JCP", TipoCategoria.Receita, "receita"),
        new(VendaBens, "Venda de bens", TipoCategoria.Receita, "receita"),
        new(Reembolsos, "Reembolsos", TipoCategoria.Receita, "receita"),
        new(OutrasReceitas, "Outras receitas", TipoCategoria.Receita, "receita")
    ];

    public static Categoria Criar(Definicao definicao) =>
        Categoria.Restaurar(Id(definicao.Chave), definicao.Nome, definicao.Tipo, definicao.ChavePai is null ? null : Id(definicao.ChavePai), sistema: true, oculta: false);
}
