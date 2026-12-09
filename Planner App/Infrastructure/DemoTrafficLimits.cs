using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace Planner_App.Infrastructure;

/// <summary>Bounds public demo traffic without changing normal-account limits.</summary>
public static class DemoTrafficLimits
{
    public const int RequestsPerMinute = 180;
    public const int TotalRequestsPerMinute = 1200;
    public const int ConcurrentRequests = 32;
    public const long MaximumRequestBodyBytes = 2 * 1024 * 1024;

    public static PartitionedRateLimiter<HttpContext> Create()
    {
        var total = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
            RateLimitPartition.GetFixedWindowLimiter("demo-total", _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = TotalRequestsPerMinute, Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0, AutoReplenishment = true
            }));
        var perAddress = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = RequestsPerMinute, Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0, AutoReplenishment = true
                }));
        var allVisitors = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
            RateLimitPartition.GetConcurrencyLimiter("demo", _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = ConcurrentRequests, QueueLimit = 0
            }));
        return PartitionedRateLimiter.CreateChained(perAddress, total, allVisitors);
    }
}
