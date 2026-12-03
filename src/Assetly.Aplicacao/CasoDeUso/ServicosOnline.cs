using Assetly.Aplicacao.Excecao;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;

namespace Assetly.Aplicacao.CasoDeUso;

/// <summary>
/// Os serviços online além de atualizações e cotações: CEP, CNPJ, tabela FIPE, câmbio e feriados. Cada um tem a escolha
/// "automático" do usuário (desligada por padrão) e o aviso do que é enviado; sem o botão ou a escolha, nada é consultado.
/// </summary>
public sealed class ServicosOnline(
    IRepositorioServicosOnline configuracoes,
    IConsultasOnline consultas,
    IRepositorioCambio cambio,
    IRepositorioFeriados feriados,
    IRepositorioFipe fipe,
    IRepositorioBem bens,
    Func<IEnumerable<string>> moedasEmUso,
    TimeProvider? relogio = null)
{
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    /// <summary>Câmbio uma vez por dia; tabela FIPE uma vez por mês (ela muda no começo do mês).</summary>
    public static readonly TimeSpan IntervaloCambio = TimeSpan.FromHours(12);

    public static readonly TimeSpan IntervaloFipe = TimeSpan.FromDays(30);

    /// <summary>Depois de uma falha (sem internet, serviço fora do ar), a busca automática espera isto antes de tentar de novo.</summary>
    public static readonly TimeSpan EsperaAposFalha = TimeSpan.FromHours(1);

    private readonly IRepositorioServicosOnline _configuracoes = configuracoes ?? throw new ArgumentNullException(nameof(configuracoes));
    private readonly IConsultasOnline _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
    private readonly IRepositorioCambio _cambio = cambio ?? throw new ArgumentNullException(nameof(cambio));
    private readonly IRepositorioFeriados _feriados = feriados ?? throw new ArgumentNullException(nameof(feriados));
    private readonly IRepositorioFipe _fipe = fipe ?? throw new ArgumentNullException(nameof(fipe));
    private readonly IRepositorioBem _bens = bens ?? throw new ArgumentNullException(nameof(bens));
    private readonly Func<IEnumerable<string>> _moedasEmUso = moedasEmUso ?? throw new ArgumentNullException(nameof(moedasEmUso));

    public string Declaracao(ServicoOnline servico) => _consultas.Declaracao(servico);

    public ConfiguracaoServicoOnline Configuracao(ServicoOnline servico) => _configuracoes.Obter(servico);

    public void DefinirAutomatico(ServicoOnline servico, bool automatico) =>
        _configuracoes.Salvar(_configuracoes.Obter(servico) with { Automatico = automatico });

    public void AceitarAviso(ServicoOnline servico) => _configuracoes.Salvar(_configuracoes.Obter(servico) with { AvisoAceito = true });

    /// <summary>Os serviços periódicos (câmbio, feriados, FIPE) que o usuário ligou e que já estão na hora.</summary>
    public IReadOnlyList<ServicoOnline> Devidos(DateTimeOffset agora)
    {
        var hoje = DateOnly.FromDateTime(agora.LocalDateTime);
        bool Ligado(ServicoOnline s, out ConfiguracaoServicoOnline c) => (c = _configuracoes.Obter(s)) is { Automatico: true, AvisoAceito: true }
            && !(c.ComFalha && agora - c.FalhouEm!.Value < EsperaAposFalha);
        var devidos = new List<ServicoOnline>();
        if (Ligado(ServicoOnline.Cambio, out var cambio) && MoedasEstrangeiras().Count > 0
            && (cambio.AtualizadoEm is not { } c || agora - c >= IntervaloCambio))
        {
            devidos.Add(ServicoOnline.Cambio);
        }

        if (Ligado(ServicoOnline.Feriados, out _) && !_feriados.Listar().Any(f => f.Data.Year == hoje.Year + 1))
        {
            devidos.Add(ServicoOnline.Feriados);
        }

        if (Ligado(ServicoOnline.Fipe, out var fipe) && _fipe.Listar().Count > 0 && (fipe.AtualizadoEm is not { } f || agora - f >= IntervaloFipe))
        {
            devidos.Add(ServicoOnline.Fipe);
        }

        return devidos;
    }

    public async Task<EnderecoCep?> ConsultarCepAsync(string? cep, CancellationToken cancelamento)
    {
        var digitos = Digitos(cep);
        if (digitos.Length != 8)
        {
            throw new ArgumentException("o CEP tem 8 números.");
        }

        var endereco = await Registrando(ServicoOnline.Cep, () => _consultas.CepAsync(digitos, cancelamento)).ConfigureAwait(false);
        Registrar(ServicoOnline.Cep);
        return endereco;
    }

    public async Task<EmpresaCnpj?> ConsultarCnpjAsync(string? cnpj, CancellationToken cancelamento)
    {
        var digitos = CpfCnpj.Normalizar(cnpj, "CNPJ");
        if (digitos.Length != 14)
        {
            throw new ArgumentException("informe um CNPJ (14 números) — CPF não é consultado.");
        }

        var empresa = await Registrando(ServicoOnline.Cnpj, () => _consultas.CnpjAsync(digitos, cancelamento)).ConfigureAwait(false);
        Registrar(ServicoOnline.Cnpj);
        return empresa;
    }

    /// <summary>Busca o câmbio das moedas usadas em bens, contas e investimentos. Devolve quantas foram atualizadas.</summary>
    public async Task<int> AtualizarCambioAsync(DateTimeOffset agora, CancellationToken cancelamento)
    {
        var moedas = MoedasEstrangeiras();
        var cotacoes = moedas.Count == 0 ? []
            : await Registrando(ServicoOnline.Cambio, () => _consultas.CambioAsync(moedas, DateOnly.FromDateTime(agora.LocalDateTime), cancelamento), agora).ConfigureAwait(false);
        _cambio.Salvar(cotacoes);
        Registrar(ServicoOnline.Cambio, agora);
        return cotacoes.Count;
    }

    /// <summary>Feriados nacionais deste ano e do próximo.</summary>
    public async Task<int> AtualizarFeriadosAsync(DateTimeOffset agora, CancellationToken cancelamento)
    {
        var ano = agora.LocalDateTime.Year;
        var total = 0;
        foreach (var cada in new[] { ano, ano + 1 })
        {
            var lista = await Registrando(ServicoOnline.Feriados, () => _consultas.FeriadosAsync(cada, cancelamento), agora).ConfigureAwait(false);
            if (lista.Count > 0)
            {
                _feriados.Salvar(cada, lista);
                total += lista.Count;
            }
        }

        Registrar(ServicoOnline.Feriados, agora);
        return total;
    }

    /// <summary>Liga um veículo à tabela FIPE e já usa o valor como valor atual do bem.</summary>
    public async Task<PrecoFipe> VincularFipeAsync(BemId bem, TipoVeiculoFipe tipo, string codigoFipe, string ano, DateTimeOffset agora, CancellationToken cancelamento)
    {
        _ = _bens.BuscarPorId(bem) ?? throw new RecursoNaoEncontradoExcecao("bem não encontrado.");
        var preco = await Registrando(ServicoOnline.Fipe, () => _consultas.PrecoFipeAsync(tipo, codigoFipe, ano, cancelamento), agora).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("a tabela FIPE não tem esse veículo nesse ano. Confira o código e o ano.");
        Aplicar(new VinculoFipe(bem, tipo, preco.CodigoFipe, ano, $"{preco.Marca} {preco.Modelo} {preco.AnoModelo} {preco.Combustivel}".Trim(), null, string.Empty, null),
            preco, agora);
        Registrar(ServicoOnline.Fipe, agora);
        return preco;
    }

    public void DesvincularFipe(BemId bem) => _fipe.Excluir(bem);

    public Task<IReadOnlyList<OpcaoFipe>> MarcasFipe(TipoVeiculoFipe tipo) => _consultas.MarcasFipeAsync(tipo, CancellationToken.None);

    public Task<IReadOnlyList<OpcaoFipe>> ModelosFipe(TipoVeiculoFipe tipo, string marca) => _consultas.ModelosFipeAsync(tipo, marca, CancellationToken.None);

    public Task<IReadOnlyList<OpcaoFipe>> AnosFipe(TipoVeiculoFipe tipo, string marca, string modelo) =>
        _consultas.AnosFipeAsync(tipo, marca, modelo, CancellationToken.None);

    public Task<IReadOnlyList<OpcaoFipe>> AnosPorCodigoFipe(TipoVeiculoFipe tipo, string codigoFipe) =>
        _consultas.AnosPorCodigoFipeAsync(tipo, codigoFipe, CancellationToken.None);

    public Task<PrecoFipe?> PrecoFipe(TipoVeiculoFipe tipo, string codigoFipe, string ano) => _consultas.PrecoFipeAsync(tipo, codigoFipe, ano, CancellationToken.None);

    public Task<PrecoFipe?> PrecoFipeModelo(TipoVeiculoFipe tipo, string marca, string modelo, string ano) =>
        _consultas.PrecoFipeModeloAsync(tipo, marca, modelo, ano, CancellationToken.None);

    /// <summary>Consulta de novo todos os veículos ligados à FIPE e atualiza o valor atual de cada um.</summary>
    public async Task<int> AtualizarFipeAsync(DateTimeOffset agora, CancellationToken cancelamento)
    {
        var atualizados = 0;
        foreach (var vinculo in _fipe.Listar())
        {
            if (await Registrando(ServicoOnline.Fipe, () => _consultas.PrecoFipeAsync(vinculo.Tipo, vinculo.CodigoFipe, vinculo.Ano, cancelamento), agora)
                    .ConfigureAwait(false) is { } preco
                && _bens.BuscarPorId(vinculo.Bem) is not null)
            {
                Aplicar(vinculo, preco, agora);
                atualizados++;
            }
        }

        Registrar(ServicoOnline.Fipe, agora);
        return atualizados;
    }

    private void Aplicar(VinculoFipe vinculo, PrecoFipe preco, DateTimeOffset agora)
    {
        var hoje = DateOnly.FromDateTime(agora.LocalDateTime);
        var bem = _bens.BuscarPorId(vinculo.Bem)!;
        bem.InformarValorAtual(Dinheiro.De(preco.Valor, "BRL"), hoje);
        _bens.Salvar(bem);
        _fipe.Salvar(vinculo with { Valor = preco.Valor, MesReferencia = preco.MesReferencia, ConsultadoEm = hoje });
    }

    private List<string> MoedasEstrangeiras() =>
        _moedasEmUso().Where(m => !string.IsNullOrWhiteSpace(m) && m != "BRL").Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Guarda a falha (para mostrar em Configurações e esperar antes da próxima busca automática) e a repassa.</summary>
    private async Task<T> Registrando<T>(ServicoOnline servico, Func<Task<T>> consulta, DateTimeOffset? agora = null)
    {
        try
        {
            return await consulta().ConfigureAwait(false);
        }
        catch (Exception excecao) when (excecao is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            var mensagem = excecao switch
            {
                TaskCanceledException => "o serviço demorou demais para responder",
                System.Text.Json.JsonException => "o serviço respondeu num formato inesperado (pode ter mudado)",
                HttpRequestException { StatusCode: { } codigo } => $"o serviço respondeu com erro {(int)codigo}",
                _ => "sem conexão com o serviço"
            };
            _configuracoes.Salvar(_configuracoes.Obter(servico) with { FalhouEm = agora ?? _relogio.GetLocalNow(), UltimaFalha = mensagem });
            throw;
        }
    }

    private void Registrar(ServicoOnline servico, DateTimeOffset? agora = null) =>
        _configuracoes.Salvar(_configuracoes.Obter(servico) with { AtualizadoEm = agora ?? _relogio.GetLocalNow() });

    private static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsDigit).ToArray());
}
