using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Assetly.Infraestrutura.Seguranca;

/// <summary>
/// Documentos cifrados no disco com a proteção de dados do Windows (DPAPI, presa ao usuário do Windows): quem copiar a pasta
/// de documentos ou ler o disco de fora não consegue abrir os arquivos. Opcional, ligada por computador (um marcador ao lado
/// dos dados, fora do backup). Backup e sincronização gravam os arquivos legíveis — o backup tem a própria senha — e cada
/// computador cifra os que recebe.
/// <para>Um arquivo cifrado começa com <see cref="Cabecalho"/>; os demais são lidos como estão, então a pasta pode ter dos
/// dois tipos (ex.: durante a cifragem, ou depois de restaurar um backup).</para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CifraDocumentos(string arquivoMarcador)
{
    private static readonly byte[] Cabecalho = "ASSETLY-DPAPI-1\n"u8.ToArray();
    private static readonly byte[] Entropia = "Assetly.Documentos.v1"u8.ToArray();

    public string ArquivoMarcador { get; } = arquivoMarcador ?? throw new ArgumentNullException(nameof(arquivoMarcador));

    public bool Ativa => File.Exists(ArquivoMarcador);

    public void Ativar()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ArquivoMarcador))!);
        File.WriteAllText(ArquivoMarcador, "Documentos do Assetly cifrados com a proteção de dados do Windows neste computador.");
    }

    public void Desativar() => File.Delete(ArquivoMarcador);

    public static bool EstaCifrado(string arquivo)
    {
        using var entrada = File.OpenRead(arquivo);
        Span<byte> inicio = stackalloc byte[16];
        return entrada.ReadAtLeast(inicio, inicio.Length, throwOnEndOfStream: false) == Cabecalho.Length && inicio.SequenceEqual(Cabecalho);
    }

    /// <summary>O conteúdo legível do arquivo, cifrado ou não.</summary>
    public static Stream AbrirLeitura(string arquivo) =>
        EstaCifrado(arquivo) ? new MemoryStream(Decifrar(File.ReadAllBytes(arquivo)), writable: false) : File.OpenRead(arquivo);

    /// <summary>Cifra o arquivo no lugar (se ainda não estiver): grava ao lado, confere que decifra igual e só então troca.</summary>
    public static bool Cifrar(string arquivo)
    {
        if (EstaCifrado(arquivo))
        {
            return false;
        }

        var original = File.ReadAllBytes(arquivo);
        var cifrado = Cabecalho.Concat(ProtectedData.Protect(original, Entropia, DataProtectionScope.CurrentUser)).ToArray();
        if (!Decifrar(cifrado).AsSpan().SequenceEqual(original))
        {
            throw new CryptographicException("a cifragem do documento não conferiu; o arquivo foi mantido como estava.");
        }

        Trocar(arquivo, cifrado);
        return true;
    }

    public static bool Decifrar(string arquivo)
    {
        if (!EstaCifrado(arquivo))
        {
            return false;
        }

        Trocar(arquivo, Decifrar(File.ReadAllBytes(arquivo)));
        return true;
    }

    /// <summary>Com a cifra ligada, cifra os arquivos da pasta que ainda estão legíveis (recebidos de um backup, da
    /// sincronização ou de uma importação). Devolve quantos cifrou.</summary>
    public int CifrarPendentes(string diretorio) =>
        !Ativa || !Directory.Exists(diretorio) ? 0 : Arquivos(diretorio).Count(Cifrar);

    public static int DecifrarTodos(string diretorio) =>
        !Directory.Exists(diretorio) ? 0 : Arquivos(diretorio).Count(Decifrar);

    // Lista fechada antes de mexer (a troca cria um temporário na mesma pasta).
    private static string[] Arquivos(string diretorio) =>
        Directory.GetFiles(diretorio, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".cifra-tmp", StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>Caminho legível para abrir no programa do Windows: o próprio arquivo ou, se cifrado, uma cópia decifrada numa
    /// pasta temporária (as cópias de mais de um dia são apagadas a cada abertura).</summary>
    public static string CopiaLegivel(string arquivo, string pastaTemporaria)
    {
        if (!EstaCifrado(arquivo))
        {
            return arquivo;
        }

        Directory.CreateDirectory(pastaTemporaria);
        foreach (var antiga in Directory.EnumerateFiles(pastaTemporaria).Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1)))
        {
            try
            {
                File.Delete(antiga);
            }
            catch (IOException)
            {
                // ainda aberta em outro programa: fica para a próxima
            }
        }

        var destino = Path.Combine(pastaTemporaria, Path.GetFileName(arquivo));
        File.WriteAllBytes(destino, Decifrar(File.ReadAllBytes(arquivo)));
        return destino;
    }

    private static byte[] Decifrar(byte[] conteudo) =>
        ProtectedData.Unprotect(conteudo[Cabecalho.Length..], Entropia, DataProtectionScope.CurrentUser);

    private static void Trocar(string arquivo, byte[] conteudo)
    {
        var temporario = arquivo + ".cifra-tmp";
        File.WriteAllBytes(temporario, conteudo);
        File.Move(temporario, arquivo, overwrite: true);
    }
}
