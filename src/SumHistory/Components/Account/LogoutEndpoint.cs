using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SumHistory.Data;

namespace SumHistory.Components.Account;

internal static class LogoutEndpoint
{
    // The template's other endpoints (external login, passkeys, personal data) are left out on purpose.
    // Binding the form makes the framework check the antiforgery token.
    public static void MapLogout(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/Account/Logout", async (
            [FromServices] SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect($"~/{returnUrl}");
        });
}
