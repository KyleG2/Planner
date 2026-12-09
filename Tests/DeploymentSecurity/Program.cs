// Run only against the retained synthetic LocalDB demo fixture; all alterations are rolled back.
using Microsoft.Data.SqlClient;
using Planner.Deployment;
using System.Text.RegularExpressions;

var fixture = args.Length == 0 ? "Planner_Acceptance_20261203_143457_DemoTest" : args[0];
if (!Regex.IsMatch(fixture, @"^Planner_Acceptance_\d{8}_\d{6}_DemoTest$", RegexOptions.CultureInvariant))
    throw new InvalidOperationException("Use an isolated Planner_Acceptance_<date>_<time>_DemoTest LocalDB fixture.");
var settings = new SqlConnectionStringBuilder
{
    DataSource = @"(localdb)\MSSQLLocalDB", InitialCatalog = fixture,
    IntegratedSecurity = true, Pooling = false
};
await using var connection = new SqlConnection(settings.ConnectionString);
await connection.OpenAsync();
await SchemaSecurity.CheckAsync(connection);
Console.WriteLine("PASS: the current isolated schema has complete owner isolation.");

foreach (var (description, statement) in new[]
{
    ("disabled base policy", "ALTER SECURITY POLICY [PlanningInternal].[OwnerPolicy] WITH (STATE=OFF)"),
    ("disabled history policy", "ALTER SECURITY POLICY [PlanningInternal].[PlanHistoryOwnerPolicy] WITH (STATE=OFF)"),
    ("disabled draft policy", "ALTER SECURITY POLICY [PlanningInternal].[EditorDraftOwnerPolicy] WITH (STATE=OFF)"),
    ("missing history filter", "ALTER SECURITY POLICY [PlanningInternal].[PlanHistoryOwnerPolicy] DROP FILTER PREDICATE ON [Planning].[DailyPlanHistory]")
})
{
    await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
    try
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync();
        try
        {
            await SchemaSecurity.CheckAsync(connection, transaction);
            throw new InvalidOperationException("The check accepted " + description);
        }
        catch (SqlException error) when (error.Number == 51000)
        {
            Console.WriteLine("PASS: rejected " + description + ".");
        }
    }
    finally { await transaction.RollbackAsync(); }
    await SchemaSecurity.CheckAsync(connection);
}
Console.WriteLine("Isolated schema-security checks passed; all alterations were rolled back.");
