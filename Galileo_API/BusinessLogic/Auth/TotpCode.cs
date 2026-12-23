using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Galileo.BusinessLogic.Auth;

public static class TotpCode
{
    public const int PeriodSeconds = 30;

    public static long? Verify(byte[] secret, string code, DateTimeOffset now, long? lastAcceptedStep)
    {
        if (secret.Length < 20 || code.Length != 6 || code.Any(c => c < '0' || c > '9'))
            return null;

        var currentStep = now.ToUnixTimeSeconds() / PeriodSeconds;
        for (var offset = -1; offset <= 1; offset++)
        {
            var step = currentStep + offset;
            if (step < 0 || (lastAcceptedStep.HasValue && step <= lastAcceptedStep.Value))
                continue;

            var expected = Generate(secret, step, 6);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes(expected)))
                return step;
        }

        return null;
    }

    public static string Generate(byte[] secret, long step, int digits = 6)
    {
        if (secret.Length < 20) throw new ArgumentException("La clave debe tener al menos 20 bytes.", nameof(secret));
        if (step < 0) throw new ArgumentOutOfRangeException(nameof(step));
        if (digits != 6 && digits != 8) throw new ArgumentOutOfRangeException(nameof(digits));

        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        // TOTP usa HMAC-SHA1 por compatibilidad con aplicaciones autenticadoras (RFC 6238).
        // Revisar esta excepción antes de cambiar el algoritmo: las vinculaciones existentes deben seguir funcionando.
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0f;
        var binary = BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7fffffff;
        var value = binary % (digits == 6 ? 1_000_000u : 100_000_000u);
        return value.ToString(digits == 6 ? "D6" : "D8", CultureInfo.InvariantCulture);
    }
}
