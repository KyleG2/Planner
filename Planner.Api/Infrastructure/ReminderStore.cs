using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using WebPush;

namespace Planner.Api.Infrastructure;

public sealed record ItemReminder(string Path, TimeOnly? Time = null, int? Before = null);
public sealed record Reminder(Guid Owner, string Kind, int Id, DateOnly? Date, TimeOnly? Time,
    string Mode = "whole", int? Before = null, bool IncludeStart = false, ItemReminder[]? Items = null, bool Future = false)
{
    public bool Off => Mode == "whole" && Time is null && Before is null;
}
public sealed record Receipt(BrowserDevice Device, string Kind, int Id, DateOnly Origin, DateTime Slot);
public sealed record BrowserDevice(Guid Owner, string Endpoint, string P256dh, string Auth);
public sealed record Delivery(BrowserDevice Device, Reminder Rule, DateOnly Day);

// One API process, like PlanHistoryCoordinator. Persist devices, exceptions, VAPID identity
// and delivery receipts together. Never put subscription keys in the public web root.
public sealed class ReminderStore
{
    public sealed record State(string PublicKey, string PrivateKey)
    {
        public List<BrowserDevice> Devices { get; init; } = [];
        // Missing on older files means details are shown by default.
        public HashSet<Guid> HideDetails { get; init; } = [];
        public List<Reminder> Rules { get; init; } = [];
        public List<Receipt> Receipts { get; init; } = [];
        public List<Delivery> Sent { get; init; } = [];
    }

    private readonly Lock gate = new();
    private readonly IDataProtector protector;
    private readonly string file;
    private State? current;
    public string Subject { get; }
    public bool Enabled { get; }

    public ReminderStore(IConfiguration config, IHostEnvironment env, IDataProtectionProvider provider)
    {
        protector = provider.CreateProtector("Planner.Reminders.v1");
        var directory = config["PlannerPush:Directory"];
        Subject = config["PlannerPush:Subject"] ?? (env.IsDevelopment() ? "mailto:planner@example.org" : "");
        Enabled = !config.GetValue<bool>("PlannerDemo:Enabled") &&
            config.GetValue("PlannerPush:Enabled", env.IsDevelopment()) &&
            (env.IsDevelopment() || !string.IsNullOrWhiteSpace(directory)) &&
            Uri.TryCreate(Subject, UriKind.Absolute, out var uri) && uri.Scheme is "mailto" or "https";
        file = Path.Combine(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Planner", "Push"), "subscriptions.bin");
    }

    public T Read<T>(Func<State,T> read)
    {
        lock (gate) return read(current ??= Load());
    }

    public bool Change(Func<State,bool> change)
    {
        lock (gate)
        {
            var old = current ??= Load();
            var next = old with { HideDetails = [..old.HideDetails], Devices = [..old.Devices], Rules = [..old.Rules], Sent = [..old.Sent], Receipts = [..old.Receipts] };
            if (!change(next)) return false;
            Save(next);
            current = next;
            return true;
        }
    }

    private State Load()
    {
        if (!Enabled) throw new InvalidOperationException("Push is disabled.");
        if (File.Exists(file))
            return JsonSerializer.Deserialize<State>(protector.Unprotect(File.ReadAllBytes(file))) ?? throw new InvalidDataException();
        var keys = VapidHelper.GenerateVapidKeys();
        var state = new State(keys.PublicKey, keys.PrivateKey);
        Save(state);
        return state;
    }

    private void Save(State state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file + ".tmp", protector.Protect(JsonSerializer.SerializeToUtf8Bytes(state)));
        File.Move(file + ".tmp", file, true);
    }
}
