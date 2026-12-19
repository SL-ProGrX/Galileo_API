using System.Security.Cryptography;
using Galileo.BusinessLogic.Auth;
using Xunit;

namespace Galileo_API.Tests;

public class TotpSecretProtectorTests
{
    [Fact]
    public void RoundTripsAndBindsSecretToUser()
    {
        var protector = new TotpSecretProtector(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        var secret = RandomNumberGenerator.GetBytes(20);
        var encrypted = protector.Protect(secret, 42);

        Assert.Equal(secret, protector.Unprotect(encrypted, 42));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(encrypted, 43));
        encrypted[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(encrypted, 42));
    }
}
