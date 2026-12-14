using System.Security.Claims;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api;

public sealed class DeleteSum(ApplicationDbContext db, ILogger<DeleteSum> logger) : EndpointWithoutRequest
{
    public override void Configure() => Delete("/sums/{id:guid}");

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<Guid>("id");
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isAdmin = User.IsInRole(RoleNames.Admin);

        // Someone else's result looks the same as one that doesn't exist.
        var deleted = await db.SumResults
            .Where(r => r.Id == id && (isAdmin || r.UserId == userId))
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
        {
            await Send.NotFoundAsync(ct);
            return;
        }
        logger.LogInformation("User {UserId} deleted result {ResultId}", userId, id);
        await Send.NoContentAsync(ct);
    }
}
