using Refit;
using SumHistory.Contracts;

namespace SumHistory.Client.Api;

public interface ISumsApi
{
    [Multipart]
    [Post("/api/sums")]
    Task<SumResponse> CreateAsync(
        [AliasAs("file")] StreamPart file, [AliasAs("column")] string column, [AliasAs("note")] string note);

    [Get("/api/sums")]
    Task<List<SumResponse>> ListMineAsync();

    [Delete("/api/sums/{id}")]
    Task DeleteAsync(Guid id);
}
