using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api.Admin;

public sealed class ChangeRoleValidator : Validator<ChangeRoleRequest>
{
    public ChangeRoleValidator() =>
        RuleFor(r => r.Role).Must(r => RoleNames.All.Contains(r)).WithMessage("Role must be Admin or User.");
}

public sealed class ChangeRole(
    ApplicationDbContext db, UserManager<ApplicationUser> users, ILogger<ChangeRole> logger)
    : Endpoint<ChangeRoleRequest>
{
    public override void Configure()
    {
        Put("/admin/users/{id}/role");
        Roles(RoleNames.Admin);
    }

    public override async Task HandleAsync(ChangeRoleRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Makes role changes take turns, so two admins demoting each other can't leave none.
        await db.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM "AspNetRoles" WHERE "Name" = {RoleNames.Admin} FOR UPDATE""", ct);

        var user = await users.FindByIdAsync(Route<string>("id")!);
        if (user is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var current = await users.GetRolesAsync(user);
        if (!current.Contains(request.Role))
        {
            if (current.Contains(RoleNames.Admin) && (await users.GetUsersInRoleAsync(RoleNames.Admin)).Count == 1)
                ThrowError("This is the last admin. Make someone else an admin first.", StatusCodes.Status409Conflict);

            var result = await users.RemoveFromRolesAsync(user, current);
            if (result.Succeeded) result = await users.AddToRoleAsync(user, request.Role);
            if (!result.Succeeded) ThrowError(result.Describe());
            await transaction.CommitAsync(ct);

            logger.LogInformation("Admin {AdminId} changed the role of user {UserId} to {Role}",
                User.FindFirstValue(ClaimTypes.NameIdentifier), user.Id, request.Role);
        }
        await Send.NoContentAsync(ct);
    }
}
