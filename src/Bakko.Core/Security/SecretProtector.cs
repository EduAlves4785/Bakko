using System.Security.Cryptography;
using System.Text;

namespace Bakko.Core.Security;

/// <summary>
/// Criptografa senhas com o DPAPI do Windows no escopo da máquina,
/// para que o serviço (LocalSystem) consiga ler o que o usuário cadastrou.
/// </summary>
public static class SecretProtector
{
    private static readonly byte[] Entropy = "Bakko.Secrets.v1"u8.ToArray();

    public static string Protect(string plainText)
    {
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.LocalMachine);
        return Convert.ToBase64String(bytes);
    }

    public static string Unprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted))
            return "";

        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), Entropy, DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // Senha gravada em outra máquina: o usuário precisa informá-la de novo.
            return "";
        }
    }
}
