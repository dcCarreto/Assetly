using System.Globalization;
using System.Text;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Manutencao;
using Assetly.Dominio.Saude;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>Uma data da agenda. <see cref="Chave"/> é estável (o mesmo evento exportado de novo atualiza o do calendário).
/// <see cref="Valor"/> fica fora do título: o .ics leva só títulos e datas.</summary>
public sealed record EventoAgenda(string Chave, DateOnly Data, string Titulo, string Detalhe, string Modulo, bool Pendente, decimal? Valor = null, string Moeda = "BRL");

/// <summary>Quanto um item em aberto da agenda aperta: já venceu, vence em até 7 dias, ainda neste mês ou mais adiante.</summary>
public enum UrgenciaAgenda
{
    Vencido,
    ProximosSeteDias,
    AteOFimDoMes,
    MaisAdiante
}

/// <summary>Os itens em aberto de uma faixa de urgência, por data.</summary>
public sealed record GrupoAgenda(UrgenciaAgenda Urgencia, IReadOnlyList<EventoAgenda> Eventos);

/// <summary>
/// Todas as datas que importam num lugar só: garantias, manutenções, documentos com validade, convênios, licenciamento,
/// seguro, revisão, contrato de aluguel, contas de bens e, se houver, contas a pagar e a receber, faturas e DARF. Pode ser
/// exportada para o calendário do celular (.ics). <see cref="EventoAgenda.Pendente"/>: ainda pede ação (aberto ou a vencer).
/// </summary>
public sealed class AgendaVencimentos(FonteDados dados)
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
    private readonly FonteDados _dados = dados ?? throw new ArgumentNullException(nameof(dados));

    /// <summary>Até quantos dias à frente a faixa "mais adiante" vai.</summary>
    public const int DiasMaisAdiante = 90;

    private delegate void Adicao(string chave, DateOnly? data, string titulo, string detalhe, string modulo, bool pendente = true, bool atrasavel = false,
        decimal? valor = null, string moeda = "BRL");

    /// <summary>A faixa de urgência de uma data em aberto; nula depois de <see cref="DiasMaisAdiante"/> dias.</summary>
    public static UrgenciaAgenda? Urgencia(DateOnly data, DateOnly hoje) =>
        data < hoje ? UrgenciaAgenda.Vencido
        : data <= hoje.AddDays(7) ? UrgenciaAgenda.ProximosSeteDias
        : data.Year == hoje.Year && data.Month == hoje.Month ? UrgenciaAgenda.AteOFimDoMes
        : data <= hoje.AddDays(DiasMaisAdiante) ? UrgenciaAgenda.MaisAdiante
        : null;

    /// <summary>Só o que ainda pede ação, nas faixas Vencidos, Próximos 7 dias, Até o fim do mês e Mais adiante (vazias ficam de fora).</summary>
    public static IReadOnlyList<GrupoAgenda> Agrupar(IEnumerable<EventoAgenda> eventos, DateOnly hoje) =>
        eventos.Where(e => e.Pendente)
            .Select(e => (Evento: e, Urgencia: Urgencia(e.Data, hoje)))
            .Where(x => x.Urgencia is not null)
            .GroupBy(x => x.Urgencia!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new GrupoAgenda(g.Key, g.Select(x => x.Evento).OrderBy(e => e.Data).ThenBy(e => e.Titulo, StringComparer.CurrentCulture).ToList()))
            .ToList();

    /// <summary>Eventos de <paramref name="de"/> a <paramref name="ate"/>; os em aberto de antes de <paramref name="de"/> (atrasados) também entram.</summary>
    public IReadOnlyList<EventoAgenda> Eventos(DateOnly de, DateOnly ate)
    {
        var bens = _dados.Bens.Listar();
        var emUso = bens.Where(b => b.Status is StatusBem.Ativo or StatusBem.EmManutencao).Select(b => b.Id).ToHashSet();
        var nomes = bens.ToDictionary(b => b.Id, b => b.Nome.Valor);
        string Nome(BemId id) => nomes.GetValueOrDefault(id, "—");
        var eventos = new List<EventoAgenda>();
        void Adicionar(string chave, DateOnly? data, string titulo, string detalhe, string modulo, bool pendente = true, bool atrasavel = false,
            decimal? valor = null, string moeda = "BRL")
        {
            if (data is { } d && ((d >= de && d <= ate) || (atrasavel && pendente && d < de)))
            {
                eventos.Add(new EventoAgenda(chave, d, titulo, detalhe, modulo, pendente, valor, moeda));
            }
        }

        foreach (var g in _dados.Garantias.Listar().Where(g => emUso.Contains(g.BemId)))
        {
            Adicionar($"garantia-{g.Id.Valor}", g.Periodo.TerminaEm, $"Fim da garantia: {Nome(g.BemId)}", g.Fornecedor, "Garantias");
        }

        foreach (var m in _dados.Manutencoes.Listar().Where(m => emUso.Contains(m.BemId) && m.Status == StatusManutencao.Agendada))
        {
            Adicionar($"manutencao-{m.Id.Valor}", m.AgendadaPara, $"Manutenção: {m.Descricao}", Nome(m.BemId), "Manutenções", atrasavel: true);
        }

        foreach (var d in _dados.Documentos.Listar().Where(d => d.ValidoAte is not null && d.Status != StatusDocumento.Arquivado))
        {
            Adicionar($"documento-{d.Id.Valor}", d.ValidoAte, $"Vence: {d.Nome.Valor}", Nome(d.BemId), "Documentos", atrasavel: true);
        }

        foreach (var c in _dados.CompromissosSaude?.Listar() ?? [])
        {
            var titulo = c.Tipo switch
            {
                Repositorio.TipoCompromissoSaude.Vacina => $"Vacina: {c.Descricao}",
                Repositorio.TipoCompromissoSaude.Receita => $"Receita: {c.Descricao}",
                Repositorio.TipoCompromissoSaude.Exame => $"Exame: {c.Descricao}",
                Repositorio.TipoCompromissoSaude.Retorno => $"Retorno: {c.Descricao}",
                _ => $"Consulta: {c.Descricao}"
            };
            Adicionar($"saude-{c.Id}", c.Data, titulo, $"{Nome(c.Pessoa)}{(c.Local.Length > 0 ? $" · {c.Local}" : string.Empty)}", "Saúde da família", !c.Concluido,
                atrasavel: true);
            if (c.ValidoAte is { } validade && !c.Concluido)
            {
                Adicionar($"saude-validade-{c.Id}", validade, $"Vence: {c.Descricao}", Nome(c.Pessoa), "Saúde da família");
            }
        }

        // Dependente no IR: aviso no ano em que completa 21 anos (limite, salvo se estuda).
        foreach (var p in _dados.Pessoas?.Listar().Where(p => p.DependenteIr && p.Nascimento is not null) ?? [])
        {
            Adicionar($"dependente-{p.Pessoa.Valor}", p.Nascimento!.Value.AddYears(Familia.IdadeLimiteDependente), $"{Nome(p.Pessoa)} faz {Familia.IdadeLimiteDependente} anos",
                "limite de dependente no IR (até 24 se estuda)", "Saúde da família");
        }

        foreach (var s in _dados.Convenios.Listar().Where(s => s.StatusEm(de) != StatusSaude.Cancelada))
        {
            Adicionar($"convenio-{s.Id.Valor}", s.Periodo.TerminaEm, $"Fim do convênio {s.Fornecedor}", Nome(s.BemId), "Convênios");
        }

        foreach (var v in _dados.Veiculos.Listar().Where(v => emUso.Contains(v.BemId)))
        {
            Adicionar($"licenciamento-{v.BemId.Valor}", v.VencimentoLicenciamento, $"Licenciamento: {Nome(v.BemId)}", v.PlacaFormatada, "Veículos", atrasavel: true);
            Adicionar($"seguro-veiculo-{v.BemId.Valor}", v.VencimentoSeguro, $"Seguro do veículo: {Nome(v.BemId)}", v.Seguradora, "Veículos", atrasavel: true);
            Adicionar($"revisao-{v.BemId.Valor}", v.ProximaRevisaoEm, $"Revisão: {Nome(v.BemId)}", v.PlacaFormatada, "Veículos", atrasavel: true);
        }

        foreach (var i in _dados.Imoveis.Listar().Where(i => emUso.Contains(i.BemId)))
        {
            Adicionar($"seguro-imovel-{i.BemId.Valor}", i.VencimentoSeguro, $"Seguro do imóvel: {Nome(i.BemId)}", i.Seguradora, "Imóveis", atrasavel: true);
            Adicionar($"contrato-{i.BemId.Valor}", i.FimContratoAluguel, $"Fim do contrato de aluguel: {Nome(i.BemId)}", i.Inquilino, "Imóveis");
            if (_dados.Contratos?.Listar().FirstOrDefault(c => c.Imovel == i.BemId && c.Indice != Repositorio.IndiceReajuste.Nenhum) is { } contrato)
            {
                Adicionar($"reajuste-{i.BemId.Valor}-{contrato.ProximoReajuste:yyyyMM}", contrato.ProximoReajuste, $"Reajuste do aluguel: {Nome(i.BemId)}",
                    $"pelo {(contrato.Indice == Repositorio.IndiceReajuste.Ipca ? "IPCA" : "IGP-M")} — Imóveis › Contrato e reajuste", "Imóveis", atrasavel: true);
            }
        }

        var veiculos = _dados.Veiculos.Listar().Select(v => v.BemId).ToHashSet();
        foreach (var d in _dados.Despesas.Listar())
        {
            Adicionar($"despesa-{d.Id.Valor}", d.Vencimento, d.Descricao, Nome(d.BemId),
                veiculos.Contains(d.BemId) ? "Veículos" : "Imóveis", d.PagaEm is null, atrasavel: true, d.Valor.Valor, d.Valor.CodigoMoeda);
        }

        if (_dados.Financeiro is { } financeiro)
        {
            AdicionarFinanceiro(financeiro, de, Adicionar);
        }

        return eventos.OrderBy(e => e.Data).ThenBy(e => e.Titulo, StringComparer.CurrentCulture).ToList();
    }

    private static void AdicionarFinanceiro(DadosFinanceiros financeiro, DateOnly de, Adicao adicionar)
    {
        var fonte = financeiro.Fonte;
        var movimentos = new LivroCaixa(fonte).Movimentos();
        var contas = fonte.Contas.Listar().ToDictionary(c => c.Id, c => c.Nome);
        foreach (var m in movimentos.Where(m => m.Origem == OrigemMovimento.Lancamento && m.Tipo != TipoLancamento.Transferencia))
        {
            var conta = m.Conta is { } c ? contas.GetValueOrDefault(c, string.Empty) : string.Empty;
            adicionar($"lancamento-{m.Id}", m.Data, m.Tipo == TipoLancamento.Receita ? $"Receber: {m.Descricao}" : m.Descricao, conta,
                "Finanças", m.PagoEm is null, true, m.Valor, m.Moeda);
        }

        foreach (var cartao in fonte.Contas.Listar().Where(c => c.EhCartao && !c.Arquivada))
        {
            foreach (var fatura in LivroCaixa.Faturas(cartao, movimentos, de).Where(f => f.Total > 0))
            {
                adicionar($"fatura-{cartao.Id.Valor}-{fatura.Vencimento:yyyyMMdd}", fatura.Vencimento, $"Fatura {cartao.Nome}",
                    "cartão de crédito", "Finanças", fatura.Restante > 0, true, fatura.Total, cartao.Moeda);
            }
        }

        var vendas = fonte.Ativos.Listar().Select(a => Carteira.Posicao(a, fonte.Operacoes.Listar(), _ => [], DateOnly.MaxValue)).SelectMany(p => p.Vendas).ToList();
        if (vendas.Count > 0)
        {
            foreach (var mes in new[] { de.Year - 1, de.Year }.SelectMany(ano => ImpostoRenda.Apurar(vendas, ano)).Where(m => m.Darf6015 + m.Darf4600 > 0))
            {
                adicionar($"darf-{mes.Mes:yyyyMM}", mes.Vencimento, $"DARF de {mes.Mes.ToString("MM/yyyy", Cultura)}",
                    "imposto sobre investimentos", "Investimentos", true, false, mes.Darf6015 + mes.Darf4600);
            }
        }
    }

    /// <summary>Arquivo de calendário (iCalendar, RFC 5545) com eventos de dia inteiro e lembrete na véspera, para importar no
    /// Google Agenda, Outlook ou no celular. Os em aberto viram eventos; os já pagos ficam de fora.</summary>
    public static string ParaIcs(IEnumerable<EventoAgenda> eventos, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        var texto = new StringBuilder();
        void Linha(string conteudo) => texto.Append(Dobrar(conteudo)).Append("\r\n");
        Linha("BEGIN:VCALENDAR");
        Linha("VERSION:2.0");
        Linha("PRODID:-//Assetly//Agenda//PT-BR");
        Linha("CALSCALE:GREGORIAN");
        Linha("X-WR-CALNAME:Assetly");
        foreach (var e in eventos.Where(e => e.Pendente))
        {
            Linha("BEGIN:VEVENT");
            Linha($"UID:{e.Chave}@assetly");
            Linha($"DTSTAMP:{agora.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}");
            Linha($"DTSTART;VALUE=DATE:{e.Data:yyyyMMdd}");
            Linha($"DTEND;VALUE=DATE:{e.Data.AddDays(1):yyyyMMdd}");
            Linha($"SUMMARY:{Escapar(e.Titulo)}");
            Linha($"DESCRIPTION:{Escapar($"{e.Detalhe} · {e.Modulo} (Assetly)")}");
            Linha("BEGIN:VALARM");
            Linha("ACTION:DISPLAY");
            Linha($"DESCRIPTION:{Escapar(e.Titulo)}");
            Linha("TRIGGER:-P1D");
            Linha("END:VALARM");
            Linha("END:VEVENT");
        }

        Linha("END:VCALENDAR");
        return texto.ToString();
    }

    private static string Escapar(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Linhas do iCalendar têm no máximo 75 bytes; as maiores continuam na seguinte começando com espaço.</summary>
    private static string Dobrar(string linha)
    {
        var bytes = Encoding.UTF8.GetByteCount(linha);
        if (bytes <= 75)
        {
            return linha;
        }

        var saida = new StringBuilder();
        var atual = new StringBuilder();
        var limite = 75;
        foreach (var caractere in linha)
        {
            if (Encoding.UTF8.GetByteCount(atual.ToString() + caractere) > limite)
            {
                saida.Append(atual).Append("\r\n ");
                atual.Clear();
                limite = 74;
            }

            atual.Append(caractere);
        }

        return saida.Append(atual).ToString();
    }
}
