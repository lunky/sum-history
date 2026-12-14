using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api.Admin;

public sealed class ListUsers(ApplicationDbContext db) : EndpointWithoutRequest<List<UserResponse>>
{
    public override void Configure()
    {
        Get("/admin/users");
        Roles(RoleNames.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        // Every user has exactly one role.
        var users = await (
            from user in db.Users
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            orderby user.Email
            select new UserResponse(user.Id, user.Email!, role.Name!)).ToListAsync(ct);
        await Send.OkAsync(users, ct);
    }
}
