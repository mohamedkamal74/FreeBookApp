using System.Threading.RateLimiting;

namespace FreeBook.Security;

/// <summary>
/// Rate-limit partitions shared by the authentication endpoints. Each client
/// address gets its own fixed window so one caller cannot exhaust the allowance
/// for everybody else.
/// </summary>
public static class ClientRateLimitPolicy
{
    public const int PermitLimit = 5;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static RateLimitPartition<string> PerClient(HttpContext context) =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = PermitLimit,
                Window = Window,
                QueueLimit = 0,
                AutoReplenishment = true
            });
}
