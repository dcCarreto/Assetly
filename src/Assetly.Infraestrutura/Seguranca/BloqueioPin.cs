using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Assetly.Infraestrutura.Seguranca;

/// <summary>
/// PIN (ou senha) pedido ao abrir o Assetly. Fica num arquivo deste computador, fora do banco — restaurar um backup ou
/// receber a sincronização não troca nem apaga o PIN. Só o resumo PBKDF2 (SHA-256, com sal) é guardado.
/// <para>Protege a abertura do programa, não os arquivos: o banco e os documentos continuam legíveis no perfil do
/// usuário. Esqueceu o PIN: apagar o arquivo remove o bloqueio.</para>
/// </summary>
public sealed class BloqueioPin(string arquivo)
{
    public const int TamanhoMinimo = 4;
    private const int Iteracoes = 210_000;

    public string Arquivo { get; } = arquivo ?? throw new ArgumentNullException(nameof(arquivo));

    public bool Ativo => File.Exists(Arquivo);

    /// <summary>Desbloquear também com o Windows Hello (rosto, digital ou PIN do Windows). Só vale com um PIN definido, que continua
    /// funcionando se o Hello falhar ou for cancelado.</summary>
    public bool WindowsHello => Ler() is { WindowsHello: true };

    public void DefinirWindowsHello(bool usar)
    {
        var registro = Ler() ?? throw new InvalidOperationException("defina primeiro um PIN.");
        Gravar(registro with { WindowsHello = usar });
    }

    public void Definir(string? pin, string? confirmacao)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length < TamanhoMinimo)
        {
            throw new ArgumentException($"o PIN precisa ter pelo menos {TamanhoMinimo} caracteres.");
        }

        if (pin != confirmacao)
        {
            throw new ArgumentException("a confirmação não é igual ao PIN.");
        }

        var sal = RandomNumberGenerator.GetBytes(16);
        // Trocar o PIN mantém a escolha do Windows Hello.
        Gravar(new Registro(1, Convert.ToBase64String(sal), Iteracoes, Convert.ToBase64String(Resumo(pin, sal, Iteracoes)), Ler() is { WindowsHello: true }));
    }

    private void Gravar(Registro registro)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Arquivo))!);
        var temporario = Arquivo + ".novo";
        File.WriteAllText(temporario, JsonSerializer.Serialize(registro));
        File.Move(temporario, Arquivo, overwrite: true);
    }

    private Registro? Ler()
    {
        try
        {
            return Ativo ? JsonSerializer.Deserialize<Registro>(File.ReadAllText(Arquivo)) : null;
        }
        catch (Exception excecao) when (excecao is JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>Confere o PIN. Arquivo ilegível nunca desbloqueia.</summary>
    public bool Conferir(string? pin)
    {
        if (string.IsNullOrEmpty(pin) || !Ativo)
        {
            return !Ativo;
        }

        try
        {
            var registro = JsonSerializer.Deserialize<Registro>(File.ReadAllText(Arquivo));
            if (registro is null || registro.Iteracoes is < 10_000 or > 10_000_000)
            {
                return false;
            }

            var esperado = Convert.FromBase64String(registro.Resumo);
            return CryptographicOperations.FixedTimeEquals(esperado, Resumo(pin, Convert.FromBase64String(registro.Sal), registro.Iteracoes));
        }
        catch (Exception excecao) when (excecao is JsonException or FormatException or IOException)
        {
            return false;
        }
    }

    /// <summary>Quanto falta para a próxima tentativa depois de erros seguidos. Fica no arquivo: fechar e abrir de novo não zera.</summary>
    public TimeSpan Espera(DateTimeOffset agora) => Ler() is { BloqueadoAte: { } ate } && ate > agora ? ate - agora : TimeSpan.Zero;

    /// <summary>Conta um PIN errado; do 3º em diante, cada um dobra a espera (5 s, 10 s, 20 s… até 15 min).</summary>
    public void RegistrarFalha(DateTimeOffset agora)
    {
        if (Ler() is not { } registro)
        {
            return;
        }

        var falhas = registro.Falhas + 1;
        var espera = falhas >= 3 ? TimeSpan.FromSeconds(Math.Min(5 * Math.Pow(2, falhas - 3), 900)) : TimeSpan.Zero;
        Gravar(registro with { Falhas = falhas, BloqueadoAte = espera > TimeSpan.Zero ? agora + espera : null });
    }

    public void ZerarFalhas()
    {
        if (Ler() is { Falhas: > 0 } registro)
        {
            Gravar(registro with { Falhas = 0, BloqueadoAte = null });
        }
    }

    public void Remover()
    {
        if (File.Exists(Arquivo))
        {
            File.Delete(Arquivo);
        }
    }

    private static byte[] Resumo(string pin, byte[] sal, int iteracoes) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), sal, iteracoes, HashAlgorithmName.SHA256, 32);

    private sealed record Registro(int Versao, string Sal, int Iteracoes, string Resumo, bool WindowsHello = false, int Falhas = 0,
        DateTimeOffset? BloqueadoAte = null);
}
