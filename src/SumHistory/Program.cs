using FastEndpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SumHistory.Api;
using SumHistory.Components;
using SumHistory.Components.Account;
using SumHistory.Data;

var builder = WebApplication.CreateBuilder(args);

// The serialized state includes role claims, which the client uses to decide what to show. The API enforces them.
builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents()
    .AddAuthenticationStateSerialization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();

builder.Services.AddSingleton(services => Database.CreateDataSource(services.GetRequiredService<IConfiguration>()));
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>()));

// Cookies are encrypted with these keys. In the database they outlive a deploy, so nobody is signed out.
builder.Services.AddDataProtection()
    .SetApplicationName("sum-history")
    .PersistKeysToDbContext<ApplicationDbContext>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddAuthorization();
builder.Services.ConfigureApplicationCookie(options =>
{
    // The API answers 401 or 403. Only pages redirect.
    options.Events.OnRedirectToLogin = context => RedirectUnlessApi(context, StatusCodes.Status401Unauthorized);
    options.Events.OnRedirectToAccessDenied = context => RedirectUnlessApi(context, StatusCodes.Status403Forbidden);
});
// Re-check the user on every request, so a changed role or password takes effect at once. The default is 30 minutes.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false; // the app sends no email
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        options.User.RequireUniqueEmail = true;
        // Length matters more than character types.
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Marked Secure whenever the request is HTTPS, like the sign-in cookie. The framework's default is never.
builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);

builder.Services.AddFastEndpoints();

var app = builder.Build();

// "--mode migrate" migrates the database, makes sure there is an admin, and exits. The deploy runs it once, as its
// own step, so that a failed migration stops the deploy while the old version keeps running.
if (app.Configuration["mode"] == "migrate")
{
    await StartupTasks.MigrateAsync(app.Services);
    return;
}
if (app.Environment.IsDevelopment()) await StartupTasks.MigrateAsync(app.Services);
else await StartupTasks.CheckMigratedAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseNoErrorPagesForApi();

// No HTTPS redirect: the load balancer only listens on HTTPS, and calls /health over plain HTTP.
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseApiRequestChecks();
app.UseAntiforgery();

// Doesn't query the database: restarting the app wouldn't fix a database that is down.
app.MapGet("/health", () => Results.Text("ok"));
app.UseApiEndpoints();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(SumHistory.Client._Imports).Assembly);
app.MapLogout();

app.Run();

static Task RedirectUnlessApi(RedirectContext<CookieAuthenticationOptions> context, int apiStatus)
{
    if (context.Request.IsApi()) context.Response.StatusCode = apiStatus;
    else context.Response.Redirect(context.RedirectUri);
    return Task.CompletedTask;
}
