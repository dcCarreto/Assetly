using System.Windows;
using System.Windows.Controls;
using Assetly.Aplicacao.Dados;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Veiculo;
using static Assetly.Apresentacao.Visao.AcoesApoio;
using static Assetly.Apresentacao.Visao.ContextoApoio;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.LayoutApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Fichas dos veículos: identificação, documentação (licenciamento), seguro, plano de revisão,
/// quilometragem e consumo médio. Abastecimentos e despesas ficam nas abas vizinhas.</summary>
internal sealed class PaginaVeiculos : IPagina
{
    private readonly ContextoAplicacao _contexto;
    private readonly PaginaAbastecimentos _abastecimentos;
    private readonly PaginaDespesas _despesas;
    private readonly DataGrid _tabela = new();
    private readonly FiltroTabela<VeiculoLinha> _filtro;
    private readonly FaixaResumo _indicadores = new();

    public string Titulo => "Veículos";
    public UIElement Conteudo { get; }
    internal int Quantidade { get; private set; }

    internal PaginaVeiculos(ContextoAplicacao contexto, PaginaAbastecimentos abastecimentos, PaginaDespesas despesas)
    {
        _contexto = contexto;
        _abastecimentos = abastecimentos;
        _despesas = despesas;
        ConfigurarTabela();

        var (direita, busca) = CabecalhoBuscaCriacao("Nome, placa, marca…", "Novo veículo", () => AbrirDialogo(null));

        _filtro = new FiltroTabela<VeiculoLinha>(_tabela, l => l.Id, l => $"{l.Nome} {l.Placa} {l.MarcaModelo} {l.Titular} {l.Origem.Renavam}",
        [
            new("Todos", _ => true),
            new("Com vencidos", l => l.SituacaoClasse == "etiqueta-vencida", Alerta: true),
            new("Vencendo", l => l.SituacaoClasse == "etiqueta-a-vencer"),
            new("Em dia", l => l.SituacaoClasse == "etiqueta-em-dia")
        ]) { TextoSemRegistros = "Nenhum veículo. Cadastre a ficha para acompanhar licenciamento, seguro, revisões e consumo." };
        _filtro.ConectarBusca(busca);

        Conteudo = TelaComTabela("Veículos", "Documentação, seguro, revisões, abastecimentos e custos de cada veículo.", direita,
            _filtro.Barra, _tabela, null, null, _indicadores, []);
        ConfigurarAtalhosTabela(Conteudo, _tabela, busca, () => AbrirDialogo(null), () => AbrirDialogo(Selecionado().Origem), () => Excluir(Selecionado()));
    }

    public bool Localizar(object chave) => _filtro.Localizar(chave);

    public void Atualizar()
    {
        var veiculos = _contexto.ListarVeiculos().Executar();
        Quantidade = veiculos.Count;
        _filtro.AtualizarDados(ConstruirLinhas(veiculos));
    }

    private VeiculoLinha Selecionado() => Selecionado<VeiculoLinha>(_tabela, "Selecione um veículo.");

