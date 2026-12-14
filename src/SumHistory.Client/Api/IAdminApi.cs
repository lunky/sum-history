using Refit;
using SumHistory.Contracts;

namespace SumHistory.Client.Api;

public interface IAdminApi
{
    [Get("/api/admin/sums")]
    Task<List<AdminSumResponse>> ListSumsAsync();

    [Get("/api/admin/users")]
    Task<List<UserResponse>> ListUsersAsync();

    [Post("/api/admin/users")]
    Task<UserResponse> CreateUserAsync([Body] CreateUserRequest request);

    [Put("/api/admin/users/{id}/role")]
    Task ChangeRoleAsync(string id, [Body] ChangeRoleRequest request);

    [Post("/api/admin/users/{id}/password")]
    Task SetPasswordAsync(string id, [Body] SetPasswordRequest request);
}
