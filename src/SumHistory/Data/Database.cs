using System.Text.Json;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Npgsql;

namespace SumHistory.Data;

public static class Database
{
    /// <summary>Builds the data source from the "Database" settings, or throws if any are missing.</summary>
    public static NpgsqlDataSource CreateDataSource(IConfiguration configuration)
    {
        var section = configuration.GetSection("Database");
        var password = section["Password"];
        var secretArn = section["PasswordSecretArn"];
        if (string.IsNullOrWhiteSpace(password) == string.IsNullOrWhiteSpace(secretArn))
            throw new InvalidOperationException("Set exactly one of Database:Password and Database:PasswordSecretArn.");

        var builder = new NpgsqlDataSourceBuilder(new NpgsqlConnectionStringBuilder
        {
            Host = Required(section, "Host"),
            Port = section.GetValue("Port", 5432),
            Database = Required(section, "Name"),
            Username = Required(section, "Username"),
            // POC shortcut: Require encrypts but doesn't check the server's certificate. VerifyFull would.
            SslMode = section.GetValue("SslMode", SslMode.Require),
        }.ConnectionString);

        if (!string.IsNullOrWhiteSpace(secretArn))
        {
            // RDS rotates this password on a schedule, so it can't be read once at startup. Npgsql calls this
            // for each new physical connection; pooled connections stay open across a rotation.
            var secrets = new AmazonSecretsManagerClient();
            builder.UsePasswordProvider(
                _ => ReadPasswordAsync(secrets, secretArn, CancellationToken.None).AsTask().GetAwaiter().GetResult(),
                (_, ct) => ReadPasswordAsync(secrets, secretArn, ct));
        }
        else
        {
            builder.ConnectionStringBuilder.Password = password;
        }
        return builder.Build();
    }

    private static string Required(IConfigurationSection section, string key) =>
        section[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Setting {section.Path}:{key} is missing.");

    private static async ValueTask<string> ReadPasswordAsync(
        AmazonSecretsManagerClient secrets, string secretArn, CancellationToken ct)
    {
        var response = await secrets.GetSecretValueAsync(new GetSecretValueRequest { SecretId = secretArn }, ct);
        using var json = JsonDocument.Parse(response.SecretString);
        return json.RootElement.GetProperty("password").GetString()
            ?? throw new InvalidOperationException("The database secret has no password.");
    }
}
