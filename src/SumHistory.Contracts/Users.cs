namespace SumHistory.Contracts;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string User = "User";

    public static readonly IReadOnlyList<string> All = [Admin, User];
}

public sealed record UserResponse(string Id, string Email, string Role);

public sealed record CreateUserRequest(string Email, string Password, string Role);

public sealed record ChangeRoleRequest(string Role);

public sealed record SetPasswordRequest(string Password);
