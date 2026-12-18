using System.Text;

namespace Galileo.BusinessLogic.Auth;

public static class TotpProvisioning
{
    public static (string Secret, string Uri) Create(byte[] data, string username)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var result = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(alphabet[(buffer >> bits) & 31]);
            }
        }
        if (bits > 0) result.Append(alphabet[(buffer << (5 - bits)) & 31]);
        var secret = result.ToString();
        var label = System.Uri.EscapeDataString($"ProGrX:{username}");
        return (secret, $"otpauth://totp/{label}?secret={secret}&issuer=ProGrX&algorithm=SHA1&digits=6&period=30");
    }
}
