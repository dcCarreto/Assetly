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
    private readonly FaixaResumo _indicadores = new();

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
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Data", nameof(AgendaLinha.Data), new DataGridLength(96), nameof(AgendaLinha.DataOrdenacao)));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Quando", nameof(AgendaLinha.Quando), nameof(AgendaLinha.QuandoClasse), new DataGridLength(130)));
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("O quê", nameof(AgendaLinha.Titulo), Estrela(2), 180, estiloBase: "CelulaDestaqueStyle"));
        var detalhe = TabelaApoio.ColunaTexto("Detalhe", nameof(AgendaLinha.Detalhe), Estrela(1), 90, estiloBase: "CelulaSecundariaStyle");
        _tabela.Columns.Add(detalhe);
        _tabela.Columns.Add(TabelaApoio.ColunaTexto("Onde", nameof(AgendaLinha.Modulo), new DataGridLength(120), estiloBase: "CelulaSecundariaStyle"));
        TabelaApoio.ColunasOpcionais(_tabela, detalhe);
        TabelaApoio.ConfigurarLinhas<AgendaLinha>(_tabela, l => l.LinhaClasse, null, l => _irParaModulo(l.Modulo));

        var (direita, busca) = CabecalhoBuscaCriacao("Buscar na agenda", "Exportar para o calendário", ExportarIcs, comSinalMais: false);
        var sempre = BotaoSecundario("Manter sempre atualizado…", ConfigurarExportacaoAutomatica);
        sempre.ToolTip = "Regrava o .ics numa pasta sua a cada mudança — numa pasta da nuvem, o calendário do celular fica em dia.";
        InserirNoCabecalho(direita, 1, sempre);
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
            BarraResumoTabela(_resumoEsquerda, _resumoDireita), _indicadores);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, ExportarIcs, null, null);
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var eventos = _contexto.AgendaVencimentos().Eventos(hoje.AddDays(-DiasPassados), hoje.AddDays(DiasFuturos));
        var atrasados = eventos.Count(e => e.Pendente && e.Data < hoje);
        var semana = eventos.Count(e => e.Pendente && e.Data >= hoje && e.Data <= hoje.AddDays(7));
        Contador = semana;
        var mes = eventos.Count(e => e.Pendente && e.Data >= hoje && e.Data <= hoje.AddDays(30));
        var proximo = eventos.Where(e => e.Pendente && e.Data >= hoje).MinBy(e => e.Data);
        _indicadores.Mostrar(
            new Indicador("Atrasados", atrasados.ToString(), atrasados == 0 ? "nada atrasado" : "prazos que já passaram", atrasados > 0 ? "StatusPerigo" : null),
            new Indicador("Próximos 7 dias", semana.ToString(), semana == 0 ? "semana livre" : "inclui hoje", semana > 0 ? "StatusAviso" : null),
            new Indicador("Próximos 30 dias", mes.ToString(), "compromissos em aberto"),
            new Indicador("Próximo compromisso", proximo is null ? "—" : Formatador.Prazo(proximo.Data, hoje), proximo?.Titulo, Dica: proximo is null ? null : $"{Formatador.Data(proximo.Data)} · {proximo.Titulo}"));
        _resumoEsquerda.Text = $"{eventos.Count} itens entre {DiasPassados} dias atrás e {DiasFuturos} dias à frente";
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
    /// <summary>Pasta escolhida para o .ics ser regravado a cada mudança (opcional, só neste computador).</summary>
    private static string ArquivoConfiguracao(ContextoAplicacao contexto) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(contexto.Bloqueio.Arquivo))!, "agenda-ics.txt");

    internal static string? PastaAutomatica(ContextoAplicacao contexto) =>
        File.Exists(ArquivoConfiguracao(contexto)) && File.ReadAllText(ArquivoConfiguracao(contexto)).Trim() is { Length: > 0 } pasta ? pasta : null;

    /// <summary>Com a opção ligada, regrava "Assetly-agenda.ics" na pasta escolhida (os mesmos eventos são atualizados no
    /// calendário que assina o arquivo). Falhas (pasta fora do ar) não interrompem nada.</summary>
    internal static void ExportarAutomaticamente(ContextoAplicacao contexto)
    {
        if (PastaAutomatica(contexto) is not { } pasta || !Directory.Exists(pasta))
        {
            return;
        }

        try
        {
            var hoje = ContextoApoio.Hoje();
            var eventos = contexto.AgendaVencimentos().Eventos(hoje.AddDays(-DiasPassados), hoje.AddDays(DiasFuturos));
            var arquivo = Path.Combine(pasta, "Assetly-agenda.ics");
            var conteudo = AgendaVencimentos.ParaIcs(eventos, DateTimeOffset.Now);
            // Só regrava quando muda (fora a data de geração), para não acordar a nuvem a cada ciclo.
            string SemCarimbo(string texto) => string.Join("\r\n", texto.Split("\r\n").Where(l => !l.StartsWith("DTSTAMP", StringComparison.Ordinal)));
            if (!File.Exists(arquivo) || SemCarimbo(File.ReadAllText(arquivo)) != SemCarimbo(conteudo))
            {
                File.WriteAllText(arquivo, conteudo, new UTF8Encoding(false));
            }
        }
        catch (Exception excecao) when (excecao is IOException or UnauthorizedAccessException)
        {
            RegistroErros.Registrar("Não foi possível atualizar o .ics da agenda", excecao);
        }
    }

    private void ConfigurarExportacaoAutomatica()
    {
        var atual = PastaAutomatica(_contexto);
        if (atual is not null)
        {
            var escolha = MostrarEscolha("Calendário sempre atualizado", $"O arquivo Assetly-agenda.ics é regravado a cada mudança em:\n{atual}",
                "Trocar a pasta", "Desligar", "Fechar");
            if (escolha == 1)
            {
                File.Delete(ArquivoConfiguracao(_contexto));
                return;
            }

            if (escolha != 0)
            {
                return;
            }
        }

        var pasta = SelecionarPasta("Pasta para o calendário (uma pasta do OneDrive ou Google Drive permite abrir no celular)", atual);
        if (pasta is null)
        {
            return;
        }

        File.WriteAllText(ArquivoConfiguracao(_contexto), pasta);
        ExportarAutomaticamente(_contexto);
        MostrarInformacao("Calendário sempre atualizado", "Pronto: Assetly-agenda.ics fica sempre em dia nessa pasta. Importe-o uma vez no calendário " +
            "(ou assine o arquivo, se o seu calendário permitir); exportar de novo atualiza os mesmos eventos, sem duplicar.");
    }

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
