using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Refit;

namespace SumHistory.Client.Api;

/// <summary>The one place that turns a failed API call into something to show the user.</summary>
public sealed class ApiErrors(NavigationManager navigation)
{
    /// <summary>Runs an API call. Returns null if it worked, otherwise a message for the user.</summary>
    public async Task<string?> TryAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            navigation.NavigateToLogin();
            return "You have been signed out.";
        }
        catch (ApiException ex)
        {
            return Message(ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or ApiRequestException)
        {
            return "Couldn't reach the server. Check your connection and try again.";
        }
    }

    public static string Message(ApiException ex)
    {
        try
        {
            if (ex.Content is { Length: > 0 } content
                && JsonSerializer.Deserialize(content, ApiJson.Default.ApiProblem) is { Detail.Length: > 0 } problem)
                return problem.Detail;
        }
        catch (JsonException)
        {
            // Not one of our errors. Fall through to a general message.
        }
        return ex.StatusCode switch
        {
            HttpStatusCode.Forbidden => "You don't have access to that.",
            HttpStatusCode.NotFound => "That no longer exists.",
            _ => $"Something went wrong (status {(int)ex.StatusCode}).",
        };
    }
}

public static class NavigationExtensions
{
    // A full page load, because the sign-in page is rendered on the server.
    public static void NavigateToLogin(this NavigationManager navigation) => navigation.NavigateTo(
        $"Account/Login?returnUrl={Uri.EscapeDataString(navigation.ToBaseRelativePath(navigation.Uri))}", forceLoad: true);
}
