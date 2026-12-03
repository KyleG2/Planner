// Planner.Accounts/Program.cs
// Administrator account console. Initializes account storage and explicitly creates,
// enables/disables or resets users through Planner.Identity; it is separate from web startup.

using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity;

// This utility runs only on the administrator's machine. No account-management API is exposed.
var connection = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=PlannerDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
var services = new ServiceCollection();
services.AddLogging();
services.AddDbContext<PlannerIdentityDbContext>(o => o.UseSqlServer(connection));
services.AddIdentityCore<PlannerUser>(o =>
{
    o.Password.RequiredLength = 12; o.Password.RequireDigit = false; o.Password.RequireLowercase = false;
    o.Password.RequireUppercase = false; o.Password.RequireNonAlphanumeric = false;
}).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<PlannerIdentityDbContext>();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<PlannerIdentityDbContext>();
var manager = scope.ServiceProvider.GetRequiredService<UserManager<PlannerUser>>();
var action = args.FirstOrDefault()?.ToLowerInvariant();
if (action == "schema")
{
    Console.WriteLine(db.Database.GenerateCreateScript());
    return;
}
if (action == "init")
{
    await db.Database.OpenConnectionAsync();
    using var exists = db.Database.GetDbConnection().CreateCommand();
    exists.CommandText = "SELECT OBJECT_ID(N'[Identity].[AspNetUsers]')";
    if (await exists.ExecuteScalarAsync() is DBNull)
    {
        // GenerateCreateScript contains GO batches. Keep all batches in one transaction.
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var batch in System.Text.RegularExpressions.Regex.Split(db.Database.GenerateCreateScript(), @"^GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline))
            if (!string.IsNullOrWhiteSpace(batch)) await db.Database.ExecuteSqlRawAsync(batch);
        await transaction.CommitAsync();
    }
    Console.WriteLine("Identity account tables are ready. Next: create <username> (use --claim-existing for the first owner).");
    return;
}
if (action is not ("create" or "reset-password" or "disable" or "enable") || args.Length < 2)
{
    Console.WriteLine("Planner.Accounts init | create <username> [--claim-existing] | reset-password <username> | disable <username> | enable <username>\nSet PLANNER_ADMIN_CONNECTION to choose the database. Passwords are requested securely, never as arguments.");
    return;
}
var username = args[1].Trim();
var account = await manager.FindByNameAsync(username);
if (action == "create" && account is not null) throw new InvalidOperationException("That username already exists.");
if (action != "create" && account is null) throw new InvalidOperationException("Account not found.");
IdentityResult result;
if (action is "create" or "reset-password")
{
    var password = ReadPassword("Password (at least 12 characters): ");
    if (password != ReadPassword("Repeat password: ")) throw new InvalidOperationException("Passwords did not match.");
    if (password.Length > 256) throw new InvalidOperationException("Use at most 256 characters.");
    if (action == "create")
    {
        account = new PlannerUser { Id = args.Contains("--claim-existing") ? Guid.Parse("00000000-0000-0000-0000-000000000001") : Guid.NewGuid(), UserName = username };
        result = await manager.CreateAsync(account, password);
    }
    else
    {
        // The administrator is already authenticated by access to this utility/database.
        // Use Identity's validators and hasher; never put a plain-text password in SQL.
        foreach (var validator in manager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(manager, account!, password);
            if (!validation.Succeeded) throw new InvalidOperationException(string.Join(" ", validation.Errors.Select(e => e.Description)));
        }
        account!.PasswordHash = manager.PasswordHasher.HashPassword(account, password);
        account.SecurityStamp = Guid.NewGuid().ToString();
        account.LockoutEnd = null; account.AccessFailedCount = 0;
        result = await manager.UpdateAsync(account);
    }
}
else
{
    account!.IsEnabled = action == "enable";
    account.SecurityStamp = Guid.NewGuid().ToString();
    result = await manager.UpdateAsync(account);
}
if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
if (action == "create")
{
    await using var sql = new SqlConnection(connection); await sql.OpenAsync();
    using var command = sql.CreateCommand();
    command.CommandText = "EXEC [PlanningInternal].[ProvisionOwner] @OwnerId, @ClaimExisting";
    command.Parameters.AddWithValue("@OwnerId", account!.Id);
    command.Parameters.AddWithValue("@ClaimExisting", args.Contains("--claim-existing"));
    try { await command.ExecuteNonQueryAsync(); }
    catch { await manager.DeleteAsync(account); throw; }
}
Console.WriteLine($"{action} succeeded for {username}. Account ID: {account!.Id}");

// Reads an administrator-supplied password without echoing characters into the console.
static string ReadPassword(string prompt)
{
    if (Console.IsInputRedirected) throw new InvalidOperationException("Use an interactive terminal so the password is not echoed or stored in shell history.");
    Console.Write(prompt); var text = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; }
        else if (!char.IsControl(key.KeyChar) && text.Length < 257) text.Append(key.KeyChar);
    }
    Console.WriteLine(); return text.ToString();
}
