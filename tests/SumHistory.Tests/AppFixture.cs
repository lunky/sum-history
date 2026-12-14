using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Refit;
using SumHistory.Client.Api;
using Testcontainers.PostgreSql;

namespace SumHistory.Tests;

/// <summary>The app running against a real PostgreSQL in a container, shared by the tests in a class.</summary>
public sealed class AppFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@example.com";
    public const string Password = "throwaway";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").Build();

    public WebApplicationFactory<Program> App { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        App = CreateApp("Development", withDatabase: true, withAdmin: true);
        App.CreateClient().Dispose(); // start it now, so a startup failure is reported once
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await postgres.DisposeAsync();
    }

    public WebApplicationFactory<Program> CreateApp(
        string environment, bool withDatabase, bool withAdmin, string? databaseName = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            if (withDatabase)
            {
                builder.UseSetting("Database:Host", postgres.Hostname);
                builder.UseSetting("Database:Port", postgres.GetMappedPublicPort(5432).ToString());
                builder.UseSetting("Database:Name", databaseName ?? PostgreSqlBuilder.DefaultDatabase);
                builder.UseSetting("Database:Username", PostgreSqlBuilder.DefaultUsername);
                builder.UseSetting("Database:Password", PostgreSqlBuilder.DefaultPassword);
                builder.UseSetting("Database:SslMode", "Disable");
            }
            if (withAdmin)
            {
                builder.UseSetting("Admin:Email", AdminEmail);
                builder.UseSetting("Admin:Password", Password);
            }
        });

    public Session SignedOut() => new(App);

    public async Task<Session> SignInAsync(string email, string password = Password)
    {
        var session = new Session(App);
        var response = await session.PostLoginAsync(email, password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("Lockout", response.Headers.Location!.ToString());
        await session.ReadTokenAsync("/Account/Manage/ChangePassword");
        return session;
    }

    public Task<Session> SignInAsAdminAsync() => SignInAsync(AdminEmail);

    /// <summary>Creates a user with a unique address, through the API, and signs them in.</summary>
    public async Task<(Session Session, Contracts.UserResponse User)> NewUserAsync(string role)
    {
        using var admin = await SignInAsAdminAsync();
        var user = await admin.Admin.CreateUserAsync(new($"{Guid.NewGuid():N}@example.com", Password, role));
        return (await SignInAsync(user.Email), user);
    }
}

/// <summary>One browser: its own cookies, the client's own API interfaces, and an antiforgery token.</summary>
public sealed partial class Session : IDisposable
{
    private readonly TokenHandler tokens = new();

    public Session(WebApplicationFactory<Program> app)
    {
        Http = app.CreateDefaultClient(new Uri("http://localhost"), tokens, new Microsoft.AspNetCore.Mvc.Testing.Handlers.CookieContainerHandler());
        Sums = RestService.ForGenerated<ISumsApi>(Http, ApiJson.Default);
        Admin = RestService.ForGenerated<IAdminApi>(Http, ApiJson.Default);
    }

    public HttpClient Http { get; }
    public ISumsApi Sums { get; }
    public IAdminApi Admin { get; }

    public bool SendToken { set => tokens.Enabled = value; }

    public async Task<HttpResponseMessage> PostLoginAsync(string email, string password)
    {
        var token = await ReadTokenAsync("/Account/Login");
        return await Http.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "login",
            ["__RequestVerificationToken"] = token,
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        }));
    }

    /// <summary>Reads the antiforgery token from a form, and uses it for the API calls that follow.</summary>
    public async Task<string> ReadTokenAsync(string page)
    {
        var html = await Http.GetStringAsync(page);
        var match = TokenField().Match(html);
        Assert.True(match.Success, $"No antiforgery token in {page}");
        return tokens.Token = WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    public void Dispose() => Http.Dispose();

    [GeneratedRegex("""name="__RequestVerificationToken" value="([^"]+)""")]
    private static partial Regex TokenField();

    private sealed class TokenHandler : DelegatingHandler
    {
        public string? Token { get; set; }
        public bool Enabled { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Enabled && Token is not null) request.Headers.Add("RequestVerificationToken", Token);
            return base.SendAsync(request, ct);
        }
    }
}
