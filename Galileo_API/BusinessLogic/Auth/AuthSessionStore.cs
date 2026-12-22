using System.Security.Cryptography;
using System.Text;
using Galileo.Models.Auth;
using Galileo.DataBaseTier.Auth;

namespace Galileo.BusinessLogic.Auth;

/// <summary>
/// Stores pre-authentication challenges in process memory. Authenticated sessions use
/// process memory by default or SQL when AuthSessions:Store is explicitly set to Sql.
/// </summary>
public sealed class AuthSessionStore
{
    private const string Unidentified = "No identificado";

    private readonly SqlAuthSessionRepository? _sql;
    private readonly SqlSharedAuthState<ChallengeStorage>? _challengeSql;
    private readonly Lock _sync = new();
    private readonly Dictionary<string, SessionState> _sessionsByRefreshHash = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChallengeState> _challengesByHash = new(StringComparer.Ordinal);
    private readonly HashSet<string> _revokedSessionIds = new(StringComparer.Ordinal);

    public AuthSessionStore() { }

    public AuthSessionStore(IConfiguration configuration)
    {
        if (string.Equals(configuration["SharedAuth:Store"], "Sql", StringComparison.OrdinalIgnoreCase))
            _challengeSql = new SqlSharedAuthState<ChallengeStorage>(configuration, "login");
        else if (!string.IsNullOrWhiteSpace(configuration["SharedAuth:Store"]) &&
                 !string.Equals(configuration["SharedAuth:Store"], "Memory", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SharedAuth:Store debe ser Memory o Sql.");
        var provider = configuration["AuthSessions:Store"];
        if (string.IsNullOrWhiteSpace(provider) ||
            string.Equals(provider, "Memory", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!string.Equals(provider, "Sql", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("AuthSessions:Store debe ser Memory o Sql.");
        }

        _sql = new SqlAuthSessionRepository(configuration);
    }

    public SessionState CreateSession(
        AuthUserDto user,
        string application,
        TimeSpan lifetime,
        string authenticationMethod,
        AuthSessionClientInfo? clientInfo = null)
    {
        var now = DateTime.UtcNow;
        var session = new SessionState(
            Guid.NewGuid().ToString("N"),
            user,
            application,
            now.Add(lifetime),
            CreateOpaqueToken(),
            authenticationMethod)
        {
            BrowserName = clientInfo?.BrowserName ?? Unidentified,
            BrowserVersion = clientInfo?.BrowserVersion,
            OperatingSystem = clientInfo?.OperatingSystem ?? Unidentified,
            OperatingSystemVersion = clientInfo?.OperatingSystemVersion,
            DeviceType = clientInfo?.DeviceType ?? Unidentified,
            ClientIpAddress = clientInfo?.ClientIpAddress,
        };

        if (_sql is not null)
        {
            _sql.Create(session, Hash(session.RefreshToken));
            return session;
        }

        lock (_sync)
        {
            _sessionsByRefreshHash[Hash(session.RefreshToken)] = session;
        }

        return session;
    }

    public bool TryRotateRefreshToken(
        string rawRefreshToken,
        string application,
        out SessionState session,
        out string replacementRefreshToken)
    {
        session = default!;
        replacementRefreshToken = string.Empty;
        var hash = Hash(rawRefreshToken);

        if (_sql is not null)
        {
            replacementRefreshToken = CreateOpaqueToken();
            if (!_sql.TryRotate(hash, Hash(replacementRefreshToken), application, out var persisted))
            {
                replacementRefreshToken = string.Empty;
                return false;
            }

            session = persisted with { RefreshToken = replacementRefreshToken };
            return true;
        }

        lock (_sync)
        {
            if (!_sessionsByRefreshHash.TryGetValue(hash, out var current))
            {
                return false;
            }

            if (current.Used || current.Revoked || current.ExpiresAtUtc <= DateTime.UtcNow ||
                !string.Equals(current.Application, application, StringComparison.OrdinalIgnoreCase))
            {
                current.Revoked = true;
                _revokedSessionIds.Add(current.SessionId);
                return false;
            }

            current.Used = true;
            replacementRefreshToken = CreateOpaqueToken();
            var replacement = current with { RefreshToken = replacementRefreshToken, Used = false };
            _sessionsByRefreshHash[Hash(replacementRefreshToken)] = replacement;
            session = replacement;
            return true;
        }
    }

    public void Revoke(string rawRefreshToken)
    {
        if (_sql is not null)
        {
            _sql.Revoke(Hash(rawRefreshToken), AuthSessionEndReasons.Logout);
            return;
        }

        lock (_sync)
        {
            if (_sessionsByRefreshHash.TryGetValue(Hash(rawRefreshToken), out var session))
            {
                session.Revoked = true;
                session.RevocationReason = AuthSessionEndReasons.Logout;
                _revokedSessionIds.Add(session.SessionId);
            }
        }
    }

    public AuthSessionStatusDto GetStatusByRefreshToken(string rawRefreshToken, string application)
    {
        var hash = Hash(rawRefreshToken);
        if (_sql is not null)
        {
            return _sql.GetStatusByRefreshHash(hash, application);
        }

        lock (_sync)
        {
            if (!_sessionsByRefreshHash.TryGetValue(hash, out var session) ||
                !string.Equals(session.Application, application, StringComparison.OrdinalIgnoreCase))
            {
                return new AuthSessionStatusDto
                {
                    Status = "ended",
                    Reason = AuthSessionEndReasons.SessionNotFound,
                };
            }

            string? reason = null;
            if (session.Revoked)
            {
                reason = session.RevocationReason ?? "revoked";
            }
            else if (session.ExpiresAtUtc <= DateTime.UtcNow)
            {
                reason = AuthSessionEndReasons.RefreshExpired;
            }

            return new AuthSessionStatusDto
            {
                Status = reason is null ? "active" : "ended",
                Reason = reason,
            };
        }
    }

    public bool RecordActivity(string sessionId, string application)
    {
        if (_sql is not null)
        {
            return _sql.RecordActivity(sessionId, application);
        }

        return IsSessionActive(sessionId);
    }

    public IReadOnlyList<UserSessionDto> ListActiveForUser(int userId, string currentSessionId, string application)
    {
        if (_sql is null)
        {
            throw new InvalidOperationException("La consulta de sesiones requiere AuthSessions:Store=Sql.");
        }
        return _sql.ListActiveForUser(userId, currentSessionId, application);
    }

    public bool RevokeForUser(int userId, string sessionId, string application)
    {
        if (_sql is null)
        {
            throw new InvalidOperationException("La revocación de sesiones requiere AuthSessions:Store=Sql.");
        }
        return _sql.RevokeForUser(userId, sessionId, application);
    }

    public AdminSessionPageDto ListAllSessions(AdminSessionQueryDto query, string currentSessionId)
    {
        if (_sql is null)
        {
            throw new InvalidOperationException("El control global de sesiones requiere AuthSessions:Store=Sql.");
        }
        return _sql.ListAllSessions(query, currentSessionId);
    }

    public AdminSessionRevokeResult RevokeAllSession(
        string sessionId,
        string application,
        int adminUserId,
        string adminUserName,
        string reason)
    {
        if (_sql is null)
        {
            throw new InvalidOperationException("El control global de sesiones requiere AuthSessions:Store=Sql.");
        }
        return _sql.RevokeAllSession(sessionId, application, adminUserId, adminUserName, reason);
    }

    public bool IsSessionActive(string sessionId)
    {
        if (_sql is not null)
        {
            return _sql.IsActive(sessionId);
        }

        lock (_sync)
        {
            return !_revokedSessionIds.Contains(sessionId) &&
                _sessionsByRefreshHash.Values.Any(session =>
                    session.SessionId == sessionId &&
                    !session.Revoked &&
                    session.ExpiresAtUtc > DateTime.UtcNow);
        }
    }

    public sealed class ChallengeStorage
    {
        public Dictionary<string, ChallengeState> Items { get; set; } = new(StringComparer.Ordinal);
    }

    private T WithChallenges<T>(Func<Dictionary<string, ChallengeState>, T> operation)
    {
        if (_challengeSql is not null)
            return _challengeSql.Execute(state => operation(state.Items));
        lock (_sync) return operation(_challengesByHash);
    }

    private static bool FindChallenge(Dictionary<string, ChallengeState> items, string token, string application,
        out ChallengeState challenge)
    {
        if (items.TryGetValue(Hash(token), out challenge!) && !challenge.Consumed &&
            challenge.ExpiresAtUtc > DateTime.UtcNow &&
            string.Equals(challenge.Application, application, StringComparison.OrdinalIgnoreCase)) return true;
        challenge = default!;
        return false;
    }

    public ChallengeState CreateChallenge(AuthUserDto user, string application,
        IReadOnlyCollection<string> methods, string purpose = "mfa")
    {
        var challenge = new ChallengeState(CreateOpaqueToken(), user, application, methods,
            DateTime.UtcNow.AddMinutes(5), purpose);
        return WithChallenges(items =>
        {
            foreach (var key in items.Where(x => x.Value.ExpiresAtUtc <= DateTime.UtcNow || x.Value.Consumed)
                         .Select(x => x.Key).ToArray()) items.Remove(key);
            items[Hash(challenge.Token)] = challenge with { Token = string.Empty };
            return challenge;
        });
    }

    public bool TryGetChallenge(string token, string application, out ChallengeState challenge)
    {
        var result = WithChallenges(items => FindChallenge(items, token, application, out var value)
            ? value with { Token = token } : null);
        challenge = result!;
        return result is not null;
    }

    public bool TryConsumeChallenge(string token, string application, out ChallengeState challenge)
    {
        var result = WithChallenges(items =>
        {
            if (!FindChallenge(items, token, application, out var value)) return null;
            value.Consumed = true;
            return value with { Token = token };
        });
        challenge = result!;
        return result is not null;
    }

    public bool RegisterChallengeFailure(string token, string application)
    {
        return WithChallenges(items =>
        {
            if (!FindChallenge(items, token, application, out var value)) return false;
            value.Attempts++;
            if (value.Attempts >= 5) value.Consumed = true;
            return true;
        });
    }

    public bool TryStartMfaResend(string token, string application, out int retryAfterSeconds)
    {
        var result = WithChallenges(items =>
        {
            if (!FindChallenge(items, token, application, out var value)) return (Allowed: false, Retry: 0);
            if (value.MfaResendInProgress) return (Allowed: false, Retry: 120);
            var remaining = value.NextMfaResendAtUtc - DateTime.UtcNow;
            if (remaining > TimeSpan.Zero) return (Allowed: false, Retry: (int)Math.Ceiling(remaining.TotalSeconds));
            value.MfaResendInProgress = true;
            return (Allowed: true, Retry: 0);
        });
        retryAfterSeconds = result.Retry;
        return result.Allowed;
    }

    public void CompleteMfaResend(string token, string application, bool succeeded)
    {
        WithChallenges(items =>
        {
            if (!FindChallenge(items, token, application, out var value)) return false;
            value.MfaResendInProgress = false;
            if (succeeded) value.NextMfaResendAtUtc = DateTime.UtcNow.AddMinutes(2);
            return true;
        });
    }

    private static string CreateOpaqueToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static string Hash(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty)));
    }

    public sealed record SessionState(
        string SessionId,
        AuthUserDto User,
        string Application,
        DateTime ExpiresAtUtc,
        string RefreshToken,
        string AuthenticationMethod)
    {
        public bool Used { get; set; }
        public bool Revoked { get; set; }
        public string? RevocationReason { get; set; }
        public string BrowserName { get; init; } = Unidentified;
        public string? BrowserVersion { get; init; }
        public string OperatingSystem { get; init; } = Unidentified;
        public string? OperatingSystemVersion { get; init; }
        public string DeviceType { get; init; } = Unidentified;
        public string? ClientIpAddress { get; init; }
    }

    public sealed record ChallengeState(
        string Token,
        AuthUserDto User,
        string Application,
        IReadOnlyCollection<string> Methods,
        DateTime ExpiresAtUtc,
        string Purpose)
    {
        public bool Consumed { get; set; }
        public int Attempts { get; set; }
        public DateTime NextMfaResendAtUtc { get; set; } = DateTime.UtcNow.AddMinutes(2);
        public bool MfaResendInProgress { get; set; }
    }
}
