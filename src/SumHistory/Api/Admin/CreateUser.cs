using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api.Admin;

public sealed class CreateUserValidator : Validator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(r => r.Email).NotEmpty().WithMessage("Enter an email address.")
            .EmailAddress().WithMessage("Enter a valid email address.");
        RuleFor(r => r.Password).NotEmpty().WithMessage("Enter a password.");
        RuleFor(r => r.Role).Must(r => RoleNames.All.Contains(r)).WithMessage("Role must be Admin or User.");
    }
}

public sealed class CreateUser(
    ApplicationDbContext db, UserManager<ApplicationUser> users, ILogger<CreateUser> logger)
    : Endpoint<CreateUserRequest, UserResponse>
{
    public override void Configure()
    {
        Post("/admin/users");
        Roles(RoleNames.Admin);
    }

    public override async Task HandleAsync(CreateUserRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = new ApplicationUser { UserName = request.Email, Email = request.Email };
        var result = await users.CreateAsync(user, request.Password);
        if (result.Succeeded) result = await users.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded) ThrowError(result.Describe());
        await transaction.CommitAsync(ct);

        logger.LogInformation("Admin {AdminId} created user {UserId} with role {Role}",
            User.FindFirstValue(ClaimTypes.NameIdentifier), user.Id, request.Role);
        await Send.OkAsync(new UserResponse(user.Id, user.Email, request.Role), ct);
    }
}
