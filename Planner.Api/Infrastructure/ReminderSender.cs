using System.Net;
using System.Text.Json;
using WebPush;

namespace Planner.Api.Infrastructure;

// Test and scheduled messages use the same push provider, credentials and encryption.
public sealed class ReminderSender(ReminderStore store, HttpClient http)
{
    public static string Payload(Notice notice,Receipt receipt,bool hideDetails)
    {
        var date=notice.Target;
        var tag=$"{receipt.Kind}-{receipt.Id}-{receipt.Origin:yyyyMMdd}-{receipt.Slot:yyyyMMddHHmm}";
        // Bound the encrypted payload, including long nested titles and non-ASCII content.
        if (hideDetails) return JsonSerializer.Serialize(new { date,tag,key=notice.Key });
        static string Short(string text,int length) => text.Length<=length ? text : text[..length]+"…";
        return JsonSerializer.Serialize(new { date,tag,key=notice.Key,title=Short(notice.Title,120),body=Short(notice.Body,230) });
    }

    public async Task<bool> SendAsync(BrowserDevice device, string payload, CancellationToken token)
    {
        var credentials = store.Read(s => s.Devices.Contains(device)
            ? new VapidDetails(store.Subject,s.PublicKey,s.PrivateKey) : null);
        if (credentials is null) return false;
        using var client = new WebPushClient(http);
        client.SetVapidDetails(credentials);
        try
        {
            await client.SendNotificationAsync(new PushSubscription(device.Endpoint,device.P256dh,device.Auth),
                payload,new Dictionary<string,object> { ["TTL"] = 300 },token);
            return true;
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            store.Change(s => s.Devices.Remove(device));
            return false;
        }
    }

    public Task<bool> TestAsync(BrowserDevice device, CancellationToken token) =>
        SendAsync(device,JsonSerializer.Serialize(new { test = true, tag = "planner-test" }),token);
}
