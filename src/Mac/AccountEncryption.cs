using System.Security.Cryptography;

namespace LinguaBridge;

/// <summary>
/// Encrypts data for the current macOS account. The key lies in its login keychain. Apple's own command line tool reads and
/// writes it there, because the keychain would otherwise ask the user again after every update of this program.
/// </summary>
internal static class AccountEncryption
{
    const string Keychain = "/usr/bin/security", Service = "LinguaBridge";
    const int KeySize = 32, NonceSize = 12, TagSize = 16, NotFound = 44;
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(10), Pause = TimeSpan.FromMinutes(1);

    static readonly Lock reading = new();
    static byte[]? key;
    static DateTime nextAttempt;

    /// <summary>The result begins with a random number and a checksum.</summary>
    internal static byte[] Protect(byte[] data, byte[] entropy)
    {
        var result = new byte[NonceSize + TagSize + data.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(Key(), TagSize);
        cipher.Encrypt(nonce, data, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize), entropy);
        return result;
    }

    internal static byte[] Unprotect(byte[] data, byte[] entropy)
    {
        var result = new byte[data.Length - NonceSize - TagSize];
        using var cipher = new AesGcm(Key(), TagSize);
        cipher.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), result, entropy);
        return result;
    }

    static byte[] Key()
    {
        lock (reading)
        {
            if (key != null) return key;
            // A keychain that is locked stays so for a while. Not every message should wait for it.
            if (DateTime.UtcNow < nextAttempt) throw new CryptographicException();
            try { return key = Find() ?? Create(); }
            catch
            {
                nextAttempt = DateTime.UtcNow + Pause;
                throw;
            }
        }
    }

    /// <summary>Null only if there is certainly no key. A keychain that is locked must never lead to another one.</summary>
    static byte[]? Find()
    {
        var (code, output) = SystemTool.Run(Keychain, ["find-generic-password", "-s", Service, "-a", Environment.UserName, "-w"], limit: Limit);
        if (code == NotFound) return null;
        return code == 0 && output.Trim() is { Length: KeySize * 2 } text ? Convert.FromHexString(text) : throw new CryptographicException();
    }

    /// <summary>The key does not become a part of the command line, which others can see. If another process is faster, its key counts.</summary>
    static byte[] Create()
    {
        var text = Convert.ToHexString(RandomNumberGenerator.GetBytes(KeySize));
        SystemTool.Run(Keychain, ["-i"], $"add-generic-password -s \"{Service}\" -a \"{Environment.UserName}\" -w \"{text}\"\n", Limit);
        return Find() ?? throw new CryptographicException();
    }
}
