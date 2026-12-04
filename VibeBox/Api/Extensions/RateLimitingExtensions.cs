using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Extensions;

public static class RateLimitPolicies
{
    /// <summary>Login, registration and token refresh: limited per client IP to slow down credential guessing.</summary>
    public const string Auth = "auth";

    /// <summary>Attachment uploads: limited per user because each request may carry up to 150 MB.</summary>
    public const string Uploads = "uploads";
}

public static class RateLimitingExtensions
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private const int GlobalPermitsPerWindow = 300;
    private const int AuthPermitsPerWindow = 20;
    private const int UploadPermitsPerWindow = 30;

    public static IServiceCollection AddRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }

                return ValueTask.CompletedTask;
            };

            // Health probes and the long-lived SignalR connection are not throttled.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.StartsWithSegments("/health") ||
                context.Request.Path.StartsWithSegments("/hubs")
                    ? RateLimitPartition.GetNoLimiter(string.Empty)
                    : FixedWindow(GetUserOrIpKey(context), GlobalPermitsPerWindow));

            options.AddPolicy(RateLimitPolicies.Auth, context =>
                FixedWindow($"ip:{GetClientIp(context)}", AuthPermitsPerWindow));

            options.AddPolicy(RateLimitPolicies.Uploads, context =>
                FixedWindow(GetUserOrIpKey(context), UploadPermitsPerWindow));
        });

        return services;
    }

    private static RateLimitPartition<string> FixedWindow(string key, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = Window,
            QueueLimit = 0
        });

    private static string GetUserOrIpKey(HttpContext context)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.User.FindFirstValue("sub");

        return userId is not null
            ? $"user:{userId}"
            : $"ip:{GetClientIp(context)}";
    }

    // Behind the reverse proxy this is the real client address, restored by the forwarded headers middleware.
    private static string GetClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
