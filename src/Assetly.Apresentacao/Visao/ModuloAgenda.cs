using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.CasoDeUso;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record AgendaLinha(string Chave, string Data, string Quando, string QuandoClasse, string Titulo, string Detalhe, string Modulo, string LinhaClasse,
    EventoAgenda Origem)
{
    public DateOnly DataOrdenacao => Origem.Data;
}

/// <summary>Agenda: todas as datas (garantias, documentos, manutenções, contas, faturas, licenciamento, seguro...) num lugar só,
/// com exportação para o calendário do celular. Duplo clique leva ao módulo do item.</summary>
internal sealed class ModuloAgenda : IModulo
{
    internal const string TituloModulo = "Agenda";
    private const int DiasPassados = 365;
    private const int DiasFuturos = 365;

    private readonly ContextoAplicacao _contexto;
    private readonly Action<string> _irParaModulo;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<AgendaLinha> _filtro;
    private readonly TextBlock _resumoEsquerda = new();
    private readonly TextBlock _resumoDireita = new();

    public string Titulo => TituloModulo;
    public string Descricao => "Vencimentos por data";
    public bool ComContador => true;
    public UIElement Conteudo { get; }
    public int Contador { get; private set; }

    internal ModuloAgenda(ContextoAplicacao contexto, Action<string> irParaModulo)
    {
        _contexto = contexto;
        _irParaModulo = irParaModulo;
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaTextoMono("Data", nameof(AgendaLinha.Data), new DataGridLength(96), nameof(AgendaLinha.DataOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Quando", nameof(AgendaLinha.Quando), nameof(AgendaLinha.QuandoClasse), new DataGridLength(130)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("O quê", nameof(AgendaLinha.Titulo), Estrela(2), 180, estiloBase: "CelulaDestaqueStyle"));
        var detalhe = TabelaApoio.ColunaTexto("Detalhe", nameof(AgendaLinha.Detalhe), Estrela(1), 90, estiloBase: "CelulaSecundariaStyle");
        _tabela.Columns.Add(detalhe);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Onde", nameof(AgendaLinha.Modulo), new DataGridLength(120), estiloBase: "CelulaSecundariaStyle"));
        TabelaApoio.ColunasOpcionais(_tabela, detalhe);
        TabelaApoio.ConfigurarLinhas<AgendaLinha>(_tabela, l => l.LinhaClasse, null, l => _irParaModulo(l.Modulo));

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar na agenda", "Exportar para o calendário", ExportarIcs);
        busca.Width = 170;
        _filtro = new FiltroTabela<AgendaLinha>(_tabela, l => l.Chave, l => $"{l.Titulo} {l.Detalhe} {l.Modulo}",
        [
            new("Próximos 30 dias", l => l.Origem.Pendente && l.Origem.Data >= Hoje() && l.Origem.Data <= Hoje().AddDays(30)),
            new("Atrasados", l => l.Origem.Pendente && l.Origem.Data < Hoje()),
            new("Este mês", l => l.Origem.Data.Year == Hoje().Year && l.Origem.Data.Month == Hoje().Month),
            new("Próximos 90 dias", l => l.Origem.Pendente && l.Origem.Data >= Hoje() && l.Origem.Data <= Hoje().AddDays(90)),
            new("Tudo", _ => true)
        ]) { TextoSemRegistros = "Nada na agenda. Garantias, documentos com validade, manutenções, contas, licenciamento, seguros e faturas aparecem aqui pela data." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Vencimentos e compromissos de todos os módulos, por data.", direita, _filtro.Barra, _tabela,
            BarraContextual(_tabela, [("Ir para o módulo", () => _irParaModulo(Selecionado<AgendaLinha>(_tabela, "Selecione um item.").Modulo))], []),
            BarraResumoTabela(_resumoEsquerda, _resumoDireita));
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, ExportarIcs, null, null);
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var eventos = _contexto.AgendaVencimentos().Eventos(hoje.AddDays(-DiasPassados), hoje.AddDays(DiasFuturos));
        var atrasados = eventos.Count(e => e.Pendente && e.Data < hoje);
        var semana = eventos.Count(e => e.Pendente && e.Data >= hoje && e.Data <= hoje.AddDays(7));
        Contador = semana;
        _resumoEsquerda.Text = $"{atrasados} atrasado(s) · {semana} nos próximos 7 dias";
        _resumoDireita.Text = "Duplo clique leva ao módulo do item";
        _filtro.AtualizarDados(eventos.Select(e =>
        {
            var dias = e.Data.DayNumber - hoje.DayNumber;
            var (quando, classe, linha) = !e.Pendente ? ("Feito", "etiqueta-paga", "linha-neutra")
                : dias == -1 ? ("Venceu ontem", "etiqueta-atrasada", "linha-perigo")
                : dias < 0 ? ($"Atrasado {-dias} dias", "etiqueta-atrasada", "linha-perigo")
                : dias == 0 ? ("Hoje", "etiqueta-a-vencer", "linha-aviso")
                : dias == 1 ? ("Amanhã", "etiqueta-a-vencer", "linha-aviso")
                : dias <= 7 ? ($"Em {dias} dias", "etiqueta-a-vencer", "linha-aviso")
                : ($"Em {dias} dias", "etiqueta-informativo", "linha-informativa");
            return new AgendaLinha(e.Chave, Formatador.Data(e.Data), quando, classe, e.Titulo, Formatador.TextoOuTraco(e.Detalhe), e.Modulo, linha, e);
        }).ToList());
    }

    /// <summary>Salva um .ics com o que está em aberto daqui a um ano (lembrete na véspera), para importar no calendário.</summary>
    private void ExportarIcs()
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar a agenda para o calendário",
            FileName = $"assetly-agenda-{Hoje():yyyy-MM-dd}.ics",
            Filter = "Calendário (*.ics)|*.ics"
        };
        if (dialogo.ShowDialog(Application.Current.MainWindow) != true)
        {
            return;
        }

        var eventos = _contexto.AgendaVencimentos().Eventos(Hoje(), Hoje().AddDays(DiasFuturos));
        File.WriteAllText(dialogo.FileName, AgendaVencimentos.ParaIcs(eventos, DateTimeOffset.Now), new UTF8Encoding(false));
        MostrarInformacao("Agenda exportada", $"{eventos.Count(e => e.Pendente)} compromisso(s) com lembrete na véspera em:\n{dialogo.FileName}\n\n"
            + "Importe o arquivo no Google Agenda, no Outlook ou abra-o no celular. Exportar de novo atualiza os mesmos eventos.");
    }
}
