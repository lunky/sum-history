using System.Security.Claims;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api;

public sealed class ListMySums(ApplicationDbContext db) : EndpointWithoutRequest<List<SumResponse>>
{
    public override void Configure() => Get("/sums");

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var results = await db.SumResults
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new SumResponse(r.Id, r.FileName, r.Column, r.Total, r.CellCount, r.Note, r.CreatedAt))
            .ToListAsync(ct);
        await Send.OkAsync(results, ct);
    }
}
