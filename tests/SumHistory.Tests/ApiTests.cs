using System.Net;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Refit;
using SumHistory.Client.Api;
using SumHistory.Contracts;

namespace SumHistory.Tests;

public class ApiTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    private static StreamPart Xlsx(string name = "numbers.xlsx")
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet();
        sheet.Cell("A1").Value = 2;
        sheet.Cell("A2").Value = 3.5;
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return new StreamPart(stream, name);
    }

    private static StreamPart Bytes(long length, string name) => new(new MemoryStream(new byte[length]), name);

    private static async Task<string> FailsAsync(HttpStatusCode expected, Func<Task> call)
    {
        var ex = await Assert.ThrowsAnyAsync<ApiException>(call);
        Assert.Equal(expected, ex.StatusCode);
        return ApiErrors.Message(ex); // what the user would see
    }

    [Fact]
    public async Task Health_needs_no_sign_in_and_does_not_redirect()
    {
        using var session = fixture.SignedOut();
        Assert.Equal(HttpStatusCode.OK, (await session.Http.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Cookies_are_secure_over_https()
    {
        using var client = fixture.App.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var response = await client.GetAsync("/Account/Login");
        Assert.All(response.Headers.GetValues("Set-Cookie"), cookie => Assert.Contains("; secure", cookie));
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "POST", "/api/sums" },
        { "GET", "/api/sums" },
        { "DELETE", $"/api/sums/{Guid.Empty}" },
        { "GET", "/api/admin/sums" },
        { "GET", "/api/admin/users" },
        { "POST", "/api/admin/users" },
        { "PUT", "/api/admin/users/x/role" },
        { "POST", "/api/admin/users/x/password" },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Signed_out_gets_401(string method, string path)
    {
        using var session = fixture.SignedOut();
        var response = await session.Http.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task User_gets_403_from_every_admin_endpoint()
    {
        var (session, user) = await fixture.NewUserAsync(RoleNames.User);
        using var _ = session;

        await FailsAsync(HttpStatusCode.Forbidden, () => session.Admin.ListSumsAsync());
        await FailsAsync(HttpStatusCode.Forbidden, () => session.Admin.ListUsersAsync());
        await FailsAsync(HttpStatusCode.Forbidden,
            () => session.Admin.CreateUserAsync(new("new@example.com", AppFixture.Password, RoleNames.Admin)));
        await FailsAsync(HttpStatusCode.Forbidden, () => session.Admin.ChangeRoleAsync(user.Id, new(RoleNames.Admin)));
        await FailsAsync(HttpStatusCode.Forbidden, () => session.Admin.SetPasswordAsync(user.Id, new("another password")));
    }

    [Fact]
    public async Task Upload_is_summed_saved_and_listed_newest_first()
    {
        var (session, _) = await fixture.NewUserAsync(RoleNames.User);
        using var __ = session;

        var first = await session.Sums.CreateAsync(Xlsx("first.xlsx"), " a ", "");
        var second = await session.Sums.CreateAsync(Xlsx("second.xlsx"), "B", "");

        Assert.Equal(("first.xlsx", "A", 5.5, 2), (first.FileName, first.Column, first.Total, first.CellCount));
        Assert.Equal([second.Id, first.Id], (await session.Sums.ListMineAsync()).Select(r => r.Id));

        await session.Sums.DeleteAsync(first.Id);
        Assert.Equal([second.Id], (await session.Sums.ListMineAsync()).Select(r => r.Id));
    }

    [Fact]
    public async Task Note_is_optional_trimmed_and_listed()
    {
        var (session, _) = await fixture.NewUserAsync(RoleNames.User);
        using var __ = session;
        using var admin = await fixture.SignInAsAdminAsync();

        var without = await session.Sums.CreateAsync(Xlsx(), "A", "  ");
        var with = await session.Sums.CreateAsync(Xlsx(), "A", " March invoices ");

        Assert.Equal(["March invoices", null], (await session.Sums.ListMineAsync()).Select(r => r.Note));
        Assert.Null(without.Note);
        Assert.Equal("March invoices", (await admin.Admin.ListSumsAsync()).Single(r => r.Id == with.Id).Note);
        Assert.Equal("The note is too long. The limit is 200 characters.", await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Sums.CreateAsync(Xlsx(), "A", new string('x', UploadLimits.MaxNoteLength + 1))));
    }

    [Fact]
    public async Task Users_cannot_see_or_delete_each_others_results_but_an_admin_can()
    {
        var (alice, aliceUser) = await fixture.NewUserAsync(RoleNames.User);
        var (bob, _) = await fixture.NewUserAsync(RoleNames.User);
        using var admin = await fixture.SignInAsAdminAsync();
        using var _1 = alice;
        using var _2 = bob;
        var result = await alice.Sums.CreateAsync(Xlsx(), "A", "");

        Assert.Empty(await bob.Sums.ListMineAsync());
        await FailsAsync(HttpStatusCode.NotFound, () => bob.Sums.DeleteAsync(result.Id));
        Assert.Single(await alice.Sums.ListMineAsync());

        Assert.Equal(aliceUser.Email, (await admin.Admin.ListSumsAsync()).Single(r => r.Id == result.Id).UserEmail);
        await admin.Sums.DeleteAsync(result.Id);
        Assert.Empty(await alice.Sums.ListMineAsync());
    }

    [Fact]
    public async Task Bad_uploads_get_a_clear_message()
    {
        using var session = await fixture.SignInAsAdminAsync();

        Assert.Equal(UploadLimits.WrongType,
            await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Bytes(10, "a.csv"), "A", "")));
        Assert.Equal("That file could not be read as an .xlsx workbook.",
            await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Bytes(10, "a.xlsx"), "A", "")));
        Assert.Equal("Column must be a letter from A to XFD.",
            await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Xlsx(), "A1", "")));
        Assert.Equal("Enter a column letter.",
            await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Xlsx(), "", "")));
        Assert.Equal("Choose a non-empty .xlsx file.",
            await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Bytes(0, "a.xlsx"), "A", "")));
    }

    [Fact]
    public async Task File_just_over_the_limit_gets_413()
    {
        // Larger files are handled before the endpoint and need a real web server, so they are tested in a browser.
        using var session = await fixture.SignInAsAdminAsync();
        Assert.Equal(UploadLimits.TooLarge, await FailsAsync(HttpStatusCode.RequestEntityTooLarge,
            () => session.Sums.CreateAsync(Bytes(UploadLimits.MaxFileBytes + 1, "a.xlsx"), "A", "")));
    }

    [Fact]
    public async Task Changes_without_an_antiforgery_token_are_rejected()
    {
        using var session = await fixture.SignInAsAdminAsync();
        var result = await session.Sums.CreateAsync(Xlsx(), "A", "");
        session.SendToken = false;

        await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.CreateAsync(Xlsx(), "A", ""));
        await FailsAsync(HttpStatusCode.BadRequest, () => session.Sums.DeleteAsync(result.Id));
        var email = $"{Guid.NewGuid():N}@example.com";
        await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Admin.CreateUserAsync(new(email, AppFixture.Password, RoleNames.User)));

        Assert.Contains(await session.Sums.ListMineAsync(), r => r.Id == result.Id);
        Assert.DoesNotContain(await session.Admin.ListUsersAsync(), u => u.Email == email);
    }

    [Fact]
    public async Task Creating_a_user_reports_invalid_input()
    {
        using var session = await fixture.SignInAsAdminAsync();
        Assert.Equal("Enter a valid email address.", await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Admin.CreateUserAsync(new("nonsense", AppFixture.Password, RoleNames.User))));
        Assert.Contains("at least 8", await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Admin.CreateUserAsync(new("short@example.com", "short", RoleNames.User))));
        await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Admin.CreateUserAsync(new(AppFixture.AdminEmail, AppFixture.Password, RoleNames.User)));
        await FailsAsync(HttpStatusCode.BadRequest,
            () => session.Admin.CreateUserAsync(new("role@example.com", AppFixture.Password, "Owner")));
        Assert.DoesNotContain(await session.Admin.ListUsersAsync(), u => u.Email == "role@example.com");
    }

    [Fact]
    public async Task Setting_a_password_signs_the_user_out_and_unlocks_them()
    {
        var (session, user) = await fixture.NewUserAsync(RoleNames.User);
        using var _ = session;
        using var admin = await fixture.SignInAsAdminAsync();
        using var attacker = fixture.SignedOut();
        for (var i = 0; i < 5; i++) await attacker.PostLoginAsync(user.Email, "wrong password");

        // Locked out: the right password doesn't work either.
        var locked = await attacker.PostLoginAsync(user.Email, AppFixture.Password);
        Assert.Contains("Lockout", locked.Headers.Location!.ToString());

        await admin.Admin.SetPasswordAsync(user.Id, new("a new password"));

        await FailsAsync(HttpStatusCode.Unauthorized, () => session.Sums.ListMineAsync());
        using var again = await fixture.SignInAsync(user.Email, "a new password");
        Assert.Empty(await again.Sums.ListMineAsync());
    }

    [Fact]
    public async Task Only_the_account_pages_we_use_exist()
    {
        // Anything else the template maps (sign-up, password reset, delete my data) must not answer at all.
        var routes = fixture.App.Services.GetServices<EndpointDataSource>()
            .SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/Account", StringComparison.OrdinalIgnoreCase))
            .Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(
            ["/Account/AccessDenied", "/Account/InvalidUser", "/Account/Lockout", "/Account/Login",
             "/Account/Logout", "/Account/Manage/ChangePassword"], routes);

        using var session = fixture.SignedOut();
        Assert.Equal(HttpStatusCode.NotFound, (await session.Http.GetAsync("/Account/Register")).StatusCode);
    }
}

