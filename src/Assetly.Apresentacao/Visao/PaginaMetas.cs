using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

internal sealed record MetaLinha(
    MetaId Id, string Nome, string Alvo, string Atual, string Percentual, string Prazo, string PorMes, string Conta, string Status, string StatusClasse,
    string LinhaClasse, ProgressoMeta Origem)
{
    public string Detalhe => DetalheLinha.Juntar(PorMes == "—" ? null : $"guardar {PorMes} por mês", Conta);
    public string ProgressoValor => $"{Atual} de {Alvo}";
    public System.Windows.GridLength ProgressoCheio => new((double)Origem.Percentual, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength ProgressoResto => new(1 - (double)Origem.Percentual, System.Windows.GridUnitType.Star);
    // Meta é progresso bom: teal enquanto junta, verde ao atingir (vencido e âmbar ficam para o que estoura, no Orçamento).
    public System.Windows.Media.Brush ProgressoCor => CartaoApoio.Pincel(Origem.Percentual >= 1 ? "StatusEmDia" : "Teal");
    public decimal AlvoOrdenacao => Origem.Meta.ValorAlvo;
    public decimal AtualOrdenacao => Origem.Atual;
    public decimal PercentualOrdenacao => Origem.Percentual;
    public DateOnly? PrazoOrdenacao => Origem.Meta.Prazo;
}

/// <summary>Metas de dinheiro guardado: quanto já tem (o saldo da conta ligada, ou o informado), quanto falta e quanto guardar por mês.</summary>
internal sealed class PaginaMetas : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<MetaLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Metas";
    public UIElement Conteudo { get; }

    internal PaginaMetas(ContextoAplicacao contexto)
    {
        _contexto = contexto;
        ConfigurarTabela();
        var (direita, busca) = CabecalhoBuscaCriacao("Buscar meta", "Nova meta", () => AbrirFormulario(null));
        _filtro = new FiltroTabela<MetaLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Conta}",
        [
            new("Em andamento", l => !l.Origem.Atingida),
            new("Atingidas", l => l.Origem.Atingida),
            new("Todas", _ => true)
        ]) { TextoSemRegistros = "Nenhuma meta. Crie uma (reserva de emergência, viagem, entrada do apartamento) e, se quiser, ligue a uma conta: o saldo dela vira o progresso." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela(Titulo, "Objetivos de dinheiro guardado. Clique numa meta para ver quanto guardar por mês.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirFormulario(null), () => AbrirFormulario(Selecionada().Origem.Meta), () => Excluir(Selecionada()));
    }

    public void Atualizar()
    {
        var hoje = Hoje();
        var progresso = _contexto.PlanejamentoFinanceiro().Metas(hoje);
        var contas = _contexto.RepositorioContaFinanceira.Listar().ToDictionary(c => c.Id, c => c.Nome);
        var moeda = ApoioFichas.MoedaPadrao;
        var andamento = progresso.Where(p => !p.Atingida).ToList();
        var guardado = andamento.Sum(p => p.Atual);
        var alvo = andamento.Sum(p => p.Meta.ValorAlvo);
        var atrasadas = andamento.Count(p => p.PrazoVencido);
        _indicadores.Mostrar(
            new Indicador("Em andamento", andamento.Count.ToString(), atrasadas == 0 ? "todas no prazo" : $"{atrasadas} com prazo vencido", atrasadas > 0 ? "StatusAviso" : null),
            new Indicador("Guardado", Formatador.Valor(guardado, moeda), alvo > 0 ? $"{guardado / alvo:P0} de {Formatador.Valor(alvo, moeda)}" : "sem metas em andamento"),
            new Indicador("Guardar por mês", Formatador.Valor(andamento.Sum(p => p.PorMes ?? 0), moeda), "para chegar no prazo"),
            new Indicador("Atingidas", progresso.Count(p => p.Atingida).ToString(), "metas concluídas"));
        var cultura = CultureInfo.GetCultureInfo("pt-BR");

        _filtro.AtualizarDados(progresso.Select(p =>
        {
            var (status, classe, linha) = p.Atingida ? ("Atingida", "etiqueta-concluida", "linha-ok")
                : p.PrazoVencido ? ("Prazo vencido", "etiqueta-vencida", "linha-perigo")
                : ("Em andamento", "etiqueta-informativo", "linha-informativa");
            return new MetaLinha(p.Meta.Id, p.Meta.Nome, Formatador.Valor(p.Meta.ValorAlvo, moeda), Formatador.Valor(p.Atual, moeda),
                p.Percentual.ToString("P0", cultura), Formatador.Data(p.Meta.Prazo), p.PorMes is { } porMes ? Formatador.Valor(porMes, moeda) : Formatador.TextoOuTraco(null),
                p.Meta.ContaId is { } conta && contas.TryGetValue(conta, out var nome) ? nome : "(informado)", status, classe, linha, p);
        }).ToList());
    }

    private MetaLinha Selecionada() => Selecionado<MetaLinha>(_tabela, "Selecione uma meta.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        _tabela.Columns.Add(TabelaApoio.ColunaRegistro("Meta", Estrela(1), comIcone: false));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(MetaLinha.Status), nameof(MetaLinha.StatusClasse), new DataGridLength(150)));
        _tabela.Columns.Add(TabelaApoio.ColunaProgresso("Guardado", nameof(MetaLinha.PercentualOrdenacao), new DataGridLength(300)));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Prazo", nameof(MetaLinha.Prazo), new DataGridLength(110), nameof(MetaLinha.PrazoOrdenacao)));
        TabelaApoio.ConfigurarLinhas<MetaLinha>(_tabela, l => l.LinhaClasse, aoAbrir: l => ExecutarComTratamento(() => AbrirFicha(l)));
    }

    private void AbrirFormulario(Meta? meta)
    {
        var nome = CampoTexto("Ex.: Reserva de emergência", meta?.Nome);
        var alvo = CampoTexto("Valor a juntar", TextoValor(meta?.ValorAlvo), Entrada.Dinheiro);
        var prazo = DataPicker(meta?.Prazo);
        var conta = ComboContas(_contexto, meta?.ContaId, "(nenhuma — informo o valor guardado)", c => !c.EhCartao);
        var guardado = CampoTexto("Quanto já tem", TextoValor(meta?.Guardado ?? 0), Entrada.Dinheiro);
        conta.SelectionChanged += (_, _) => guardado.IsEnabled = ContaEscolhida(conta) is null;
        guardado.IsEnabled = ContaEscolhida(conta) is null;

        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Nome *", nome, ocupaLinhaToda: true);
        AdicionarCampo(grade, 1, 0, "Valor alvo *", alvo);
        AdicionarCampo(grade, 1, 1, "Prazo", prazo);
        AdicionarCampo(grade, 2, 0, "Conta ligada (o saldo dela é o guardado)", conta);
        AdicionarCampo(grade, 2, 1, "Já guardado", guardado);
        if (MostrarFormulario(meta is null ? "Nova meta" : $"Editar: {meta.Nome}", grade, () =>
                _contexto.PlanejamentoFinanceiro().SalvarMeta(meta?.Id, nome.Text, DecimalOpcional(alvo.Text) ?? throw new ArgumentException("informe o valor alvo."),
                    ValorData(prazo), ContaEscolhida(conta), DecimalOpcional(guardado.Text) ?? 0), 600))
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AbrirFicha(MetaLinha linha) =>
        FichaDialogo.Mostrar(new Ficha(linha.Nome, linha.Status, linha.StatusClasse, linha.Atual, $"guardado de {linha.Alvo} ({linha.Percentual})",
            [
                new SecaoFicha("Progresso",
                [
                    new CampoFicha("Guardado", linha.Atual),
                    new CampoFicha("Alvo", linha.Alvo),
                    new CampoFicha("Prazo", linha.Prazo),
                    new CampoFicha("Guardar por mês", linha.PorMes),
                    new CampoFicha("Conta", linha.Conta)
                ])
            ]),
            new AcaoFicha("Editar ou atualizar guardado", () => AbrirFormulario(linha.Origem.Meta)), [], [], new AcaoFicha("Excluir…", () => Excluir(linha)));

    private void Excluir(MetaLinha linha)
    {
        if (!MostrarConfirmacao("Excluir meta", $"A meta \"{linha.Nome}\" será excluída. Contas e lançamentos não mudam. Continuar?", "Excluir"))
        {
            return;
        }

        ExclusaoApoio.Excluir(_contexto, $"Meta: {linha.Nome}", () => _contexto.PlanejamentoFinanceiro().ExcluirMeta(linha.Id));
        _contexto.NotificarAlteracao();
    }
}
