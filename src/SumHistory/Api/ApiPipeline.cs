using FastEndpoints;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using SumHistory.Contracts;

namespace SumHistory.Api;

/// <summary>Rules that apply to everything under /api.</summary>
public static class ApiPipeline
{
    private const long MaxRequestBytes = UploadLimits.MaxFileBytes + 64 * 1024; // room for the other form fields
    private const long MaxDrainBytes = 100 * 1024 * 1024;

    public static bool IsApi(this HttpRequest request) => request.Path.StartsWithSegments("/api");

    public static ApiProblem Problem(int status, string detail) =>
        new(status, ReasonPhrases.GetReasonPhrase(status), detail);

    private static Task WriteProblemAsync(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(
            Problem(status, detail), options: null, contentType: "application/problem+json", context.RequestAborted);
    }

    /// <summary>Keeps empty API errors empty, instead of replacing them with the HTML "not found" page.</summary>
    public static void UseNoErrorPagesForApi(this WebApplication app) => app.Use((context, next) =>
    {
        if (context.Request.IsApi() && context.Features.Get<IStatusCodePagesFeature>() is { } feature)
            feature.Enabled = false;
        return next(context);
    });

    /// <summary>Must run after authorization, and before anything reads the request body.</summary>
    public static void UseApiRequestChecks(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (!context.Request.IsApi())
        {
            await next(context);
            return;
        }

        if (context.Request.ContentLength > MaxRequestBytes)
        {
            // Browsers show "connection reset" instead of our message if we reply mid-upload, so read and
            // discard the body first. Only for signed-in users, and only up to a limit.
            if (context.User.Identity?.IsAuthenticated == true && context.Request.ContentLength <= MaxDrainBytes)
            {
                context.Features.GetRequiredFeature<IHttpMaxRequestBodySizeFeature>().MaxRequestBodySize = MaxDrainBytes;
                await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            }
            await WriteProblemAsync(context, StatusCodes.Status413PayloadTooLarge, UploadLimits.TooLarge);
            return;
        }

        // Calls are authenticated by cookie, so every one that changes something needs an antiforgery token.
        // Done here rather than per endpoint so that a new endpoint can't forget it.
        var method = context.Request.Method;
        var changesSomething = !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method);
        if (changesSomething
            && !await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context))
        {
            await WriteProblemAsync(context, StatusCodes.Status400BadRequest,
                "This page has expired. Reload it and try again.");
            return;
        }

        await next(context);
    });

    public static void UseApiEndpoints(this WebApplication app) => app.UseFastEndpoints(config =>
    {
        config.Endpoints.RoutePrefix = "api";
        config.Errors.ResponseBuilder = (failures, _, status) =>
            Problem(status, string.Join(" ", failures.Select(f => f.ErrorMessage).Distinct()));
    });
}
