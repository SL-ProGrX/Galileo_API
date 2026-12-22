using Dapper;
using Galileo.BusinessLogic.Auth;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;

namespace Galileo.DataBaseTier.Auth;

public sealed class AuthenticatorRepository
{
    private const string DefaultConnectionName = "DefaultConnString";
    private readonly IConfiguration configuration;

    public AuthenticatorRepository(IConfiguration configuration)
    {
        this.configuration = configuration;
    }

    public bool IsEnrolled(int userId)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM dbo.PGX_Authenticator WHERE UserID = @userId AND SecretEncrypted IS NOT NULL AND ConfirmedAtUtc IS NOT NULL",
            new { userId }) == 1;
    }

    public bool AppPermitida()
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.QuerySingle<bool?>("SELECT APP_HABILITADA FROM dbo.US_PARAMETROS")
            ?? throw new InvalidOperationException("La configuración de autenticación por app no es válida.");
    }

    public async Task<string?> ObtenerCorreoAsync(int userId, string username)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return await connection.QuerySingleOrDefaultAsync<string>(
            "SELECT EMAIL FROM dbo.US_USUARIOS WHERE UserID = @userId AND USUARIO = @username",
            new { userId, username });
    }

    public bool Reset(int userId, string actor)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var username = connection.QuerySingleOrDefault<string>(
            "SELECT USUARIO FROM dbo.US_USUARIOS WHERE UserID = @userId", new { userId }, transaction);
        if (string.IsNullOrWhiteSpace(username)) return false;
        var updated = connection.QuerySingle<int>("""
            DECLARE @Actualizados TABLE (Marca int NOT NULL);
            UPDATE dbo.PGX_Authenticator
            SET SecretEncrypted = NULL, PendingSecretEncrypted = NULL, PendingExpiresUtc = NULL,
                ConfirmedAtUtc = NULL, LastAcceptedStep = NULL, FailedAttempts = 0,
                LockedUntilUtc = NULL, RecoveryRequired = 1, ModifiedAtUtc = SYSUTCDATETIME()
            OUTPUT 1 INTO @Actualizados
            WHERE UserID = @userId AND (SecretEncrypted IS NOT NULL OR PendingSecretEncrypted IS NOT NULL);
            SELECT COUNT(*) FROM @Actualizados;
            """, new { userId }, transaction);
        if (updated == 0) return false;
        connection.Execute("""
            INSERT INTO dbo.US_Bitacora (Cod_Empresa, Usuario, Fecha_Hora, Modulo, Movimiento, Detalle, APP_NOMBRE)
            VALUES (0, @actor, GETDATE(), '13', 'MODIFICA - WEB', @detail, 'ProGrX_WEB')
            """, new { actor, detail = $"Restablecimiento de aplicación autenticadora del usuario: {username}" }, transaction);
        transaction.Commit();
        return true;
    }

    public bool UseForSSecurityPilot(int userId)
    {
        if (!configuration.GetValue<bool>("Authenticator:SSecurityPilot")) return false;
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.ExecuteScalar<int>("""
            SELECT COUNT(*) FROM dbo.PGX_Authenticator A CROSS JOIN dbo.US_PARAMETROS P
            WHERE A.UserID = @userId AND A.SecretEncrypted IS NOT NULL AND A.ConfirmedAtUtc IS NOT NULL
              AND ISNULL(P.TFA_IND, 0) = 0
            """, new { userId }) == 1;
    }

    public bool RequiresEmailAfterReset(int userId)
    {
        if (!configuration.GetValue<bool>("Authenticator:SSecurityPilot")) return false;
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.ExecuteScalar<int>("""
            SELECT COUNT(*) FROM dbo.PGX_Authenticator A CROSS JOIN dbo.US_PARAMETROS P
            WHERE A.UserID = @userId AND A.RecoveryRequired = 1 AND ISNULL(P.TFA_IND, 0) = 0
            """, new { userId }) == 1;
    }

    public byte[] BeginEnrollment(int userId)
    {
        var protector = CreateProtector();
        var secret = RandomNumberGenerator.GetBytes(20);
        try
        {
            var encrypted = protector.Protect(secret, userId);
            using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var existing = connection.QuerySingleOrDefault<AuthenticatorRecord>("""
                SELECT SecretEncrypted, LastAcceptedStep, FailedAttempts, LockedUntilUtc
                FROM dbo.PGX_Authenticator WITH (UPDLOCK, HOLDLOCK) WHERE UserID = @userId
                """, new { userId }, transaction);
            if (existing?.SecretEncrypted is not null)
                throw new InvalidOperationException("La aplicación autenticadora ya está vinculada.");
            if (existing?.LockedUntilUtc is DateTime lockedUntil && lockedUntil > DateTime.UtcNow)
                throw new AuthenticatorEnrollmentLockedException(lockedUntil);

            if (existing is null)
                connection.Execute("""
                    INSERT INTO dbo.PGX_Authenticator (UserID, PendingSecretEncrypted, PendingExpiresUtc)
                    VALUES (@userId, @encrypted, DATEADD(minute, 5, SYSUTCDATETIME()))
                    """, new { userId, encrypted }, transaction);
            else
                connection.Execute("""
                    UPDATE dbo.PGX_Authenticator SET PendingSecretEncrypted = @encrypted,
                        PendingExpiresUtc = DATEADD(minute, 5, SYSUTCDATETIME()), ModifiedAtUtc = SYSUTCDATETIME()
                    WHERE UserID = @userId
                    """, new { userId, encrypted }, transaction);
            transaction.Commit();
            return secret;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(secret);
            throw;
        }
    }

    public AuthenticatorEnrollmentVerification ConfirmEnrollment(int userId, string code, Func<bool>? consumeChallenge = null)
    {
        var protector = CreateProtector();
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var row = connection.QuerySingleOrDefault<AuthenticatorRecord>("""
            SELECT SecretEncrypted, PendingSecretEncrypted, PendingExpiresUtc, LockedUntilUtc, FailedAttempts
            FROM dbo.PGX_Authenticator WITH (UPDLOCK, HOLDLOCK) WHERE UserID = @userId
            """, new { userId }, transaction);
        var now = DateTime.UtcNow;
        if (row?.LockedUntilUtc > now)
            return new(false, row.LockedUntilUtc);
        if (row?.PendingSecretEncrypted is null || row.SecretEncrypted is not null ||
            row.PendingExpiresUtc <= now || row.PendingExpiresUtc is null)
            return new(false, null);

        var secret = protector.Unprotect(row.PendingSecretEncrypted, userId);
        long? step;
        try
        {
            step = TotpCode.Verify(secret, code, new DateTimeOffset(now), null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        DateTime? lockedUntil = null;
        if (step.HasValue)
        {
            if (consumeChallenge is not null && !consumeChallenge())
                return new(false, null, true);
            connection.Execute("""
                UPDATE dbo.PGX_Authenticator SET SecretEncrypted = PendingSecretEncrypted,
                    PendingSecretEncrypted = NULL, PendingExpiresUtc = NULL, ConfirmedAtUtc = SYSUTCDATETIME(),
                    LastAcceptedStep = @step, FailedAttempts = 0, LockedUntilUtc = NULL,
                    RecoveryRequired = 0, ModifiedAtUtc = SYSUTCDATETIME()
                WHERE UserID = @userId
                """, new { userId, step }, transaction);
            var logged = connection.QuerySingle<int>("""
                DECLARE @Registrados TABLE (Marca int NOT NULL);
                INSERT INTO dbo.US_Bitacora (Cod_Empresa, Usuario, Fecha_Hora, Modulo, Movimiento, Detalle, APP_NOMBRE)
                OUTPUT 1 INTO @Registrados
                SELECT 0, USUARIO, GETDATE(), '13', 'MODIFICA - WEB',
                    'Vinculación de aplicación autenticadora', 'ProGrX_WEB'
                FROM dbo.US_USUARIOS WHERE UserID = @userId;
                SELECT COUNT(*) FROM @Registrados;
                """, new { userId }, transaction);
            if (logged != 1) throw new InvalidOperationException("No fue posible registrar la vinculación.");
        }
        else
            lockedUntil = RegistrarIntentoFallido(connection, transaction, userId);
        transaction.Commit();
        return new(step.HasValue, lockedUntil);
    }

    public AuthenticatorVerification Verify(int userId, string code)
    {
        var protector = CreateProtector();
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var row = connection.QuerySingleOrDefault<AuthenticatorRecord>("""
            SELECT SecretEncrypted, LastAcceptedStep, FailedAttempts, LockedUntilUtc
            FROM dbo.PGX_Authenticator WITH (UPDLOCK, HOLDLOCK)
            WHERE UserID = @userId AND ConfirmedAtUtc IS NOT NULL
            """, new { userId }, transaction);
        var now = DateTime.UtcNow;
        if (row?.SecretEncrypted is null)
            return new AuthenticatorVerification(false, null, null);
        if (row.LockedUntilUtc > now)
            return new AuthenticatorVerification(false, row.LockedUntilUtc, 0);

        var secret = protector.Unprotect(row.SecretEncrypted, userId);
        long? step;
        try
        {
            step = TotpCode.Verify(secret, code, new DateTimeOffset(now), row.LastAcceptedStep);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        DateTime? lockedUntilUtc = null;
        if (step.HasValue)
        {
            connection.Execute("""
                UPDATE dbo.PGX_Authenticator SET LastAcceptedStep = @step, FailedAttempts = 0,
                    LockedUntilUtc = NULL, ModifiedAtUtc = SYSUTCDATETIME() WHERE UserID = @userId
                """, new { userId, step }, transaction);
        }
        else
        {
            lockedUntilUtc = RegistrarIntentoFallido(connection, transaction, userId);
        }

        transaction.Commit();
        var remaining = step.HasValue ? (int?)null : Math.Max(0, 4 - row.FailedAttempts);
        return new AuthenticatorVerification(step.HasValue, lockedUntilUtc, remaining);
    }

    public DateTime? GetLockedUntilUtc(int userId)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.QuerySingleOrDefault<DateTime?>(
            "SELECT LockedUntilUtc FROM dbo.PGX_Authenticator WHERE UserID = @userId AND ConfirmedAtUtc IS NOT NULL",
            new { userId });
    }

    public DateTime? GetEnrollmentLockedUntilUtc(int userId)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString(DefaultConnectionName));
        return connection.QuerySingleOrDefault<DateTime?>(
            "SELECT LockedUntilUtc FROM dbo.PGX_Authenticator WHERE UserID = @userId AND ConfirmedAtUtc IS NULL",
            new { userId });
    }

    private static DateTime? RegistrarIntentoFallido(SqlConnection connection, SqlTransaction transaction, int userId)
    {
        return connection.QuerySingle<DateTime?>("""
            UPDATE dbo.PGX_Authenticator SET FailedAttempts = CASE WHEN FailedAttempts >= 4 THEN 0 ELSE FailedAttempts + 1 END,
                LockedUntilUtc = CASE WHEN FailedAttempts >= 4 THEN DATEADD(minute, 15, SYSUTCDATETIME()) ELSE NULL END,
                ModifiedAtUtc = SYSUTCDATETIME() OUTPUT INSERTED.LockedUntilUtc WHERE UserID = @userId
            """, new { userId }, transaction);
    }

    private TotpSecretProtector CreateProtector()
    {
        var key = Environment.GetEnvironmentVariable("ProGrX__AuthenticatorKey")
            ?? configuration["ProGrX:AuthenticatorKey"];
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("La clave de cifrado de autenticación por app no está configurada.");
        try
        {
            return new TotpSecretProtector(key);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new InvalidOperationException("La clave de cifrado de autenticación por app no es válida.", ex);
        }
    }

    private sealed class AuthenticatorRecord
    {
        public byte[]? SecretEncrypted { get; init; }
        public byte[]? PendingSecretEncrypted { get; init; }
        public DateTime? PendingExpiresUtc { get; init; }
        public long? LastAcceptedStep { get; init; }
        public int FailedAttempts { get; init; }
        public DateTime? LockedUntilUtc { get; init; }
    }
}

public sealed record AuthenticatorVerification(bool Valid, DateTime? LockedUntilUtc, int? AttemptsRemaining);
public sealed record AuthenticatorEnrollmentVerification(bool Valid, DateTime? LockedUntilUtc, bool InvalidChallenge = false);

public sealed class AuthenticatorEnrollmentLockedException(DateTime lockedUntilUtc) : Exception
{
    public DateTime LockedUntilUtc { get; } = lockedUntilUtc;
}
