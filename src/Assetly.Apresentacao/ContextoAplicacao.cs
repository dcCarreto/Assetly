using System.IO;
using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Apresentacao.Semeadura;
using Assetly.Infraestrutura.Armazenamento;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Assetly.Infraestrutura.Seguranca;
using Assetly.Infraestrutura.Sincronizacao;

namespace Assetly.Apresentacao;

public sealed class ContextoAplicacao
{
    private readonly BancoDadosAssetly _bancoDados;
    private readonly IArmazenamentoDocumento _armazenamentoDocumento;
    private readonly IServicoBackup _servicoBackup = new ServicoBackupLocal();
    private readonly IProtecaoSenha _protecaoSenha = new ProtecaoSenhaWindows();
    private readonly Lazy<IServicoCotacoes> _servicoCotacoes = new(() => new Infraestrutura.Cotacoes.ServicoCotacoesOnline());
    private readonly Lazy<IConsultasOnline> _consultasOnline = new(() => new Infraestrutura.Cotacoes.ConsultasOnline());
    private readonly string _diretorioSeguranca;

    public string RotuloAmbiente { get; }

    public bool AmbienteTeste { get; }

    /// <summary>Arquivo SQLite do ambiente atual (produção ou teste).</summary>
    public string ArquivoBanco { get; }

    /// <summary>Pasta privada onde os documentos do ambiente atual são copiados.</summary>
    public string DiretorioDocumentos { get; }

    /// <summary>PIN pedido ao abrir o programa (arquivo deste computador, fora do banco).</summary>
    public Infraestrutura.Seguranca.BloqueioPin Bloqueio { get; }

    /// <summary>Disparado depois de qualquer alteração de dados feita pela interface — a tela principal
    /// usa para atualizar na hora todos os módulos, contadores e o painel (e não só no próximo ciclo).</summary>
    public event Action? DadosAlterados;

    public IRepositorioBem RepositorioBem { get; }

    public IRepositorioGarantia RepositorioGarantia { get; }

    public IRepositorioManutencao RepositorioManutencao { get; }

    public IRepositorioDocumento RepositorioDocumento { get; }

    public IRepositorioAlerta RepositorioAlerta { get; }

    public IRepositorioSaude RepositorioSaude { get; }

    public IRepositorioGastoSaude RepositorioGastoSaude { get; }

    public IRepositorioVeiculo RepositorioVeiculo { get; }

    public IRepositorioAbastecimento RepositorioAbastecimento { get; }

    public IRepositorioImovel RepositorioImovel { get; }

    public IRepositorioDespesa RepositorioDespesa { get; }

    public IRepositorioConfiguracaoBackup RepositorioConfiguracaoBackup { get; }

    public IRepositorioConfiguracaoPreferencias RepositorioConfiguracaoPreferencias { get; }

    public IRepositorioConfiguracaoSincronizacao RepositorioConfiguracaoSincronizacao { get; }

    public IRepositorioLixeira RepositorioLixeira { get; }

    public IRepositorioFotosBens RepositorioFotosBens { get; }

    public IRepositorioTextoDocumentos RepositorioTextoDocumentos { get; }

    public IRepositorioContratosAluguel RepositorioContratosAluguel { get; }

    public IRepositorioVendasBens RepositorioVendasBens { get; }

    public IRepositorioPessoas RepositorioPessoas { get; }

    public IRepositorioCompromissosSaude RepositorioCompromissosSaude { get; }

    public IRepositorioHistorico RepositorioHistorico { get; }

    /// <summary>Um por programa aberto: guarda qual exclusão está em andamento.</summary>
    public IRegistroExclusoes RegistroExclusoes { get; }

    /// <summary>Documentos cifrados no disco com a proteção do Windows (opcional, por computador).</summary>
    public Infraestrutura.Seguranca.CifraDocumentos CifraDocumentos { get; }

    /// <summary>Com a cifra ligada, cifra os arquivos que chegaram legíveis (restauração, sincronização, junção, importação).
    /// Um arquivo que não pôde ser cifrado (em uso) fica para a próxima vez.</summary>
    public int ProtegerDocumentosRecebidos()
    {
        try
        {
            return CifraDocumentos.CifrarPendentes(DiretorioDocumentos);
        }
        catch (Exception excecao) when (excecao is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            RegistroErros.Registrar("Não foi possível cifrar todos os documentos agora", excecao);
            return 0;
        }
    }

