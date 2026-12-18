using System.Security.Cryptography;
using System.Text;

namespace Galileo.BusinessLogic.Auth;

public sealed class AuthenticatorEmailChallenges
{
    private readonly Lock sync = new();
    private readonly Dictionary<int, Challenge> challenges = new();
    private readonly Dictionary<int, (string SessionId, DateTime ExpiresUtc)> enrollmentGrants = new();
    private readonly byte[] hashKey = RandomNumberGenerator.GetBytes(32);

    public string? Start(int userId, string sessionId, DateTime utcNow)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(sessionId)) return null;
        lock (sync)
        {
            if (enrollmentGrants.TryGetValue(userId, out var grant) && grant.ExpiresUtc > utcNow &&
                !string.Equals(grant.SessionId, sessionId, StringComparison.Ordinal)) return null;
            if (challenges.TryGetValue(userId, out var old) && old is not null &&
                (old.LockedUntilUtc > utcNow || old.NextSendUtc > utcNow ||
                 (old.ExpiresUtc > utcNow && !string.Equals(old.SessionId, sessionId, StringComparison.Ordinal)))) return null;

            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
            challenges[userId] = new Challenge(sessionId, Hash(userId, sessionId, code),
                utcNow.AddMinutes(5), utcNow.AddMinutes(2), old?.Attempts ?? 0, null);
            return code;
        }
    }

    public bool Verify(int userId, string sessionId, string code, DateTime utcNow)
    {
        lock (sync)
        {
            if (!challenges.TryGetValue(userId, out var challenge) || challenge.LockedUntilUtc > utcNow ||
                challenge.ExpiresUtc <= utcNow || !string.Equals(challenge.SessionId, sessionId, StringComparison.Ordinal))
                return false;

            var valid = code.Length == 6 && code.All(c => c is >= '0' and <= '9') &&
                CryptographicOperations.FixedTimeEquals(challenge.CodeHash, Hash(userId, sessionId, code));
            if (valid)
            {
                challenges.Remove(userId);
                enrollmentGrants[userId] = (sessionId, utcNow.AddMinutes(5));
                return true;
            }

            var attempts = challenge.Attempts + 1;
            challenges[userId] = challenge with
            {
                Attempts = attempts >= 5 ? 0 : attempts,
                LockedUntilUtc = attempts >= 5 ? utcNow.AddMinutes(15) : null,
            };
            return false;
        }
    }

    public bool CanConfirm(int userId, string sessionId, DateTime utcNow)
    {
        lock (sync)
        {
            return enrollmentGrants.TryGetValue(userId, out var grant) && grant.ExpiresUtc > utcNow &&
                string.Equals(grant.SessionId, sessionId, StringComparison.Ordinal);
        }
    }

    public void RevokeGrant(int userId)
    {
        lock (sync) enrollmentGrants.Remove(userId);
    }

    public void Clear(int userId)
    {
        lock (sync)
        {
            challenges.Remove(userId);
            enrollmentGrants.Remove(userId);
        }
    }

    private byte[] Hash(int userId, string sessionId, string code) =>
        HMACSHA256.HashData(hashKey, Encoding.UTF8.GetBytes($"{userId}:{sessionId}:{code}"));

    private sealed record Challenge(string SessionId, byte[] CodeHash, DateTime ExpiresUtc,
        DateTime NextSendUtc, int Attempts, DateTime? LockedUntilUtc);
}
