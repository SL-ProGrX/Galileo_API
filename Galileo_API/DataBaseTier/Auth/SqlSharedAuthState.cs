using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Galileo.DataBaseTier.Auth;

internal sealed class SqlSharedAuthState<T> where T : class, new()
{
    private sealed class SharedStateRow
    {
        public byte[]? Payload { get; set; }
    }

    private readonly string? connectionString;
    private readonly string name;
    private readonly byte[] key;

    public SqlSharedAuthState(IConfiguration configuration, string name)
    {
        connectionString = configuration.GetConnectionString("DefaultConnString");
        this.name = name;
        var encoded = Environment.GetEnvironmentVariable("ProGrX__AuthenticatorKey")
            ?? configuration["ProGrX:AuthenticatorKey"];
        if (string.IsNullOrWhiteSpace(encoded))
            throw new InvalidOperationException("Falta configurar la clave de autenticación compartida.");
        var baseKey = Convert.FromBase64String(encoded);
        if (baseKey.Length != 32) throw new InvalidOperationException("La clave de autenticación no es válida.");
        key = HMACSHA256.HashData(baseKey, Encoding.UTF8.GetBytes("ProGrX:SharedAuth:v1:" + name));
        CryptographicOperations.ZeroMemory(baseKey);
    }

    public TResult Execute<TResult>(Func<T, TResult> operation)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        var row = connection.QuerySingleOrDefault<SharedStateRow>(
            "SELECT Payload FROM dbo.PGX_SharedAuthState WITH (UPDLOCK, HOLDLOCK) WHERE StateName = @name",
            new { name }, transaction);
        if (row is null)
            throw new InvalidOperationException($"Falta la fila '{name}' en dbo.PGX_SharedAuthState. Verifique la instalación de almacenamiento compartido.");
        var payload = row.Payload;
        var state = payload is null ? new T() : Decrypt(payload);
        var result = operation(state);
        connection.Execute("UPDATE dbo.PGX_SharedAuthState SET Payload = @payload WHERE StateName = @name",
            new { name, payload = Encrypt(state) }, transaction);
        transaction.Commit();
        return result;
    }

    private byte[] Encrypt(T state)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(state);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(name));
            return [1, .. nonce, .. tag, .. ciphertext];
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private T Decrypt(byte[] payload)
    {
        if (payload.Length < 29 || payload[0] != 1) throw new CryptographicException("Estado de autenticación inválido.");
        var plaintext = new byte[payload.Length - 29];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(payload.AsSpan(1, 12), payload.AsSpan(29), payload.AsSpan(13, 16), plaintext, Encoding.UTF8.GetBytes(name));
            return JsonSerializer.Deserialize<T>(plaintext) ?? throw new InvalidOperationException("Estado de autenticación inválido.");
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }
}
