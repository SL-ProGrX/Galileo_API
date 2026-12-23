using System.Security.Cryptography;
using System.Text;
using Galileo.DataBaseTier.Auth;

namespace Galileo.BusinessLogic.Auth;

public sealed class AuthenticatorEmailChallenges
{
    public sealed class EmailStorage
    {
        public Dictionary<int, Challenge> Challenges { get; set; } = new();
        public Dictionary<int, EnrollmentGrant> Grants { get; set; } = new();
        public byte[] HashKey { get; set; } = RandomNumberGenerator.GetBytes(32);
    }

    public sealed record EnrollmentGrant(string SessionId, DateTime ExpiresUtc);
    public sealed record Challenge(string SessionId, byte[] CodeHash, DateTime ExpiresUtc,
        DateTime NextSendUtc, int Attempts, DateTime? LockedUntilUtc);
    public sealed record StartResult(string? Code, int? RetryAfterSeconds, DateTime? ExpiresUtc = null);

    private readonly Lock sync = new();
    private readonly EmailStorage memory = new();
    private readonly SqlSharedAuthState<EmailStorage>? sql;

    public AuthenticatorEmailChallenges() { }

    public AuthenticatorEmailChallenges(IConfiguration configuration)
    {
        if (string.Equals(configuration["SharedAuth:Store"], "Sql", StringComparison.OrdinalIgnoreCase))
            sql = new SqlSharedAuthState<EmailStorage>(configuration, "enrollment");
        else if (!string.IsNullOrWhiteSpace(configuration["SharedAuth:Store"]) &&
                 !string.Equals(configuration["SharedAuth:Store"], "Memory", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SharedAuth:Store debe ser Memory o Sql.");
    }

    private T Execute<T>(Func<EmailStorage, T> operation)
    {
        if (sql is not null) return sql.Execute(operation);
        lock (sync) return operation(memory);
    }

    public string? Start(int userId, string sessionId, DateTime utcNow)
        => StartWithWait(userId, sessionId, utcNow).Code;

    public StartResult StartWithWait(int userId, string sessionId, DateTime utcNow)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(sessionId)) return new StartResult(null, null);
        return Execute(state =>
        {
            var challenges = state.Challenges;
            var enrollmentGrants = state.Grants;
            var sessionHash = HashSession(sessionId);
            foreach (var expired in enrollmentGrants.Where(x => x.Value.ExpiresUtc <= utcNow).Select(x => x.Key).ToArray())
                enrollmentGrants.Remove(expired);
            foreach (var expired in challenges.Where(x => x.Value.Attempts == 0 &&
                         x.Value.ExpiresUtc <= utcNow && x.Value.NextSendUtc <= utcNow &&
                         !(x.Value.LockedUntilUtc > utcNow)).Select(x => x.Key).ToArray())
                challenges.Remove(expired);
            challenges.TryGetValue(userId, out var old);
            enrollmentGrants.TryGetValue(userId, out var grant);
            var availableAt = GetAvailableAt(grant, old, sessionHash, utcNow);
            if (availableAt > utcNow)
                return new StartResult(null, (int)Math.Ceiling((availableAt - utcNow).TotalSeconds));

            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
            challenges[userId] = new Challenge(sessionHash, Hash(state.HashKey, userId, sessionId, code),
                utcNow.AddMinutes(5), utcNow.AddMinutes(2), old?.Attempts ?? 0, null);
            return new StartResult(code, null, challenges[userId].ExpiresUtc);
        });
    }

    public void ReleaseFailedSend(int userId, string sessionId, string code, DateTime expiresUtc, DateTime utcNow)
    {
        Execute(state =>
        {
            if (state.Challenges.TryGetValue(userId, out var challenge) &&
                challenge.ExpiresUtc == expiresUtc && !(challenge.LockedUntilUtc > utcNow) &&
                string.Equals(challenge.SessionId, HashSession(sessionId), StringComparison.Ordinal) &&
                CryptographicOperations.FixedTimeEquals(challenge.CodeHash, Hash(state.HashKey, userId, sessionId, code)))
                state.Challenges[userId] = challenge with { ExpiresUtc = utcNow, NextSendUtc = utcNow };
            return true;
        });
    }

    private static DateTime GetAvailableAt(EnrollmentGrant? grant, Challenge? challenge, string sessionHash, DateTime utcNow)
    {
        var availableAt = utcNow;
        if (grant is not null && grant.ExpiresUtc > availableAt &&
            !string.Equals(grant.SessionId, sessionHash, StringComparison.Ordinal))
            availableAt = grant.ExpiresUtc;
        if (challenge is null) return availableAt;

        if (challenge.LockedUntilUtc is DateTime lockedUntil && lockedUntil > availableAt) availableAt = lockedUntil;
        if (challenge.NextSendUtc > availableAt) availableAt = challenge.NextSendUtc;
        if (challenge.ExpiresUtc > availableAt && !string.Equals(challenge.SessionId, sessionHash, StringComparison.Ordinal))
            availableAt = challenge.ExpiresUtc;
        return availableAt;
    }

    public bool Verify(int userId, string sessionId, string code, DateTime utcNow)
    {
        return Execute(state =>
        {
            var challenges = state.Challenges;
            var enrollmentGrants = state.Grants;
            if (!challenges.TryGetValue(userId, out var challenge) || challenge.LockedUntilUtc > utcNow ||
                challenge.ExpiresUtc <= utcNow || !string.Equals(challenge.SessionId, HashSession(sessionId), StringComparison.Ordinal))
                return false;

            var valid = code.Length == 6 && code.All(c => c is >= '0' and <= '9') &&
                CryptographicOperations.FixedTimeEquals(challenge.CodeHash, Hash(state.HashKey, userId, sessionId, code));
            if (valid)
            {
                challenges.Remove(userId);
                enrollmentGrants[userId] = new EnrollmentGrant(HashSession(sessionId), utcNow.AddMinutes(5));
                return true;
            }

            var attempts = challenge.Attempts + 1;
            challenges[userId] = challenge with
            {
                Attempts = attempts >= 5 ? 0 : attempts,
                LockedUntilUtc = attempts >= 5 ? utcNow.AddMinutes(15) : null,
            };
            return false;
        });
    }

    public bool CanConfirm(int userId, string sessionId, DateTime utcNow)
    {
        return Execute(state => state.Grants.TryGetValue(userId, out var grant) && grant.ExpiresUtc > utcNow &&
            string.Equals(grant.SessionId, HashSession(sessionId), StringComparison.Ordinal));
    }

    public void RevokeGrant(int userId)
    {
        Execute(state => state.Grants.Remove(userId));
    }

    public void Clear(int userId)
    {
        Execute(state =>
        {
            state.Challenges.Remove(userId);
            state.Grants.Remove(userId);
            return true;
        });
    }

    private static byte[] Hash(byte[] key, int userId, string sessionId, string code) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{userId}:{sessionId}:{code}"));

    private static string HashSession(string sessionId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId)));
}
