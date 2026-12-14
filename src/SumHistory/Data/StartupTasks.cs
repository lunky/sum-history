using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;

namespace SumHistory.Data;

public static class StartupTasks
{
    /// <summary>Migrates the database and makes sure there is an admin. Any failure stops the app from starting.</summary>
    public static async Task RunAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        // POC shortcut: safe only because a single task runs. A real system migrates in its own deploy step.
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

    private static void Check(IdentityResult result, string action)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Could not {action}: {result.Describe()}");
    }

    public static string Describe(this IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
