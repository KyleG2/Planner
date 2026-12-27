using Microsoft.EntityFrameworkCore;
using Planner.Identity;

namespace Planner.Api.Infrastructure;

public sealed class ReminderWorker(ReminderStore store, IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<ReminderWorker> log) : BackgroundService
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    public static bool Due(DateTime slot,DateTimeOffset now)
    {
        var age=now-ReminderSchedule.Instant(slot);
        return age>=TimeSpan.Zero && age<TimeSpan.FromMinutes(5);
    }

    public static bool Claim(ReminderStore.State state, Reminder rule, Receipt receipt)
    {
        if (receipt.Kind!=rule.Kind || receipt.Id!=rule.Id || !state.Devices.Contains(receipt.Device) || receipt.Device.Owner!=rule.Owner ||
            !ReferenceEquals(rule,ReminderSchedule.Resolve(state.Rules.Where(r=>ReminderSchedule.SamePlan(r,rule)),receipt.Origin)) ||
            state.Receipts.Contains(receipt)) return false;
        // Also recognise receipts issued by the original fixed-clock sender.
        if (state.Sent.Any(d=>d.Day==receipt.Origin && d.Device==receipt.Device &&
            ReminderSchedule.SamePlan(d.Rule,rule) && d.Rule.Time==TimeOnly.FromDateTime(receipt.Slot))) return false;
        state.Receipts.RemoveAll(d=>d.Slot<receipt.Slot.AddDays(-2));
        state.Sent.RemoveAll(d=>d.Day<receipt.Origin.AddDays(-2));
        state.Receipts.Add(receipt);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (!store.Enabled) return;
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30),clock);
        do
        {
            try
            {
                var now=clock.GetUtcNow();
                var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now,London).DateTime);
                var state=store.Read(s=>s);
                foreach(var owner in state.Devices.Select(d=>d.Owner).Distinct())
                {
                    var groups=state.Rules.Where(r=>r.Owner==owner).GroupBy(r=>(r.Kind,r.Id))
                        .Where(g=>g.Any(r=>!r.Off && (r.Future || r.Date==null || r.Date>=today.AddDays(-31) && r.Date<=today.AddDays(1)) && (r.Mode!="whole" || r.Time==null ||
                            Due(today.ToDateTime(r.Time.Value),now) || Due(today.AddDays(-1).ToDateTime(r.Time.Value),now)))).ToArray();
                    if (groups.Length==0) continue;
                    using var scope=scopes.CreateScope();
                    var services=scope.ServiceProvider;
                    services.GetRequiredService<PlanWorkerOwner>().Id=owner;
                    if (!await services.GetRequiredService<PlannerIdentityDbContext>().Users.AnyAsync(u=>u.Id==owner && u.IsEnabled,token)) continue;
                    foreach (var group in groups)
                    {
                        try { await Dispatch(services,group,state.Devices.Where(d=>d.Owner==owner),today,token); }
                        catch (Exception) when (!token.IsCancellationRequested) { log.LogWarning("Could not check a plan's reminders."); }
                    }
                }
            }
            catch (Exception) when (!token.IsCancellationRequested) { log.LogError("Could not load reminder accounts or storage."); }
        } while (await timer.WaitForNextTickAsync(token));
    }

    private async Task Dispatch(IServiceProvider services,IGrouping<(string Kind,int Id),Reminder> rules,
        IEnumerable<BrowserDevice> devices, DateOnly today,CancellationToken token)
    {
        var projection=services.GetRequiredService<ReminderProjection>();
        var sender=services.GetRequiredService<ReminderSender>();
        var queue=new List<(Receipt Receipt,string Payload)>();
        using (await services.GetRequiredService<PlanHistoryCoordinator>().EnterAsync(token))
        {
            // Tomorrow's first item can have an advance reminder due this evening.
            var plans=await projection.Load(rules.Key.Kind,rules.Key.Id,today.AddDays(-31),today.AddDays(1),false,token);
            foreach (var plan in plans)
            {
                var rule=ReminderSchedule.Resolve(rules,plan.Origin);
                if (rule==null || rule.Off) continue;
                foreach (var notice in ReminderSchedule.Expand(plan,rule))
                {
                    if (!Due(notice.Slot,clock.GetUtcNow())) continue;
                    foreach (var device in devices)
                    {
                        var receipt=new Receipt(device,rule.Kind,rule.Id,plan.Origin,notice.Slot);
                        if (!store.Change(s=>Claim(s,rule,receipt))) continue;
                        queue.Add((receipt,store.Read(s=>ReminderSender.Payload(notice,receipt,s.HideDetails.Contains(rule.Owner)))));
                    }
                }
            }
        }
        foreach (var (receipt,payload) in queue)
        {
            try { await sender.SendAsync(receipt.Device,payload,token); }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                log.LogWarning("Push delivery failed. Retrying within the reminder window.");
                store.Change(s=>s.Receipts.Remove(receipt));
            }
        }
    }
}
