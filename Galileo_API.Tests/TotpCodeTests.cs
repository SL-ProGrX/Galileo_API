using System.Text;
using Galileo.BusinessLogic.Auth;
using Xunit;

namespace Galileo_API.Tests;

public class TotpCodeTests
{
    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void MatchesRfc6238Vectors(long seconds, string expected)
    {
        Assert.Equal(expected, TotpCode.Generate(Secret, seconds / TotpCode.PeriodSeconds, 8));
    }

    [Fact]
    public void AcceptsAdjacentTimeStepAndRejectsReplay()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(90);
        var code = TotpCode.Generate(Secret, 2);
        Assert.Equal(2, TotpCode.Verify(Secret, code, now, null));
        Assert.Null(TotpCode.Verify(Secret, code, now, 2));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void RejectsInvalidCodes(string code)
    {
        Assert.Null(TotpCode.Verify(Secret, code, DateTimeOffset.FromUnixTimeSeconds(90), null));
    }

    [Fact]
    public void ProvisioningProducesAnAuthenticatorCompatibleUri()
    {
        var provision = TotpProvisioning.Create(Secret, "usuario prueba");
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", provision.Secret);
        Assert.Contains("ProGrX%3Ausuario%20prueba", provision.Uri);
        Assert.Contains($"secret={provision.Secret}", provision.Uri);
        Assert.Contains("digits=6&period=30", provision.Uri);
    }
}
