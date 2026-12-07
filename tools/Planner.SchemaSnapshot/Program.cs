// Administrator-only schema inspection tool. It never publishes or modifies a database.
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Dac;

try
{
    if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]) || !args[0].EndsWith(".dacpac", StringComparison.OrdinalIgnoreCase))
        throw new SafeError("Provide one absolute path to a new .dacpac file in a private directory.");
    var output = Path.GetFullPath(args[0]);
    var directory = Path.GetDirectoryName(output)!;
    if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        throw new SafeError("The output directory must exist and must not be a symbolic link.");
    if (!OperatingSystem.IsWindows())
    {
        var mode = File.GetUnixFileMode(directory);
        const UnixFileMode otherAccess = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((mode & otherAccess) != 0)
            throw new SafeError("The output directory must not be accessible by group or others.");
    }
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("Administrator connection is not configured.");
    var database = Environment.GetEnvironmentVariable("PLANNER_DATABASE")
        ?? throw new SafeError("The database name is not configured.");
    var connection = new SqlConnectionStringBuilder(raw) { InitialCatalog = database, Pooling = false };
    var synthetic = Regex.IsMatch(database, @"^Planner_Acceptance_\d{8}_\d{6}_DemoTest$", RegexOptions.CultureInvariant);
    if (synthetic)
    {
        if (!connection.IntegratedSecurity || !string.Equals(connection.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("A synthetic fixture must use the local integrated-security test instance.");
    }
    else if (database != "PlannerDb" || !string.Equals(connection.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
        || connection.IntegratedSecurity || connection.TrustServerCertificate || connection.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The personal schema must use the reviewed local encrypted connection.");

    var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None };
    if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    using (var stream = new FileStream(output, options))
    {
        var dac = new DacServices(connection.ConnectionString);
        // Null table selection and ExtractAllTableData=false exclude all table rows.
        dac.Extract(stream, database, "PlannerSchema", new Version(1, 0, 0), tables: null,
            extractOptions: new DacExtractOptions { ExtractAllTableData = false, VerifyExtraction = true });
    }
    using var result = File.OpenRead(output);
    Console.WriteLine("Schema-only snapshot created in the private directory.");
    Console.WriteLine("SHA-256: " + Convert.ToHexString(SHA256.HashData(result)).ToLowerInvariant());
}
catch (Exception error)
{
    // Database and DacFx messages can contain connection details or schema text.
    Console.Error.WriteLine(error is SafeError ? error.Message : "Schema extraction failed; retain any incomplete output and review locally.");
    Environment.ExitCode = 1;
}

sealed class SafeError(string message) : Exception(message);

