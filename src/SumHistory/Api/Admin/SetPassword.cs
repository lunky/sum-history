using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api.Admin;

public sealed class SetPasswordValidator : Validator<SetPasswordRequest>
{
    public SetPasswordValidator() => RuleFor(r => r.Password).NotEmpty().WithMessage("Enter a password.");
}

/// <summary>Sets a new password. This also signs the user out everywhere and clears any lockout.</summary>
public sealed class SetPassword(UserManager<ApplicationUser> users, ILogger<SetPassword> logger)
    : Endpoint<SetPasswordRequest>
{
    public override void Configure()
    {
        Post("/admin/users/{id}/password");
        Roles(RoleNames.Admin);
    }

    public override async Task HandleAsync(SetPasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(Route<string>("id")!);
        if (user is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, request.Password);
        if (result.Succeeded) result = await users.SetLockoutEndDateAsync(user, null);
        if (result.Succeeded) result = await users.ResetAccessFailedCountAsync(user);
        if (!result.Succeeded) ThrowError(result.Describe());

        logger.LogInformation("Admin {AdminId} set a new password for user {UserId}",
            User.FindFirstValue(ClaimTypes.NameIdentifier), user.Id);
        await Send.NoContentAsync(ct);
    }
}
