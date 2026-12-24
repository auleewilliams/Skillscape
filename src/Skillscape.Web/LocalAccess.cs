using System.Net;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Net.Http.Headers;

namespace Skillscape.Web;

/// <summary>Keep the unauthenticated, synthetic directory local in every environment.</summary>
internal static class LocalAccess
{
    internal static void RequireLoopback(ListenOptions endpoint)
    {
        if (!IsLoopback(endpoint.IPEndPoint?.Address))
        {
            throw new InvalidOperationException("Skillscape requires a loopback listener. Use https://localhost:7206.");
        }
    }

    internal static Task RequireDirectHttps(HttpContext context, RequestDelegate next)
    {
        // HTTPS redirection falls through when no secure port is configured.
        var request = context.Request;
        if (!request.IsHttps ||
            !IsLoopback(context.Connection.LocalIpAddress) ||
            !IsLoopback(context.Connection.RemoteIpAddress) ||
            IsForwarded(request.Headers) ||
            !HasMatchingOrigin(request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }

    private static bool IsLoopback(IPAddress? address) => address is not null && IPAddress.IsLoopback(address);

    // A local proxy can appear to be a loopback client. Reject forwarding metadata,
    // including the original values retained by ASP.NET Core's forwarded headers middleware.
    private static bool IsForwarded(IHeaderDictionary headers) => headers.Keys.Any(name =>
        name.Equals("Forwarded", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("X-Original-", StringComparison.OrdinalIgnoreCase));

    private static bool HasMatchingOrigin(HttpRequest request)
    {
        if (!request.Headers.TryGetValue(HeaderNames.Origin, out var origins))
        {
            // Browsers send Origin on WebSocket handshakes but can omit it on page loads.
            return !request.HttpContext.WebSockets.IsWebSocketRequest;
        }

        return origins.Count == 1 && string.Equals(origins[0], $"https://{request.Host}", StringComparison.OrdinalIgnoreCase);
    }
}
