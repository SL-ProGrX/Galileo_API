using System.Security.Cryptography;
using System.Text;

namespace Galileo.BusinessLogic.Auth;

public sealed class TotpSecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] key;

    public TotpSecretProtector(string encodedKey)
    {
        key = Convert.FromBase64String(encodedKey);
        if (key.Length != 32)
            throw new ArgumentException("La clave de cifrado debe tener 32 bytes.", nameof(encodedKey));
    }

    public byte[] Protect(byte[] secret, int userId)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[secret.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, secret, ciphertext, tag, AssociatedData(userId));
        return [1, .. nonce, .. tag, .. ciphertext];
    }

    public byte[] Unprotect(byte[] value, int userId)
    {
        if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));
        if (value.Length < 1 + NonceSize + TagSize || value[0] != 1)
            throw new CryptographicException("La clave de autenticación cifrada no es válida.");

        var plaintext = new byte[value.Length - 1 - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(value.AsSpan(1, NonceSize), value.AsSpan(1 + NonceSize + TagSize),
            value.AsSpan(1 + NonceSize, TagSize), plaintext, AssociatedData(userId));
        return plaintext;
    }

    private static byte[] AssociatedData(int userId) => Encoding.UTF8.GetBytes($"ProGrX:TOTP:v1:{userId}");
}
