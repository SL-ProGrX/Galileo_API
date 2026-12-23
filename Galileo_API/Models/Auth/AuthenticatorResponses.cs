using System.Text.Json.Serialization;

namespace Galileo.Models.Auth;

public sealed record AuthenticatorStatusResponse(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("enrolled")] bool Enrolled);

public sealed record AuthenticatorUserStatusResponse(
    [property: JsonPropertyName("enrolled")] bool Enrolled);

public sealed record AuthenticatorEnrollmentResponse(
    [property: JsonPropertyName("secret")] string Secret,
    [property: JsonPropertyName("uri")] string Uri);