/// <summary>Its own database, because it needs to control how many admins there are.</summary>
public class LastAdminTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    [Fact]
    public async Task Last_admin_cannot_be_removed_and_a_demoted_admin_loses_access_at_once()
    {
        using var first = await fixture.SignInAsAdminAsync();
        var firstId = (await first.Admin.ListUsersAsync()).Single().Id;

        var ex = await Assert.ThrowsAnyAsync<ApiException>(() => first.Admin.ChangeRoleAsync(firstId, new(RoleNames.User)));
        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Contains("last admin", ApiErrors.Message(ex));

        var (second, _) = await fixture.NewUserAsync(RoleNames.Admin);
        using var _1 = second;
        await second.Admin.ChangeRoleAsync(firstId, new(RoleNames.User));

        ex = await Assert.ThrowsAnyAsync<ApiException>(() => first.Admin.ListUsersAsync());
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Empty(await first.Sums.ListMineAsync()); // still signed in
    }
}

public class StartupTests(AppFixture fixture) : IClassFixture<AppFixture>
{
    [Fact]
    public void Refuses_to_start_without_database_settings()
    {
        using var app = fixture.CreateApp("Production", withDatabase: false, withAdmin: true);
        var ex = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("Database:", ex.ToString());
    }

    [Fact]
    public void Migrating_needs_an_admin_or_settings_to_create_one()
    {
        // Development migrates when it starts, like the deploy's migration step. Blank out its local demo admin.
        using var app = fixture.CreateApp("Development", withDatabase: true, withAdmin: false, databaseName: "empty")
            .WithWebHostBuilder(b => b.UseSetting("Admin:Email", "").UseSetting("Admin:Password", ""));
        var ex = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("Admin:Email", ex.ToString());
    }

    [Fact]
    public void Outside_development_refuses_to_start_until_migrated()
    {
        using var app = fixture.CreateApp("Production", withDatabase: true, withAdmin: true, databaseName: "unmigrated");
        var ex = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("--mode migrate", ex.ToString());
    }

    [Fact]
    public async Task Starts_without_admin_settings_once_there_is_an_admin()
    {
        await using var app = fixture.CreateApp("Production", withDatabase: true, withAdmin: false);
        using var client = app.CreateClient();
        Assert.Equal("ok", await client.GetStringAsync("/health"));
    }
}