    private void ConfigurarTabela()
    {
        TabelaApoio.AplicarEstiloBase(_tabela);
        // Desenho do protótipo: tile do carro, nome e embaixo a placa (mono, contornada) com o titular; situação; próximo prazo; km.
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Veículo", nameof(VeiculoLinha.Nome), Estrela(1), """
            <DockPanel VerticalAlignment="Center" Margin="0,4">
              <Border DockPanel.Dock="Left" Width="36" Height="36" CornerRadius="8" Background="{DynamicResource Ink5}" Margin="0,0,12,0">
                <Path Data="{Binding Icone}" Width="18" Height="18" Stroke="{DynamicResource Text2}" StrokeThickness="1.5"
                      StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
              </Border>
              <StackPanel VerticalAlignment="Center">
                <TextBlock Text="{Binding Nome}" FontSize="14" FontWeight="Medium" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
                <StackPanel Orientation="Horizontal" Margin="0,2,0,0">
                  <Border Visibility="{Binding PlacaVisivel}" BorderBrush="{DynamicResource LineHover}" BorderThickness="1" CornerRadius="3" Padding="5,0" Margin="0,0,8,0">
                    <TextBlock Text="{Binding Placa}" FontFamily="{DynamicResource FontMono}" FontSize="12" Foreground="{DynamicResource TextMid}"/>
                  </Border>
                  <TextBlock Text="{Binding Titular}" FontSize="12" Foreground="{DynamicResource Text2}" VerticalAlignment="Center"/>
                </StackPanel>
              </StackPanel>
            </DockPanel>
            """, 200));
        _tabela.Columns.Add(TabelaApoio.ColunaEtiqueta("Situação", nameof(VeiculoLinha.Situacao), nameof(VeiculoLinha.SituacaoClasse), new DataGridLength(150), dica: nameof(VeiculoLinha.Motivo)));
        _tabela.Columns.Add(TabelaApoio.ColunaModelo("Próximo prazo", nameof(VeiculoLinha.PrazoOrdenacao), new DataGridLength(200), """
            <StackPanel VerticalAlignment="Center">
              <TextBlock Text="{Binding Prazo}" FontSize="14" Foreground="{DynamicResource Text1}" TextTrimming="CharacterEllipsis"/>
              <TextBlock Text="{Binding PrazoQuando}" FontSize="12" Foreground="{DynamicResource Text2}" Margin="0,1,0,0"/>
            </StackPanel>
            """, 140));
        _tabela.Columns.Add(TabelaApoio.ColunaNumero("Km", nameof(VeiculoLinha.Quilometragem), new DataGridLength(110), nameof(VeiculoLinha.QuilometragemOrdenacao)));
        TabelaApoio.ConfigurarLinhas<VeiculoLinha>(_tabela, l => l.LinhaClasse, MenuContexto, aoAbrir: l => ExecutarComTratamento(() => MostrarFicha(l)));
    }

    private IReadOnlyList<VeiculoLinha> ConstruirLinhas(IReadOnlyList<Veiculo> veiculos)
    {
        var hoje = Hoje();
        var nomeBem = NomesBens(_contexto);
        var bens = _contexto.ListarBens().Executar().ToDictionary(b => b.Id);
        var abastecimentos = _contexto.ListarAbastecimentos().Executar().ToLookup(a => a.BemId);
        var despesas = _contexto.ListarDespesas().Executar().ToLookup(d => d.BemId);
        var icone = Icone.Criar("car", 18).Data;
        var linhas = veiculos.Select(v =>
        {
            var pendencias = Pendencias(v, despesas[v.BemId], hoje);
            var (situacao, classe, linha) = Situacao(pendencias.Vencidos, pendencias.Proximos);
            var consumo = CalculoConsumo.Medio(abastecimentos[v.BemId]);
            var proximo = Prazos(v, despesas[v.BemId]).FirstOrDefault(p => p.Data >= hoje);
            var dono = bens.GetValueOrDefault(v.BemId)?.ResponsavelId;
            return new VeiculoLinha(
                v.BemId,
                nomeBem(v.BemId),
                Formatador.TextoOuTraco(v.PlacaFormatada),
                Formatador.TextoOuTraco(v.Descricao),
                Ano(v),
                Formatador.Km(v.Quilometragem),
                situacao,
                classe,
                linha,
                ApoioFichas.Prazo(v.VencimentoLicenciamento, hoje, Veiculo.DiasAvisoVencimento),
                ApoioFichas.Prazo(v.VencimentoSeguro, hoje, Veiculo.DiasAvisoVencimento),
                Revisao(v),
                consumo is null ? Formatador.TextoOuTraco(null) : $"{Formatador.Numero(consumo, 1)} km/l",
                pendencias.Motivo,
                v)
            {
                Titular = dono is { } pessoa && bens.TryGetValue(pessoa, out var titular) ? titular.Nome.Valor : string.Empty,
                Icone = icone,
                Prazo = proximo is null ? Formatador.TextoOuTraco(null) : $"{proximo.Titulo.Replace(" anual", string.Empty, StringComparison.Ordinal)} · {proximo.Data:dd/MM}",
                PrazoQuando = proximo is null ? string.Empty : Formatador.Prazo(proximo.Data, hoje),
                PrazoOrdenacao = proximo?.Data
            };
        }).ToList();

        var anoAtual = hoje.Year;
        var combustivelAno = _contexto.ListarAbastecimentos().Executar().Where(a => a.Data.Year == anoAtual).Select(a => (Dinheiro?)a.Valor);
        var consumos = veiculos.Select(v => CalculoConsumo.Medio(abastecimentos[v.BemId])).OfType<decimal>().ToList();
        var vencidas = veiculos.SelectMany(v => despesas[v.BemId]).Where(d => d.StatusEm(hoje) == StatusDespesa.Vencida).Select(d => (Dinheiro?)d.Valor).ToList();
        _indicadores.Mostrar(
            new Indicador("Veículos", veiculos.Count.ToString(), null),
            new Indicador($"Combustível em {anoAtual}", Formatador.Total(combustivelAno), null),
            new Indicador("Consumo médio", consumos.Count == 0 ? "—" : $"{Formatador.Numero(consumos.Average(), 1)} km/l", null),
            new Indicador("Despesas vencidas", Formatador.Total(vencidas), null, vencidas.Count > 0 ? "StatusPerigo" : null));
        return linhas;
    }

    /// <summary>Situação da lista: quantos prazos venceram, quantos vencem logo, ou em dia.</summary>
    private static (string Texto, string Classe, string Linha) Situacao(int vencidos, int proximos) =>
        vencidos > 0 ? (vencidos == 1 ? "1 vencido" : $"{vencidos} vencidos", "etiqueta-vencida", "linha-perigo")
        : proximos > 0 ? (proximos == 1 ? "1 vence logo" : $"{proximos} vencem logo", "etiqueta-a-vencer", "linha-aviso")
        : ("Em dia", "etiqueta-em-dia", "linha-ok");

    /// <summary>Um prazo do veículo: uma conta em aberto (com valor) ou uma data da ficha (licenciamento, seguro, revisão).</summary>
    internal sealed record PrazoVeiculo(string Titulo, DateOnly Data, decimal? Valor, string Moeda, Dominio.Despesa.Despesa? Despesa);

    /// <summary>Contas em aberto e datas da ficha, por data. Uma conta de licenciamento ou de seguro em aberto já é o prazo:
    /// a data da ficha não se repete.</summary>
    internal static IReadOnlyList<PrazoVeiculo> Prazos(Veiculo veiculo, IEnumerable<Dominio.Despesa.Despesa> despesas)
    {
        var abertas = despesas.Where(d => d.PagaEm is null).ToList();
        var lista = abertas.Select(d => new PrazoVeiculo(d.Descricao, d.Vencimento, d.Valor.Valor, d.Valor.CodigoMoeda, d)).ToList();
        void Somar(string titulo, DateOnly? data, TipoDespesa conta)
        {
            if (data is { } d && abertas.All(a => a.Tipo != conta))
            {
                lista.Add(new PrazoVeiculo(titulo, d, null, ApoioFichas.MoedaPadrao, null));
            }
        }

        Somar("Licenciamento anual", veiculo.VencimentoLicenciamento, TipoDespesa.Licenciamento);
        Somar("Seguro", veiculo.VencimentoSeguro, TipoDespesa.SeguroVeiculo);
        if (veiculo.ProximaRevisaoEm is { } revisao)
        {
            lista.Add(new PrazoVeiculo("Revisão", revisao, null, ApoioFichas.MoedaPadrao, null));
        }

        return lista.OrderBy(p => p.Data).ToList();
    }

    /// <summary>Conta prazos vencidos e próximos (licenciamento, seguro, revisão por km e por data).</summary>
    internal static ApoioFichas.Pendencias Pendencias(Veiculo veiculo, IEnumerable<Dominio.Despesa.Despesa> despesas, DateOnly hoje)
    {
        var pendencias = new ApoioFichas.Pendencias(hoje);
        pendencias.Prazo("licenciamento", veiculo.VencimentoLicenciamento, Veiculo.DiasAvisoVencimento);
        pendencias.Prazo("seguro", veiculo.VencimentoSeguro, Veiculo.DiasAvisoVencimento);
        pendencias.Prazo("revisão", veiculo.ProximaRevisaoEm, Veiculo.DiasAvisoRevisao);
        if (veiculo.ProximaRevisaoKm is { } km && veiculo.Quilometragem >= km)
        {
            pendencias.Vencido($"revisão dos {Formatador.Km(km)} passou");
        }

        pendencias.Contas(despesas);
        return pendencias;
    }

    private static string Ano(Veiculo veiculo) => (veiculo.AnoFabricacao, veiculo.AnoModelo) switch
    {
        (null, null) => Formatador.TextoOuTraco(null),
        ({ } fabricacao, { } modelo) when fabricacao != modelo => $"{fabricacao}/{modelo % 100:00}",
        ({ } fabricacao, _) => fabricacao.ToString(),
        (_, { } modelo) => modelo.ToString()
    };

    private static string Revisao(Veiculo veiculo)
    {
        var partes = new List<string>();
        if (veiculo.ProximaRevisaoKm is { } km)
        {
            var faltam = km - veiculo.Quilometragem;
            partes.Add(faltam <= 0 ? $"{Formatador.Km(km)} (atrasada)" : $"{Formatador.Km(km)} (faltam {Formatador.Km(faltam)})");
        }

        if (veiculo.ProximaRevisaoEm is { } data)
        {
            partes.Add(Formatador.Data(data));
        }

        return partes.Count == 0 ? Formatador.TextoOuTraco(null) : string.Join(" · ", partes);
    }

    private ContextMenu MenuContexto(VeiculoLinha linha)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemMenu("Abrir ficha", () => MostrarFicha(linha)));
        menu.Items.Add(ItemMenu("Editar", () => AbrirDialogo(linha.Origem)));
        menu.Items.Add(ItemMenu("Atualizar quilometragem", () => AtualizarKm(linha.Origem)));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Novo abastecimento", () => _abastecimentos.AbrirDialogo(null, linha.Id)));
        menu.Items.Add(ItemMenu("Nova despesa", () => _despesas.AbrirDialogo(null, linha.Id)));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemMenu("Excluir…", () => Excluir(linha)));
        return menu;
    }

    private static MenuItem ItemMenu(string texto, Action acao)
    {
        var item = new MenuItem { Header = texto };
        item.Click += (_, _) => ExecutarComTratamento(acao);
        return item;
    }

    private void AbrirDialogo(Veiculo? veiculo)
    {
        var comFicha = _contexto.ListarVeiculos().Executar().Select(v => v.BemId).ToHashSet();
        var vinculo = ApoioFichas.ComboVinculo(_contexto, TipoBem.Veiculo, comFicha, "Cadastrar novo bem junto com o veículo");
        var nome = CampoTexto("Nome do bem (vazio = marca e modelo)", string.Empty);
        var compradoEm = DataPicker(null);
        var preco = CampoTexto("Valor de compra", string.Empty, Entrada.Dinheiro);
        var dados = veiculo?.Dados();
        var marca = CampoTexto("Marca", dados?.Marca);
        var modelo = CampoTexto("Modelo / versão", dados?.Modelo);
        var anoFabricacao = CampoTexto("Ano de fabricação", TextoInteiro(dados?.AnoFabricacao), Entrada.Ano);
        var anoModelo = CampoTexto("Ano do modelo", TextoInteiro(dados?.AnoModelo), Entrada.Ano);
        var cor = CampoTexto("Cor", dados?.Cor);
        var combustivel = Combo(dados?.Combustivel ?? TipoCombustivel.Flex);
        var placa = CampoTexto("Placa (ABC-1234 ou ABC1D23)", veiculo?.PlacaFormatada, Entrada.Placa);
        var km = CampoTexto("Quilometragem atual", TextoInteiro(dados?.Quilometragem ?? 0), Entrada.Inteiro);
        var renavam = CampoTexto("RENAVAM (9 a 11 dígitos)", dados?.Renavam, Entrada.Renavam);
        var chassi = CampoTexto("Chassi (17 caracteres)", dados?.Chassi, Entrada.Chassi);
        var licenciamento = DataPicker(dados?.VencimentoLicenciamento);
        var revisaoKm = CampoTexto("Próxima revisão (km)", TextoInteiro(dados?.ProximaRevisaoKm), Entrada.Inteiro);
        var revisaoData = DataPicker(dados?.ProximaRevisaoEm);
        var seguradora = CampoTexto("Seguradora", dados?.Seguradora);
        var apolice = CampoTexto("Número da apólice", dados?.Apolice);
        var vencimentoSeguro = DataPicker(dados?.VencimentoSeguro);

        var grade = GradeFormulario();
        var linha = 0;
        AdicionarSecao(grade, linha++, "Identificação");
        if (veiculo is null)
        {
            AdicionarCampo(grade, linha++, 0, "Bem", vinculo, ocupaLinhaToda: true);
            AdicionarCampo(grade, linha++, 0, "Nome do bem", nome, ocupaLinhaToda: true);
        }

        AdicionarCampo(grade, linha, 0, "Marca", marca);
        AdicionarCampo(grade, linha++, 1, "Modelo", modelo);
        AdicionarCampo(grade, linha, 0, "Ano de fabricação", anoFabricacao);
        AdicionarCampo(grade, linha++, 1, "Ano do modelo", anoModelo);
        AdicionarCampo(grade, linha, 0, "Cor", cor);
        AdicionarCampo(grade, linha++, 1, "Combustível *", combustivel);
        AdicionarCampo(grade, linha, 0, "Placa", placa);
        AdicionarCampo(grade, linha++, 1, "Quilometragem atual *", km);

        AdicionarSecao(grade, linha++, "Documentação");
        AdicionarCampo(grade, linha, 0, "RENAVAM", renavam);
        AdicionarCampo(grade, linha++, 1, "Chassi", chassi);
        AdicionarCampo(grade, linha++, 0, "Vencimento do licenciamento", licenciamento);

        AdicionarSecao(grade, linha++, "Revisão");
        AdicionarCampo(grade, linha, 0, "Próxima revisão (km)", revisaoKm);
        AdicionarCampo(grade, linha++, 1, "Próxima revisão (data)", revisaoData);

        AdicionarSecao(grade, linha++, "Seguro");
        AdicionarCampo(grade, linha, 0, "Seguradora", seguradora);
        AdicionarCampo(grade, linha++, 1, "Apólice", apolice);
        AdicionarCampo(grade, linha++, 0, "Vencimento do seguro", vencimentoSeguro);

        if (veiculo is null)
        {
            AdicionarSecao(grade, linha++, "Compra (para um bem novo)");
            AdicionarCampo(grade, linha, 0, "Data de compra", compradoEm);
            AdicionarCampo(grade, linha++, 1, "Valor de compra", preco);
            vinculo.SelectionChanged += (_, _) =>
            {
                var novo = vinculo.SelectedItem is ItemValor<BemId?> { Valor: null };
                nome.IsEnabled = novo;
                compradoEm.IsEnabled = novo;
                preco.IsEnabled = novo;
            };
        }

        var salvou = MostrarFormulario(veiculo is null ? "Novo veículo" : $"Editar veículo — {NomeBem(_contexto, veiculo.BemId)}", grade, () =>
        {
            var novosDados = new DadosVeiculo(
                placa.Text, marca.Text, modelo.Text,
                InteiroOpcional(anoFabricacao.Text, "ano de fabricação"), InteiroOpcional(anoModelo.Text, "ano do modelo"),
                cor.Text, renavam.Text, chassi.Text, ValorEnum<TipoCombustivel>(combustivel),
                InteiroOpcional(km.Text, "quilometragem") ?? 0,
                InteiroOpcional(revisaoKm.Text, "próxima revisão (km)"), ValorData(revisaoData), ValorData(licenciamento),
                seguradora.Text, apolice.Text, ValorData(vencimentoSeguro));
            if (veiculo is null)
            {
                _contexto.CadastrarVeiculo().Executar(new CadastrarVeiculoComando(
                    ApoioFichas.ValorItem<BemId?>(vinculo, "selecione o bem"), TextoOpcional(nome.Text), ValorData(compradoEm),
                    DecimalOpcional(preco.Text), ApoioFichas.MoedaPadrao, novosDados));
            }
            else
            {
                _contexto.EditarVeiculo().Executar(new EditarVeiculoComando(veiculo.BemId, novosDados));
            }
        }, 680);

        if (salvou)
        {
            _contexto.NotificarAlteracao();
        }
    }

    private void AtualizarKm(Veiculo veiculo)
    {
        var km = CampoTexto("Quilometragem atual", TextoInteiro(veiculo.Quilometragem), Entrada.Inteiro);
        var grade = GradeFormulario();
        AdicionarCampo(grade, 0, 0, "Quilometragem no hodômetro *", km, ocupaLinhaToda: true);
        if (MostrarFormulario($"Atualizar quilometragem — {NomeBem(_contexto, veiculo.BemId)}", grade,
                () => _contexto.AtualizarQuilometragem().Executar(veiculo.BemId,
                    InteiroOpcional(km.Text, "quilometragem") ?? throw new ArgumentException("informe a quilometragem.")), 480))
        {
            _contexto.NotificarAlteracao();
        }
    }

    /// <summary>Ficha de 700 px do protótipo: placa ao lado do nome, valor de hoje com o link da FIPE, os prazos com a ação de pagar
    /// os vencidos e a grade de identificação e consumo.</summary>
    private void MostrarFicha(VeiculoLinha linha)
    {
        var veiculo = linha.Origem;
        var hoje = Hoje();
        var bem = _contexto.BuscarBem().Executar(veiculo.BemId);
        var abastecimentos = _contexto.RepositorioAbastecimento.ListarPorBem(veiculo.BemId);
        var despesas = _contexto.RepositorioDespesa.ListarPorBem(veiculo.BemId);
        var consumo = CalculoConsumo.Medio(abastecimentos);
        var doAno = abastecimentos.Where(a => a.Data.Year == hoje.Year).Select(a => (Dinheiro?)a.Valor).ToList();

        // Custo de combustível por km: gasto depois do primeiro abastecimento dividido pela distância percorrida desde ele.
        var ordenados = abastecimentos.OrderBy(a => a.Quilometragem).ToList();
        var distancia = ordenados.Count >= 2 ? ordenados[^1].Quilometragem - ordenados[0].Quilometragem : 0;
        var custoKm = distancia > 0 ? ordenados.Skip(1).Sum(a => a.Valor.Valor) / distancia : (decimal?)null;

        var prazos = Prazos(veiculo, despesas).Where(p => p.Data <= hoje.AddYears(1)).Take(8).Select(p =>
        {
            var vencido = p.Data < hoje;
            var cor = vencido ? "StatusVencido" : p.Data.DayNumber - hoje.DayNumber <= Veiculo.DiasAvisoVencimento ? "StatusEmBreve" : "StatusInfo";
            var quando = vencido ? $"venceu em {p.Data:dd/MM} · {Formatador.Prazo(p.Data, hoje)}" : $"{Formatador.Data(p.Data)} · {Formatador.Prazo(p.Data, hoje)}";
            var valor = p.Valor is { } v ? (p.Moeda == ApoioFichas.MoedaPadrao ? CartaoApoio.Centavos(v) : Formatador.Valor(v, p.Moeda)) : null;
            var acao = vencido && p.Despesa is { } conta ? new AcaoFicha("Pagar…", () => _despesas.Pagar(conta)) : null;
            return new PrazoFicha(p.Titulo, quando, cor, valor, acao);
        }).ToList();

        var titular = linha.Titular.Length > 0 ? linha.Titular : null;
        var subtitulo = string.Join(" · ", new[] { titular, Formatador.Km(veiculo.Quilometragem), bem.CompradoEm is { } compra ? $"comprado em {Formatador.Data(compra)}" : null }
            .Where(t => !string.IsNullOrWhiteSpace(t)));
        var estimado = Depreciacao.ValorEstimado(bem, hoje);
        var ficha = new Ficha(bem.Nome.Valor, null, null, estimado is null ? null : CartaoApoio.Centavos(estimado.Valor), subtitulo,
        [
            new SecaoFicha(string.Empty,
            [
                new CampoFicha("RENAVAM", veiculo.Renavam, Mono: true),
                new CampoFicha("Chassi", veiculo.Chassi, Mono: true),
                new CampoFicha($"Combustível em {hoje.Year}", doAno.Count == 0 ? null : Formatador.Total(doAno)),
                new CampoFicha("Consumo médio", consumo is null ? "registre 2 tanques cheios" : $"{Formatador.Numero(consumo, 1)} km/l"),
                new CampoFicha("Seguradora", veiculo.Seguradora),
                new CampoFicha("Apólice", veiculo.Apolice),
                new CampoFicha("Revisão por km", veiculo.ProximaRevisaoKm is { } km ? (km <= veiculo.Quilometragem ? $"{Formatador.Km(km)} (atrasada)" : $"{Formatador.Km(km)} (faltam {Formatador.Km(km - veiculo.Quilometragem)})") : null),
                new CampoFicha("Combustível por km", custoKm is null ? null : Formatador.Dinheiro(Dinheiro.De(custoKm.Value, ApoioFichas.MoedaPadrao)))
            ])
        ])
        {
            Icone = "car",
            Codigo = veiculo.PlacaFormatada,
            Contexto = "Veículos · Ficha do veículo",
            LegendaDestaque = estimado is null ? null : bem.ValorInformado is null ? "vale hoje (estimativa)" : "vale hoje · FIPE informada",
            LinkDestaque = ("Atualizar pela FIPE", "globe", () => TabelaFipeDialogo.Mostrar(_contexto, linha.Id, linha.Nome, veiculo.AnoModelo)),
            Prazos = prazos,
            Largura = 700,
            ColunasCampos = 4
        };
        FichaDialogo.Mostrar(ficha, new AcaoFicha("Editar", () => AbrirDialogo(veiculo)),
            [new AcaoFicha("Abastecimento", () => _abastecimentos.AbrirDialogo(null, linha.Id), Icone: "fuel")],
            [
                new AcaoFicha("Atualizar quilometragem", () => AtualizarKm(veiculo)),
                new AcaoFicha("Nova despesa (IPVA, multa, seguro…)", () => _despesas.AbrirDialogo(null, linha.Id))
            ], new AcaoFicha("Excluir…", () => Excluir(linha)));
    }

    private void Excluir(VeiculoLinha linha)
    {
        var abastecimentos = _contexto.RepositorioAbastecimento.ListarPorBem(linha.Id).Count;
        var despesas = _contexto.RepositorioDespesa.ListarPorBem(linha.Id).Count;
        if (!MostrarConfirmacao("Excluir veículo",
                $"\"{linha.Nome}\" será excluído permanentemente, junto com {abastecimentos} abastecimento(s), {despesas} despesa(s) e tudo o que estiver " +
                "ligado ao bem (garantias, manutenções, documentos, alertas).\n\nSe o veículo foi vendido, prefira arquivá-lo ou descartá-lo no módulo Bens para manter o histórico.",
                "Excluir definitivamente"))
        {
            return;
        }

        _contexto.ExcluirBem().Executar(linha.Id);
        _contexto.NotificarAlteracao();
    }
}
