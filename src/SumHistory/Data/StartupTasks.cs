using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;

namespace SumHistory.Data;

public static class StartupTasks
{
    /// <summary>
    /// Migrates the database and makes sure there is an admin. In AWS this runs once per deploy, as its own step,
    /// before the new version starts (see infra/app/migrations.tf). Locally it runs when the app starts.
    /// </summary>
    public static async Task MigrateAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in RoleNames.All)
        {
            if (!await roles.RoleExistsAsync(role))
                Check(await roles.CreateAsync(new IdentityRole(role)), $"create the {role} role");
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await users.GetUsersInRoleAsync(RoleNames.Admin)).Count > 0) return;

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var email = configuration["Admin:Email"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("There is no admin yet, so Admin:Email and Admin:Password are required.");

        // One transaction, so a failure can't leave the account behind without its role.
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var admin = new ApplicationUser { UserName = email, Email = email };
        Check(await users.CreateAsync(admin, password), "create the first admin");
        Check(await users.AddToRoleAsync(admin, RoleNames.Admin), "give the first admin its role");
        await transaction.CommitAsync();
    }

    /// <summary>Stops the app from starting if the deploy's migration step hasn't run.</summary>
    public static async Task CheckMigratedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var pending = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
            .GetPendingMigrationsAsync();
        if (pending.Any())
            throw new InvalidOperationException(
                $"The database is missing migrations ({string.Join(", ", pending)}). Run the app with --mode migrate first.");
    }

    private static void Check(IdentityResult result, string action)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Could not {action}: {result.Describe()}");
    }

    public static string Describe(this IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