    public IRepositorioContaFinanceira RepositorioContaFinanceira { get; }

    public IRepositorioCategoria RepositorioCategoria { get; }

    public IRepositorioLancamento RepositorioLancamento { get; }

    public IRepositorioVinculoFinanceiro RepositorioVinculoFinanceiro { get; }

    public IRepositorioConfiguracaoFinanceira RepositorioConfiguracaoFinanceira { get; }

    public IRepositorioOrcamento RepositorioOrcamento { get; }

    public IRepositorioMeta RepositorioMeta { get; }

    public IRepositorioAtivo RepositorioAtivo { get; }

    public IRepositorioOperacaoInvestimento RepositorioOperacaoInvestimento { get; }

    public IRepositorioIndice RepositorioIndice { get; }

    public IRepositorioEmprestimo RepositorioEmprestimo { get; }

    public IRepositorioRegraCategorizacao RepositorioRegraCategorizacao { get; }

    public IRepositorioServicosOnline RepositorioServicosOnline { get; }

    public IRepositorioCambio RepositorioCambio { get; }

    public IRepositorioFeriados RepositorioFeriados { get; }

    public IRepositorioFipe RepositorioFipe { get; }

    public IRepositorioAntecedencias RepositorioAntecedencias { get; }

    /// <summary>Última falha do backup automático nesta sessão (nula se o último deu certo) — mostrada no módulo Backup e no painel.</summary>
    public string? FalhaBackupAutomatico { get; set; }

    /// <summary>Uma por programa aberto (guarda quando foi o último envio automático), compartilhada pelas telas.</summary>
    public SincronizacaoAutomatica SincronizacaoAutomatica { get; }

