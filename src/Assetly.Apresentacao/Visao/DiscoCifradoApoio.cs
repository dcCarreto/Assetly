using System.IO;

namespace Assetly.Apresentacao.Visao;

/// <summary>Situação da criptografia de disco do Windows (BitLocker ou criptografia do dispositivo) no disco dos dados, lida
/// pela propriedade do Explorer — sem precisar de administrador.</summary>
internal static class DiscoCifradoApoio
{
    /// <summary>Verdadeiro = ligada; falso = desligada; nulo = não deu para saber (disco sem suporte, edição sem BitLocker...).</summary>
    internal static bool? Ligado(string pasta)
    {
        try
        {
            var unidade = Path.GetPathRoot(Path.GetFullPath(pasta));
            if (string.IsNullOrEmpty(unidade) || Type.GetTypeFromProgID("Shell.Application") is not { } tipo)
            {
                return null;
            }

            dynamic shell = Activator.CreateInstance(tipo)!;
            var valor = shell.NameSpace(unidade).Self.ExtendedProperty("System.Volume.BitLockerProtection");
            return valor is null ? null : (int)valor switch
            {
                1 or 3 or 5 or 6 => true,
                2 => false,
                _ => null
            };
        }
        catch (Exception excecao) when (excecao is not OutOfMemoryException)
        {
            return null;
        }
    }
}
