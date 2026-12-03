using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Apresentacao;
using Assetly.Dominio.Alerta;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Documento;
using Assetly.Dominio.Manutencao;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class AvisosValidadeRecorrenciaTests
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Now);

    [Fact]
    public void AntecedenciaDosAvisosVemDaConfiguracaoESalva()
    {
        var contexto = Novo();
        try
        {
            var despesa = Despesa.Registrar(new BemId(Guid.NewGuid()), TipoDespesa.Agua, "Água", Hoje.AddDays(10), Dinheiro.De(80m, "BRL"));
            despesa.StatusEm(Hoje).ShouldBe(StatusDespesa.Pendente); // padrão: 7 dias

            contexto.DefinirAntecedencias().Executar(new AntecedenciaAvisos(ContasDeBens: 15));

            despesa.StatusEm(Hoje).ShouldBe(StatusDespesa.AVencer);
            contexto.RepositorioAntecedencias.Obter().ContasDeBens.ShouldBe(15);
            Should.Throw<ArgumentException>(() => contexto.DefinirAntecedencias().Executar(new AntecedenciaAvisos(Garantias: 400)));
        }
        finally
        {
            Antecedencias.Definir(new AntecedenciaAvisos());
        }
    }

    [Fact]
    public void DocumentoComValidadeAvisaERenovacaoSilenciaOAntigo()
    {
        var contexto = Novo();
        var pessoa = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ana", TipoBem.Pessoa, null, null, null, null));
        var arquivo = Path.Combine(Path.GetTempPath(), $"cnh-{Guid.NewGuid()}.pdf");
        File.WriteAllText(arquivo, "cnh");
        var cnh = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(pessoa.Id, TipoDocumento.DocumentoPessoal, "CNH", arquivo, Hoje.AddYears(-5), null, null));
        contexto.DefinirValidadeDocumento().Executar(cnh.Id, Hoje.AddDays(20));
        contexto.RepositorioDocumento.BuscarPorId(cnh.Id)!.ValidoAte.ShouldBe(Hoje.AddDays(20));

        contexto.GerarAlertasAutomaticos().Executar(Hoje);
        Abertos(contexto).ShouldContain(a => a.Tipo == TipoAlerta.DocumentoVencendo && a.Mensagem.StartsWith("CNH", StringComparison.Ordinal));

        contexto.DefinirValidadeDocumento().Executar(cnh.Id, Hoje.AddDays(-1));
        contexto.GerarAlertasAutomaticos().Executar(Hoje);
        Abertos(contexto).ShouldContain(a => a.Tipo == TipoAlerta.DocumentoVencido && a.Severidade == SeveridadeAlerta.Critico);

        var nova = contexto.RegistrarDocumento().Executar(new RegistrarDocumentoComando(pessoa.Id, TipoDocumento.DocumentoPessoal, "CNH nova", arquivo, Hoje, null, null));
        contexto.DefinirValidadeDocumento().Executar(nova.Id, Hoje.AddYears(5));
        contexto.GerarAlertasAutomaticos().Executar(Hoje);
        Abertos(contexto).ShouldNotContain(a => a.Tipo == TipoAlerta.DocumentoVencido || a.Tipo == TipoAlerta.DocumentoVencendo);

        var json = contexto.ExportarDados().Executar();
        json.ShouldContain("\"validoAte\"");
    }

    [Fact]
    public void ManutencaoRecorrenteAgendaAProximaUmaVez()
    {
        var contexto = Novo();
        var ar = contexto.CadastrarBem().Executar(new CadastrarBemComando("Ar-condicionado", TipoBem.Eletrodomestico, null, null, null, null));
        var limpeza = contexto.AgendarManutencao().Executar(new AgendarManutencaoComando(ar.Id, TipoManutencao.Limpeza, "Limpeza do filtro", Hoje));
        var unica = contexto.AgendarManutencao().Executar(new AgendarManutencaoComando(ar.Id, TipoManutencao.Corretiva, "Troca do capacitor", Hoje));
        contexto.DefinirRecorrenciaManutencao().Executar(limpeza.Id, 6);
        Should.Throw<ArgumentException>(() => contexto.DefinirRecorrenciaManutencao().Executar(limpeza.Id, 0));

        contexto.ConcluirManutencao().Executar(new ConcluirManutencaoComando(limpeza.Id, Hoje, 150m, "BRL"));
        contexto.ConcluirManutencao().Executar(new ConcluirManutencaoComando(unica.Id, Hoje, null, null));

        var todas = contexto.RepositorioManutencao.ListarPorBem(ar.Id);
        var proxima = todas.Single(m => m.Status == StatusManutencao.Agendada);
        proxima.Descricao.ShouldBe("Limpeza do filtro");
        proxima.AgendadaPara.ShouldBe(Hoje.AddMonths(6));
        proxima.RepetirACadaMeses.ShouldBe(6);
        todas.Count.ShouldBe(3);

        // Exportação: o campo novo só aparece em quem repete (quem não usa continua com o mesmo conteúdo).
        var json = contexto.ExportarDados().Executar();
        json.Split("repetirACadaMeses").Length.ShouldBe(3); // a concluída e a próxima
    }

    private static List<Alerta> Abertos(ContextoAplicacao contexto) =>
        contexto.RepositorioAlerta.Listar().Where(a => a.Status == StatusAlerta.Aberto).ToList();

    private static ContextoAplicacao Novo() =>
        ContextoAplicacao.Isolado(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}"), semearDadosFicticios: false);
}