    private ContextoAplicacao(
        BancoDadosAssetly bancoDados,
        string diretorioDocumentos,
        string diretorioSeguranca,
        string rotuloAmbiente,
        bool ambienteTeste,
        bool semearDadosFicticios,
        string arquivoBloqueio)
    {
        _bancoDados = bancoDados ?? throw new ArgumentNullException(nameof(bancoDados), "banco de dados é obrigatório");
        _bancoDados.Inicializar();
        var fabricaConexao = _bancoDados.FabricaConexao;
        RepositorioBem = new RepositorioBemSqlite(fabricaConexao);
        RepositorioGarantia = new RepositorioGarantiaSqlite(fabricaConexao);
        RepositorioManutencao = new RepositorioManutencaoSqlite(fabricaConexao);
        RepositorioDocumento = new RepositorioDocumentoSqlite(fabricaConexao);
        RepositorioAlerta = new RepositorioAlertaSqlite(fabricaConexao);
        RepositorioSaude = new RepositorioSaudeSqlite(fabricaConexao);
        RepositorioGastoSaude = new RepositorioGastoSaudeSqlite(fabricaConexao);
        RepositorioVeiculo = new RepositorioVeiculoSqlite(fabricaConexao);
        RepositorioAbastecimento = new RepositorioAbastecimentoSqlite(fabricaConexao);
        RepositorioImovel = new RepositorioImovelSqlite(fabricaConexao);
        RepositorioDespesa = new RepositorioDespesaSqlite(fabricaConexao);
        RepositorioConfiguracaoBackup = new RepositorioConfiguracaoBackupSqlite(fabricaConexao);
        RepositorioConfiguracaoPreferencias = new RepositorioConfiguracaoPreferenciasSqlite(fabricaConexao);
        RepositorioConfiguracaoSincronizacao = new RepositorioConfiguracaoSincronizacaoSqlite(fabricaConexao);
        RepositorioLixeira = new RepositorioLixeiraSqlite(fabricaConexao);
        RegistroExclusoes = new RegistroExclusoesSqlite(fabricaConexao);
        RepositorioFotosBens = new RepositorioFotosBensSqlite(fabricaConexao);
        RepositorioTextoDocumentos = new RepositorioTextoDocumentosSqlite(fabricaConexao);
        RepositorioContratosAluguel = new RepositorioContratosAluguelSqlite(fabricaConexao);
        RepositorioVendasBens = new RepositorioVendasBensSqlite(fabricaConexao);
        RepositorioPessoas = new RepositorioPessoasSqlite(fabricaConexao);
        RepositorioCompromissosSaude = new RepositorioCompromissosSaudeSqlite(fabricaConexao);
        RepositorioHistorico = new RepositorioHistoricoSqlite(fabricaConexao);
        RepositorioContaFinanceira = new RepositorioContaFinanceiraSqlite(fabricaConexao);
        RepositorioCategoria = new RepositorioCategoriaSqlite(fabricaConexao);
        RepositorioLancamento = new RepositorioLancamentoSqlite(fabricaConexao);
        RepositorioVinculoFinanceiro = new RepositorioVinculoFinanceiroSqlite(fabricaConexao);
        RepositorioConfiguracaoFinanceira = new RepositorioConfiguracaoFinanceiraSqlite(fabricaConexao);
        RepositorioOrcamento = new RepositorioOrcamentoSqlite(fabricaConexao);
        RepositorioMeta = new RepositorioMetaSqlite(fabricaConexao);
        RepositorioAtivo = new RepositorioAtivoSqlite(fabricaConexao);
        RepositorioOperacaoInvestimento = new RepositorioOperacaoInvestimentoSqlite(fabricaConexao);
        RepositorioIndice = new RepositorioIndiceSqlite(fabricaConexao);
        RepositorioEmprestimo = new RepositorioEmprestimoSqlite(fabricaConexao);
        RepositorioRegraCategorizacao = new RepositorioRegraCategorizacaoSqlite(fabricaConexao);
        RepositorioServicosOnline = new RepositorioServicosOnlineSqlite(fabricaConexao);
        RepositorioCambio = new RepositorioCambioSqlite(fabricaConexao);
        RepositorioFeriados = new RepositorioFeriadosSqlite(fabricaConexao);
        RepositorioFipe = new RepositorioFipeSqlite(fabricaConexao);
        CarregarFeriados();
        RepositorioAntecedencias = new RepositorioAntecedenciasSqlite(fabricaConexao);
        Dominio.Compartilhado.Antecedencias.Definir(RepositorioAntecedencias.Obter());
        GerenciarCategorias().GarantirPadrao();
        SincronizacaoAutomatica = new SincronizacaoAutomatica(SincronizarDados, RepositorioConfiguracaoSincronizacao);
        RotuloAmbiente = rotuloAmbiente ?? throw new ArgumentNullException(nameof(rotuloAmbiente), "rótulo do ambiente é obrigatório");
        AmbienteTeste = ambienteTeste;
        ArquivoBanco = fabricaConexao.ArquivoBanco;
        DiretorioDocumentos = diretorioDocumentos;
        Bloqueio = new Infraestrutura.Seguranca.BloqueioPin(arquivoBloqueio);
        _diretorioSeguranca = diretorioSeguranca;
        CifraDocumentos = new Infraestrutura.Seguranca.CifraDocumentos(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(arquivoBloqueio))!, "documentos-cifrados.txt"));
        _armazenamentoDocumento = new ArmazenamentoDocumentoLocal(diretorioDocumentos, () => CifraDocumentos.Ativa);
        ProtegerDocumentosRecebidos();

        if (semearDadosFicticios)
        {
            DadosFicticiosAplicacao.PopularSeNecessario(this, DiretorioDocumentos);
        }
    }

    public static ContextoAplicacao LocalPadrao() =>
        new(BancoDadosAssetly.LocalPadrao(), CaminhosArmazenamentoLocal.DiretorioDocumentos(), CaminhosArmazenamentoLocal.DiretorioSeguranca(),
            "Produção local", ambienteTeste: false, semearDadosFicticios: false,
            Path.Combine(CaminhosArmazenamentoLocal.DiretorioBase(), "bloqueio.json"));

    public static ContextoAplicacao TesteComDadosFicticios() =>
        new(BancoDadosAssetly.LocalTeste(), CaminhosArmazenamentoLocal.DiretorioDocumentosTeste(), CaminhosArmazenamentoLocal.DiretorioSegurancaTeste(),
            "Teste", ambienteTeste: true, semearDadosFicticios: true,
            Path.Combine(CaminhosArmazenamentoLocal.DiretorioBaseTeste(), "bloqueio.json"));

    /// <summary>Ambiente descartável numa pasta qualquer (testes de release): nunca toca nos dados do usuário.</summary>
    public static ContextoAplicacao Isolado(string pasta, bool semearDadosFicticios) =>
        new(new BancoDadosAssetly(new FabricaConexaoSqlite(Path.Combine(pasta, "banco", "assetly.sqlite3")), Path.Combine(pasta, "seguranca")),
            Path.Combine(pasta, "documentos"), Path.Combine(pasta, "seguranca"), "Autoteste", ambienteTeste: true, semearDadosFicticios,
            Path.Combine(pasta, "bloqueio.json"));

    /// <summary>A hora do programa (os testes usam uma fixa).</summary>
    public TimeProvider Relogio { get; set; } = TimeProvider.System;

    public FonteDados FonteDados() =>
        new(RepositorioBem, RepositorioGarantia, RepositorioManutencao, RepositorioDocumento, RepositorioAlerta, RepositorioSaude,
            RepositorioGastoSaude, RepositorioVeiculo, RepositorioAbastecimento, RepositorioImovel, RepositorioDespesa,
            new DadosFinanceiros(FonteFinanceira(), RepositorioOrcamento, RepositorioMeta, RepositorioEmprestimo, RepositorioRegraCategorizacao),
            RepositorioFipe, RepositorioFotosBens, RepositorioTextoDocumentos, RepositorioContratosAluguel, RepositorioVendasBens,
            RepositorioPessoas, RepositorioCompromissosSaude);

    public Familia Familia() => new(RepositorioBem, RepositorioPessoas, RepositorioCompromissosSaude);

    public AluguelImovel AluguelImovel() => new(FonteFinanceira(), RepositorioContratosAluguel, RepositorioIndice, RepositorioImovel);

    public GanhoCapital GanhoCapital() => new(RepositorioBem, RepositorioVendasBens);

    public ImportacaoB3 ImportacaoB3() => new(FonteFinanceira(), Investimentos());

    /// <summary>Lê o texto de dentro dos documentos (OCR do Windows em imagens e PDFs) para a busca geral.</summary>
    public IndiceDocumentos IndiceDocumentos() => new(RepositorioDocumento, RepositorioTextoDocumentos, Leitura.ExtratorTextoDocumento.Extrair);

    public Impressos Impressos() => new(FonteDados(), RepositorioFotosBens);

    public ExportarDados ExportarDados() => new(FonteDados(), Relogio);

    public FonteFinanceira FonteFinanceira() =>
        new(RepositorioContaFinanceira, RepositorioCategoria, RepositorioLancamento, RepositorioVinculoFinanceiro, RepositorioConfiguracaoFinanceira,
            RepositorioBem, RepositorioDespesa, RepositorioManutencao, RepositorioAbastecimento, RepositorioGastoSaude, RepositorioAtivo,
            RepositorioOperacaoInvestimento);

    public LivroCaixa LivroCaixa() => new(FonteFinanceira());

    public GerenciarContas GerenciarContas() => new(FonteFinanceira());

    public GerenciarCategorias GerenciarCategorias() => new(RepositorioCategoria, RepositorioLancamento, RepositorioVinculoFinanceiro);

    public Lancamentos Lancamentos() => new(FonteFinanceira());

    public PlanejamentoFinanceiro PlanejamentoFinanceiro() => new(FonteFinanceira(), RepositorioOrcamento, RepositorioMeta);

    public Investimentos Investimentos() => new(FonteFinanceira(), RepositorioIndice);

    public Emprestimos Emprestimos() => new(FonteFinanceira(), RepositorioEmprestimo);

    public ImportarExtrato ImportarExtrato() => new(FonteFinanceira(), RepositorioRegraCategorizacao);

    /// <summary>Bens + contas + investimentos − dívidas, em reais.</summary>
    public PatrimonioConsolidado PatrimonioConsolidado(DateOnly hoje) =>
        Aplicacao.Financeiro.PatrimonioConsolidado.Calcular(CalcularPatrimonio().Executar(hoje), LivroCaixa().Saldos(hoje), Investimentos().Carteira(hoje),
            Emprestimos().Situacao(), RepositorioCambio.Listar());

    /// <summary>CEP, CNPJ, FIPE, câmbio e feriados: só consulta a internet pelo botão ou com o automático ligado pelo usuário.</summary>
    public ServicosOnline ServicosOnline() =>
        new(RepositorioServicosOnline, _consultasOnline.Value, RepositorioCambio, RepositorioFeriados, RepositorioFipe, RepositorioBem, MoedasEmUso, Relogio);

    /// <summary>Feriados obtidos passam a valer nos dias úteis (renda fixa, vencimento do DARF).</summary>
    public void CarregarFeriados() => Dominio.Compartilhado.DiasUteis.DefinirFeriados(RepositorioFeriados.Listar().Select(f => f.Data));

    private IEnumerable<string> MoedasEmUso() =>
        RepositorioBem.Listar().SelectMany(b => new[] { b.PrecoCompra?.CodigoMoeda, b.ValorInformado?.CodigoMoeda }).OfType<string>()
            .Concat(RepositorioContaFinanceira.Listar().Where(c => !c.Arquivada).Select(c => c.Moeda))
            .Concat(RepositorioAtivo.Listar().Where(a => !a.Arquivado).Select(a => a.Moeda));

    /// <summary>Só consulta a internet quando executado (botão "Obter cotações" ou a opção automática ligada pelo usuário).</summary>
    public ObterCotacoes ObterCotacoes() => new(FonteFinanceira(), RepositorioIndice, _servicoCotacoes.Value, () => AluguelImovel().SeriesNecessarias());

    /// <summary>O que é enviado e a quem ao obter cotações (mostrado antes da primeira vez e em Configurações).</summary>
    public string DeclaracaoCotacoes => _servicoCotacoes.Value.Declaracao;

    // Um backup antigo restaurado não tem as categorias do sistema: elas voltam junto com as migrações.
    private void InicializarBanco()
    {
        _bancoDados.Inicializar();
        GerenciarCategorias().GarantirPadrao();
        ProtegerDocumentosRecebidos();
    }

    public BuscaGeral BuscaGeral() => new(FonteDados());

    public AgendaVencimentos AgendaVencimentos() => new(FonteDados());

    public ImportarDados ImportarDados() => new(FonteDados(), _armazenamentoDocumento);

    public ImportarBensCsv ImportarBensCsv() => new(RepositorioBem, Relogio);

    public LixeiraBens LixeiraBens() => new(RepositorioLixeira, ExportarDados(), ImportarDados(), RepositorioDocumento, _armazenamentoDocumento);

    public CalcularPatrimonio CalcularPatrimonio() => new(RepositorioBem, RepositorioDespesa, RepositorioCambio);

    public GerarRelatorioIrpf GerarRelatorioIrpf() => new(RepositorioBem, RepositorioGastoSaude, Relogio, RepositorioVendasBens);

    public AtivarCriptografiaBackup AtivarCriptografiaBackup() => new(RepositorioConfiguracaoBackup, _protecaoSenha);

    public DesativarCriptografiaBackup DesativarCriptografiaBackup() => new(RepositorioConfiguracaoBackup);

    public ConfigurarSincronizacao ConfigurarSincronizacao() => new(RepositorioConfiguracaoSincronizacao);

    public SincronizarDados SincronizarDados() =>
        new(RepositorioConfiguracaoSincronizacao, RepositorioConfiguracaoBackup, ExportarDados(), new SincronizacaoPastaLocal(_servicoBackup),
            RestaurarBackup(), _protecaoSenha, ArquivoBanco, DiretorioDocumentos, Environment.MachineName, ImportarDados(), ExportarCopia,
            () => CriarCopiaSeguranca(), Relogio);

    /// <summary>A cópia da pasta sincronizada (ou um backup) como exportação JSON, para juntar: os arquivos dos documentos
    /// que faltam aqui são copiados para a pasta de documentos (a importação os acha pelo nome) e o banco da cópia é aberto
    /// numa pasta temporária, com as migrações (a cópia pode ser de uma versão anterior).</summary>
    private string ExportarCopia(string caminhoCopia, string? senha) =>
        _servicoBackup.Ler(caminhoCopia, DiretorioDocumentos, senha, (banco, documentos) =>
        {
            if (Directory.Exists(documentos))
            {
                Directory.CreateDirectory(DiretorioDocumentos);
                foreach (var arquivo in Directory.EnumerateFiles(documentos))
                {
                    var destino = Path.Combine(DiretorioDocumentos, Path.GetFileName(arquivo));
                    if (!File.Exists(destino))
                    {
                        File.Copy(arquivo, destino);
                    }
                }
            }

            var temporaria = Path.Combine(Path.GetTempPath(), $"assetly-juntar-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(Path.Combine(temporaria, "banco"));
                File.Copy(banco, Path.Combine(temporaria, "banco", "assetly.sqlite3"));
                return Isolado(temporaria, semearDadosFicticios: false).ExportarDados().Executar();
            }
            finally
            {
                ProtegerDocumentosRecebidos();
                // O contexto temporário carregou os feriados e as antecedências da cópia (estáticos): voltam os daqui.
                CarregarFeriados();
                Dominio.Compartilhado.Antecedencias.Definir(RepositorioAntecedencias.Obter());
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try
                {
                    Directory.Delete(temporaria, recursive: true);
                }
                catch (IOException)
                {
                    // shortcut: uma pasta temporária presa por antivírus fica para a limpeza do Windows
                }
            }
        });

    public void NotificarAlteracao() => DadosAlterados?.Invoke();

    public CadastrarBem CadastrarBem() => new(RepositorioBem, Relogio);

    public EditarBem EditarBem() => new(RepositorioBem, Relogio);

    public BuscarBem BuscarBem() => new(RepositorioBem);

    public ListarBens ListarBens() => new(RepositorioBem);

    public AlterarStatusBem AlterarStatusBem() => new(RepositorioBem);

    public ExcluirBem ExcluirBem() => new(RepositorioBem, RepositorioDocumento, _armazenamentoDocumento, LixeiraBens(), Relogio);

    public RegistrarGarantia RegistrarGarantia() => new(RepositorioBem, RepositorioGarantia);

    public EditarGarantia EditarGarantia() => new(RepositorioGarantia);

    public ExcluirGarantia ExcluirGarantia() => new(RepositorioGarantia);

    public ListarGarantias ListarGarantias() => new(RepositorioGarantia);

    public ListarGarantiasDoBem ListarGarantiasDoBem() => new(RepositorioBem, RepositorioGarantia);

    public AgendarManutencao AgendarManutencao() => new(RepositorioBem, RepositorioManutencao);

    public EditarManutencao EditarManutencao() => new(RepositorioManutencao);

    public ConcluirManutencao ConcluirManutencao() => new(RepositorioManutencao);

    public DefinirRecorrenciaManutencao DefinirRecorrenciaManutencao() => new(RepositorioManutencao);

    public DefinirValidadeDocumento DefinirValidadeDocumento() => new(RepositorioDocumento);

    public DefinirAntecedencias DefinirAntecedencias() => new(RepositorioAntecedencias);

    public CancelarManutencao CancelarManutencao() => new(RepositorioManutencao);

    public ExcluirManutencao ExcluirManutencao() => new(RepositorioManutencao);

    public ListarManutencoes ListarManutencoes() => new(RepositorioManutencao);

    public ListarManutencoesDoBem ListarManutencoesDoBem() => new(RepositorioBem, RepositorioManutencao);

    public RegistrarDocumento RegistrarDocumento() => new(RepositorioBem, RepositorioDocumento, _armazenamentoDocumento);

    public ImportarNotaFiscalXml ImportarNotaFiscalXml() => new(CadastrarBem(), RegistrarDocumento(), RepositorioDocumento);

    public EditarDocumento EditarDocumento() => new(RepositorioDocumento, _armazenamentoDocumento);

    public MarcarDocumentoAusente MarcarDocumentoAusente() => new(RepositorioDocumento);

    public ArquivarDocumento ArquivarDocumento() => new(RepositorioDocumento);

    public ExcluirDocumento ExcluirDocumento() => new(RepositorioDocumento, _armazenamentoDocumento, RegistroExclusoes);

    public ExclusoesRecentes ExclusoesRecentes() => new(RegistroExclusoes, RepositorioDocumento, _armazenamentoDocumento);

    public ListarDocumentos ListarDocumentos() => new(RepositorioDocumento);

    public ListarDocumentosDoBem ListarDocumentosDoBem() => new(RepositorioBem, RepositorioDocumento);

    public CriarAlerta CriarAlerta() => new(RepositorioBem, RepositorioAlerta);

    public GerarAlertasAutomaticos GerarAlertasAutomaticos() =>
        new(RepositorioBem, RepositorioGarantia, RepositorioManutencao, RepositorioDocumento, RepositorioAlerta, RepositorioSaude,
            RepositorioVeiculo, RepositorioImovel, RepositorioDespesa);

    public TomarCienciaAlerta TomarCienciaAlerta() => new(RepositorioAlerta);

    public ResolverAlerta ResolverAlerta() => new(RepositorioAlerta);

    public ReabrirAlerta ReabrirAlerta() => new(RepositorioAlerta);

    public ExcluirAlerta ExcluirAlerta() => new(RepositorioAlerta);

    public ListarAlertas ListarAlertas() => new(RepositorioAlerta);

    public ListarAlertasDoBem ListarAlertasDoBem() => new(RepositorioBem, RepositorioAlerta);

    public RegistrarSaude RegistrarSaude() => new(RepositorioBem, RepositorioSaude);

    public EditarSaude EditarSaude() => new(RepositorioSaude);

    public CancelarSaude CancelarSaude() => new(RepositorioSaude);

    public ExcluirSaude ExcluirSaude() => new(RepositorioSaude);

    public ListarSaude ListarSaude() => new(RepositorioSaude);

    public ListarSaudeDoBem ListarSaudeDoBem() => new(RepositorioBem, RepositorioSaude);

    public RegistrarGastoSaude RegistrarGastoSaude() => new(RepositorioBem, RepositorioGastoSaude);

    public DefinirReembolsoGastoSaude DefinirReembolsoGastoSaude() => new(RepositorioGastoSaude);

    public DefinirPlanoConvenio DefinirPlanoConvenio() => new(RepositorioSaude);

    public LancarMensalidadesConvenios LancarMensalidadesConvenios() => new(RepositorioSaude, RepositorioGastoSaude);

    public EditarGastoSaude EditarGastoSaude() => new(RepositorioGastoSaude);

    public ExcluirGastoSaude ExcluirGastoSaude() => new(RepositorioGastoSaude);

    public ListarGastosSaude ListarGastosSaude() => new(RepositorioGastoSaude);

    public ListarGastosSaudeDoBem ListarGastosSaudeDoBem() => new(RepositorioBem, RepositorioGastoSaude);

    public CadastrarVeiculo CadastrarVeiculo() => new(RepositorioBem, RepositorioVeiculo);

    public EditarVeiculo EditarVeiculo() => new(RepositorioVeiculo);

    public AtualizarQuilometragem AtualizarQuilometragem() => new(RepositorioVeiculo);

    public ListarVeiculos ListarVeiculos() => new(RepositorioVeiculo);

    public RegistrarAbastecimento RegistrarAbastecimento() => new(RepositorioVeiculo, RepositorioAbastecimento);

    public EditarAbastecimento EditarAbastecimento() => new(RepositorioVeiculo, RepositorioAbastecimento);

    public ExcluirAbastecimento ExcluirAbastecimento() => new(RepositorioAbastecimento);

    public ListarAbastecimentos ListarAbastecimentos() => new(RepositorioAbastecimento);

    public CadastrarImovel CadastrarImovel() => new(RepositorioBem, RepositorioImovel);

    public EditarImovel EditarImovel() => new(RepositorioImovel);

    public ListarImoveis ListarImoveis() => new(RepositorioImovel);

    public RegistrarDespesa RegistrarDespesa() => new(RepositorioBem, RepositorioDespesa);

    public EditarDespesa EditarDespesa() => new(RepositorioDespesa);

    public PagarDespesa PagarDespesa() => new(RepositorioDespesa);

    public DesfazerPagamentoDespesa DesfazerPagamentoDespesa() => new(RepositorioDespesa);

    public ExcluirDespesa ExcluirDespesa() => new(RepositorioDespesa);

    public ListarDespesas ListarDespesas() => new(RepositorioDespesa);

    public ObterConfiguracaoBackup ObterConfiguracaoBackup() => new(RepositorioConfiguracaoBackup);

    public DefinirDestinoBackup DefinirDestinoBackup() => new(RepositorioConfiguracaoBackup);

    public HabilitarAutoBackup HabilitarAutoBackup() => new(RepositorioConfiguracaoBackup);

    public DesabilitarAutoBackup DesabilitarAutoBackup() => new(RepositorioConfiguracaoBackup);

    public DefinirRetencaoBackup DefinirRetencaoBackup() => new(RepositorioConfiguracaoBackup);

    public ExecutarBackupAgora ExecutarBackupAgora() => new(RepositorioConfiguracaoBackup, _servicoBackup, ArquivoBanco, DiretorioDocumentos, _protecaoSenha, Relogio);

    public VerificarEExecutarBackupAutomatico VerificarEExecutarBackupAutomatico() =>
        new(RepositorioConfiguracaoBackup, _servicoBackup, ArquivoBanco, DiretorioDocumentos, _protecaoSenha);

    public TestarBackup TestarBackup() => new(_servicoBackup, DiretorioDocumentos);

    public IReadOnlyList<CopiaBackup> CopiasBackup(string diretorio) => _servicoBackup.Listar(diretorio);

    public RestaurarBackup RestaurarBackup() =>
        new(RepositorioConfiguracaoBackup, RepositorioDocumento, _servicoBackup, _armazenamentoDocumento, InicializarBanco,
            ArquivoBanco, DiretorioDocumentos, _diretorioSeguranca, RepositorioConfiguracaoSincronizacao, _protecaoSenha, RepositorioLixeira, RegistroExclusoes);

    /// <summary>Copia o estado atual para a pasta de segurança (antes de uma importação), com a senha dos backups se ela puder
    /// ser lida, mantendo só as últimas cópias. Devolve onde ficou.</summary>
    public string CriarCopiaSeguranca()
    {
        string? senha;
        try
        {
            senha = SenhaBackupSalva();
        }
        catch (InvalidOperationException)
        {
            senha = null;
        }

        var copia = _servicoBackup.ExecutarBackup(ArquivoBanco, DiretorioDocumentos, _diretorioSeguranca, senha);
        _servicoBackup.ManterUltimos(_diretorioSeguranca, Aplicacao.CasoDeUso.RestaurarBackup.CopiasSegurancaRetidas);
        return copia;
    }

    /// <summary>Senha dos backups guardada (protegida pelo Windows) ou nulo se a proteção estiver desligada.</summary>
    public string? SenhaBackupSalva() => SenhaBackup.Obter(RepositorioConfiguracaoBackup.Obter(), _protecaoSenha);

    /// <summary>Gera uma cópia completa (banco + documentos) num único arquivo .assetly, com a senha dos backups se houver.</summary>
    public void GerarArquivoBackup(string destino) => _servicoBackup.GerarArquivo(ArquivoBanco, DiretorioDocumentos, destino, SenhaBackupSalva());

    public bool DestinoBackupConflitaComDados(string destino) =>
        ServicoBackupLocal.DestinoConflitaComDados(destino, ArquivoBanco, DiretorioDocumentos);

    public ObterPreferencias ObterPreferencias() => new(RepositorioConfiguracaoPreferencias);

    public SincronizarModulosPreferencias SincronizarModulosPreferencias() => new(RepositorioConfiguracaoPreferencias);


    public DefinirCorDestaque DefinirCorDestaque() => new(RepositorioConfiguracaoPreferencias);

    public DefinirDensidadeTabela DefinirDensidadeTabela() => new(RepositorioConfiguracaoPreferencias);

    public DefinirIntervaloAtualizacao DefinirIntervaloAtualizacao() => new(RepositorioConfiguracaoPreferencias);

    public MoverModuloParaCima MoverModuloParaCima() => new(RepositorioConfiguracaoPreferencias);

    public MoverModuloParaBaixo MoverModuloParaBaixo() => new(RepositorioConfiguracaoPreferencias);

    public OcultarModulo OcultarModulo() => new(RepositorioConfiguracaoPreferencias);

    public MostrarModulo MostrarModulo() => new(RepositorioConfiguracaoPreferencias);

    public DefinirModuloInicial DefinirModuloInicial() => new(RepositorioConfiguracaoPreferencias);

    public DefinirAtualizacaoAutomatica DefinirAtualizacaoAutomatica() => new(RepositorioConfiguracaoPreferencias);
}
