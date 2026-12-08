// Retains a backup and a separate RESTRICTED_USER copy of a migrated rehearsal database.
// This tool never accepts a live source, opens the copy for app access, deletes or replaces data.
using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 3) throw new SafeError("Supply a migrated copy and new private backup and data directories.");
    var match = Regex.Match(args[0], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_CopyTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new SafeError("The migrated rehearsal database name is invalid.");
    var source = args[0];
    var stamp = match.Groups[1].Value;
    var target = "Planner_Rehearsal_" + stamp + "_AppTest";
    var backupDirectory = ExistingDirectory(args[1]);
    var dataDirectory = ExistingDirectory(args[2]);
    if (Directory.EnumerateFileSystemEntries(backupDirectory).Any() || Directory.EnumerateFileSystemEntries(dataDirectory).Any())
        throw new SafeError("The app-copy directories must be new and empty.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var settings = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!settings.IntegratedSecurity || !string.Equals(settings.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows checks require the local synthetic SQL instance.");
    }
    else
    {
        const UnixFileMode shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                                    UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if (backupDirectory != "/var/opt/mssql/backup/planner-rehearsals/" + stamp + "-app" ||
            dataDirectory != "/var/opt/mssql/data/planner-rehearsals/" + stamp + "-app" ||
            (File.GetUnixFileMode(backupDirectory) & shared) != 0 || (File.GetUnixFileMode(dataDirectory) & shared) != 0 ||
            settings.IntegratedSecurity || !string.Equals(settings.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
            settings.TrustServerCertificate || settings.Encrypt == SqlConnectionEncryptOption.Optional)
            throw new SafeError("The app-copy paths or SQL connection are not the reviewed private local configuration.");
    }
    if (string.Equals(backupDirectory, dataDirectory, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        throw new SafeError("Use separate backup and data directories.");
    var backup = Path.Combine(backupDirectory, "migrated-copy.bak");
    if (File.Exists(backup) || new FileInfo(backup).LinkTarget is not null)
        throw new SafeError("An app-copy backup already exists.");

    await using var connection = new SqlConnection(settings.ConnectionString);
    await connection.OpenAsync();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = """
            SELECT user_access_desc,DB_ID(@target),
              (SELECT COALESCE(SUM(CONVERT(BIGINT,size))*8192,0) FROM sys.master_files WHERE database_id=DB_ID(@source))
            FROM sys.databases WHERE name=@source;
            """;
        command.Parameters.AddWithValue("@source", source);
        command.Parameters.AddWithValue("@target", target);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetString(0) != "RESTRICTED_USER" || !reader.IsDBNull(1))
            throw new SafeError("The source is not restricted or the app-copy database already exists.");
        var bytes = reader.GetInt64(2);
        if (bytes <= 0) throw new SafeError("Unable to establish the source database size.");
        var backupDrive = DriveFor(backupDirectory);
        var dataDrive = DriveFor(dataDirectory);
        const long reserve = 2L * 1024 * 1024 * 1024;
        var same = string.Equals(backupDrive.Name, dataDrive.Name, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        if (same ? backupDrive.AvailableFreeSpace < checked(bytes * 2 + reserve)
                 : backupDrive.AvailableFreeSpace < checked(bytes + reserve) || dataDrive.AvailableFreeSpace < checked(bytes + reserve))
            throw new SafeError("There is not enough disk space for the backup, copy and reserve.");
    }

    // A restricted database is accessible to db_owner, dbcreator and sysadmin. Refuse a copy
    // when the inherited database owners or application server roles would make it less private.
    using (var command = connection.CreateCommand())
    {
        command.CommandText = $"""
            SELECT COUNT(*) FROM {Id(source)}.sys.database_role_members m
            JOIN {Id(source)}.sys.database_principals r ON r.principal_id=m.role_principal_id
            JOIN {Id(source)}.sys.database_principals u ON u.principal_id=m.member_principal_id
            WHERE r.name=N'db_owner' AND u.name<>N'dbo';
            SELECT COUNT(*) FROM sys.server_principals p
            WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi')
              AND (IS_SRVROLEMEMBER(N'sysadmin',p.name)=1 OR IS_SRVROLEMEMBER(N'dbcreator',p.name)=1);
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        if (reader.GetInt32(0) != 0) throw new SafeError("Unexpected database owners prevent a private app copy.");
        await reader.NextResultAsync();
        await reader.ReadAsync();
        if (reader.GetInt32(0) != 0) throw new SafeError("An application SQL login has elevated server access.");
    }

    await Execute(connection, $"BACKUP DATABASE {Id(source)} TO DISK=@path WITH COPY_ONLY,CHECKSUM,NOINIT,STOP_ON_ERROR", ("@path", backup));
    await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", backup));
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "RESTORE HEADERONLY FROM DISK=@path";
        command.Parameters.AddWithValue("@path", backup);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || !string.Equals(reader["DatabaseName"].ToString(), source, StringComparison.Ordinal))
            throw new SafeError("The backup header does not match the rehearsal source.");
    }
    var files = new List<(string Name, string Type, long Id)>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "RESTORE FILELISTONLY FROM DISK=@path";
        command.Parameters.AddWithValue("@path", backup);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) files.Add((reader["LogicalName"].ToString()!, reader["Type"].ToString()!, Convert.ToInt64(reader["FileId"])));
    }
    if (files.Count == 0 || files.Any(file => file.Type is not ("D" or "L")))
        throw new SafeError("The rehearsal backup has unsupported database file types.");
    using (var command = connection.CreateCommand())
    {
        command.CommandTimeout = 600;
        command.Parameters.AddWithValue("@path", backup);
        var moves = new List<string>();
        foreach (var file in files)
        {
            var suffix = file.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var path = Path.Combine(dataDirectory, target + "_" + suffix + (file.Type == "L" ? ".ldf" : ".mdf"));
            if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
                throw new SafeError("An app-copy database file already exists.");
            moves.Add("MOVE @logical" + suffix + " TO @physical" + suffix);
            command.Parameters.AddWithValue("@logical" + suffix, file.Name);
            command.Parameters.AddWithValue("@physical" + suffix, path);
        }
        command.CommandText = $"RESTORE DATABASE {Id(target)} FROM DISK=@path WITH CHECKSUM,RECOVERY,RESTRICTED_USER," + string.Join(',', moves);
        await command.ExecuteNonQueryAsync();
    }
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@target";
        command.Parameters.AddWithValue("@target", target);
        if (!string.Equals((string?)await command.ExecuteScalarAsync(), "RESTRICTED_USER", StringComparison.Ordinal))
            throw new SafeError("The new app-copy database is not restricted.");
    }
    Console.WriteLine("Checksum-verified rehearsal backup and restricted application copy created and retained.");
    Console.WriteLine("Application copy: " + target);
    Console.WriteLine("The live planner and original rehearsal copy were not changed.");
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"App-copy preparation failed (SQL {sql.Number}). Retain the backup and any copy.",
        _ => "App-copy preparation failed. Retain the backup and any copy."
    });
    Environment.ExitCode = 1;
}

static string ExistingDirectory(string path)
{
    if (!Path.IsPathFullyQualified(path)) throw new SafeError("App-copy directories must be absolute.");
    path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    if (!Directory.Exists(path)) throw new SafeError("An app-copy directory is missing.");
    for (var item = new DirectoryInfo(path); item is not null; item = item.Parent)
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new SafeError("An app-copy path contains a symbolic link.");
    return path;
}
static async Task Execute(SqlConnection connection, string text, params (string Name, string Value)[] parameters)
{
    using var command = connection.CreateCommand(); command.CommandTimeout = 600; command.CommandText = text;
    foreach (var (name, value) in parameters) command.Parameters.Add(name, SqlDbType.NVarChar, -1).Value = value;
    await command.ExecuteNonQueryAsync();
}
static string Id(string name) => "[" + name.Replace("]", "]]") + "]";
static DriveInfo DriveFor(string path)
{
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    return DriveInfo.GetDrives().Where(d => {
        var root = d.RootDirectory.FullName;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.Equals(Path.TrimEndingDirectorySeparator(root), comparison) || path.StartsWith(prefix, comparison);
    }).OrderByDescending(d => d.RootDirectory.FullName.Length).FirstOrDefault()
        ?? throw new SafeError("Unable to establish app-copy filesystem free space.");
}
sealed class SafeError(string message) : Exception(message);
