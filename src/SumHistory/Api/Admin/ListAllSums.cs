using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;
using SumHistory.Data;

namespace SumHistory.Api.Admin;

public sealed class ListAllSums(ApplicationDbContext db) : EndpointWithoutRequest<List<AdminSumResponse>>
{
    public override void Configure()
    {
        Get("/admin/sums");
        Roles(RoleNames.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var results = await db.SumResults
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new AdminSumResponse(
                r.Id, r.User!.Email!, r.FileName, r.Column, r.Total, r.CellCount, r.Note, r.CreatedAt))
            .ToListAsync(ct);
        await Send.OkAsync(results, ct);
    }
}
