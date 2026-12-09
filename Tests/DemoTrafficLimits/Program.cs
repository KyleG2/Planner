using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Planner_App.Infrastructure;

static DefaultHttpContext Visitor(string address)
{
    var context = new DefaultHttpContext();
    context.Connection.RemoteIpAddress = IPAddress.Parse(address);
    return context;
}

using (var limiter = DemoTrafficLimits.Create())
{
    var first = Visitor("192.0.2.1");
    for (var i = 0; i < DemoTrafficLimits.RequestsPerMinute; i++)
    {
        using var lease = await limiter.AcquireAsync(first);
        if (!lease.IsAcquired) throw new Exception("A normal request was rejected too early.");
    }
    for (var i = 0; i < DemoTrafficLimits.TotalRequestsPerMinute; i++)
    {
        using var rejected = await limiter.AcquireAsync(first);
        if (rejected.IsAcquired) throw new Exception("The per-visitor request limit was not enforced.");
    }
    using var other = await limiter.AcquireAsync(Visitor("192.0.2.2"));
    if (!other.IsAcquired) throw new Exception("One visitor exhausted another visitor's allowance.");
}

using (var limiter = DemoTrafficLimits.Create())
{
    var outstanding = new List<System.Threading.RateLimiting.RateLimitLease>();
    for (var i = 0; i < DemoTrafficLimits.ConcurrentRequests; i++)
    {
        var lease = await limiter.AcquireAsync(Visitor($"192.0.2.{i + 1}"));
        if (!lease.IsAcquired) throw new Exception("The concurrency limit was reached too early.");
        outstanding.Add(lease);
    }
    using var rejected = await limiter.AcquireAsync(Visitor("198.51.100.1"));
    if (rejected.IsAcquired) throw new Exception("The global concurrency limit was not enforced.");
    outstanding[0].Dispose();
    using var resumed = await limiter.AcquireAsync(Visitor("198.51.100.2"));
    if (!resumed.IsAcquired) throw new Exception("The concurrency limit did not release a completed request.");
    foreach (var lease in outstanding) lease.Dispose();
}

using (var limiter = DemoTrafficLimits.Create())
{
    for (var i = 0; i < DemoTrafficLimits.TotalRequestsPerMinute; i++)
    {
        using var lease = await limiter.AcquireAsync(Visitor($"2001:db8::{i + 1:x}"));
        if (!lease.IsAcquired) throw new Exception("The total request limit was reached too early.");
    }
    using var rejected = await limiter.AcquireAsync(Visitor("2001:db8::ffff"));
    if (rejected.IsAcquired) throw new Exception("The total request limit was not enforced.");
}

var builder = WebApplication.CreateSlimBuilder();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = DemoTrafficLimits.MaximumRequestBodyBytes);
await using (var app = builder.Build())
{
    app.MapPost("/body", async (HttpContext context) =>
    {
        await context.Request.Body.CopyToAsync(Stream.Null);
        return Results.NoContent();
    });
    await app.StartAsync();
    var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };
    using var small = await client.PostAsync("/body", new ByteArrayContent(new byte[1024]));
    if (small.StatusCode != HttpStatusCode.NoContent) throw new Exception("An ordinary request body was rejected.");
    using var large = await client.PostAsync("/body", new ByteArrayContent(new byte[DemoTrafficLimits.MaximumRequestBodyBytes + 1]));
    if (large.StatusCode != HttpStatusCode.RequestEntityTooLarge) throw new Exception("An oversized request body was not rejected.");
    await app.StopAsync();
}

Console.WriteLine("Demo request, concurrency and request-body limits passed.");
