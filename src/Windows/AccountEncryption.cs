using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LinguaBridge;

/// <summary>Encrypts data for the current Windows account (DPAPI).</summary>
internal static class AccountEncryption
{
    const uint NoPrompt = 1;

    internal static byte[] Protect(byte[] data, byte[] entropy) => Transform(data, entropy, protect: true);

    internal static byte[] Unprotect(byte[] data, byte[] entropy) => Transform(data, entropy, protect: false);

    static unsafe byte[] Transform(byte[] data, byte[] entropy, bool protect)
    {
        fixed (byte* dataStart = data, entropyStart = entropy)
        {
            var input = new Blob { Length = data.Length, Data = (nint)dataStart };
            var salt = new Blob { Length = entropy.Length, Data = (nint)entropyStart };
            Blob output;
            var succeeded = protect
                ? CryptProtectData(ref input, 0, ref salt, 0, 0, NoPrompt, out output)
                : CryptUnprotectData(ref input, 0, ref salt, 0, 0, NoPrompt, out output);
            if (!succeeded) throw new CryptographicException();
            try { return new ReadOnlySpan<byte>((void*)output.Data, output.Length).ToArray(); }
            finally { LocalFree(output.Data); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blob
    {
        public int Length;
        public nint Data;
    }

    [DllImport("crypt32.dll")]
    static extern bool CryptProtectData(ref Blob data, nint description, ref Blob entropy, nint reserved, nint prompt, uint flags, out Blob result);

    [DllImport("crypt32.dll")]
    static extern bool CryptUnprotectData(ref Blob data, nint description, ref Blob entropy, nint reserved, nint prompt, uint flags, out Blob result);

    [DllImport("kernel32.dll")]
    static extern nint LocalFree(nint buffer);
}
