using Microsoft.AspNetCore.Components.Forms;

namespace SumHistory.Client.Api;

/// <summary>Adds the antiforgery token, which the server puts in the page, to every API call.</summary>
public sealed class AntiforgeryHandler(AntiforgeryStateProvider antiforgery) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (antiforgery.GetAntiforgeryToken() is { } token)
            request.Headers.Add("RequestVerificationToken", token.Value);
        return base.SendAsync(request, ct);
    }
}
