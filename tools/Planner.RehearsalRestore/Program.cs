// Explicitly creates one retained backup and one restricted, separately named rehearsal database.
// This tool never migrates, drops, replaces or deletes a database or file.
using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 4) throw new SafeError("Supply source, rehearsal target, empty backup directory and data directory.");
    var (source, target) = (args[0], args[1]);
    var testName = new Regex(@"^Planner_Rehearsal_20[0-9]{6}_[0-9]{6}_CopyTest$", RegexOptions.CultureInvariant);
    if (!testName.IsMatch(target) || source == target)
        throw new SafeError("The rehearsal target name is invalid.");
    var raw = Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")
        ?? throw new SafeError("The private SQL administrator connection is not configured.");
    var connectionString = new SqlConnectionStringBuilder(raw) { InitialCatalog = "master", Pooling = false };
    if (OperatingSystem.IsWindows())
    {
        if (!testName.IsMatch(source) || !connectionString.IntegratedSecurity ||
            !string.Equals(connectionString.DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new SafeError("Windows rehearsals require a synthetic LocalDB source.");
    }
    else if (source != "PlannerDb" || connectionString.IntegratedSecurity ||
        !string.Equals(connectionString.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
        connectionString.TrustServerCertificate || connectionString.Encrypt == SqlConnectionEncryptOption.Optional)
        throw new SafeError("The personal source must use the reviewed encrypted local connection.");

    var backupDirectory = ExistingDirectory(args[2]);
    var dataDirectory = ExistingDirectory(args[3]);
    if (!OperatingSystem.IsWindows())
    {
        if (!backupDirectory.StartsWith("/var/opt/mssql/backup/planner-rehearsals/", StringComparison.Ordinal) ||
            !dataDirectory.StartsWith("/var/opt/mssql/data/planner-rehearsals/", StringComparison.Ordinal))
            throw new SafeError("Rehearsal files must use the reviewed SQL Server directories.");
        const UnixFileMode shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                                    UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((File.GetUnixFileMode(backupDirectory) & shared) != 0 || (File.GetUnixFileMode(dataDirectory) & shared) != 0)
            throw new SafeError("The rehearsal directories are not private.");
    }
    if (Directory.EnumerateFileSystemEntries(backupDirectory).Any())
        throw new SafeError("Use a new empty backup directory.");
    var backup = Path.Combine(backupDirectory, "rehearsal-source.bak");
    if (File.Exists(backup)) throw new SafeError("The backup file already exists.");

    await using var connection = new SqlConnection(connectionString.ConnectionString);
    await connection.OpenAsync();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT DB_ID(@source), DB_ID(@target), " +
            "(SELECT COALESCE(SUM(CONVERT(BIGINT,size))*8192,0) FROM sys.master_files WHERE database_id=DB_ID(@source))";
        command.Parameters.AddWithValue("@source", source);
        command.Parameters.AddWithValue("@target", target);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        if (reader.IsDBNull(0) || !reader.IsDBNull(1))
            throw new SafeError("The source is missing or the rehearsal database already exists.");
        var sourceBytes = reader.GetInt64(2);
        if (sourceBytes <= 0) throw new SafeError("Unable to establish the source database size.");
        var backupDrive = DriveFor(backupDirectory);
        var dataDrive = DriveFor(dataDirectory);
        const long reserve = 2L * 1024 * 1024 * 1024;
        if (string.Equals(backupDrive.Name, dataDrive.Name, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            if (backupDrive.AvailableFreeSpace < checked(sourceBytes * 2 + reserve))
                throw new SafeError("Insufficient free disk space for a backup, restore and reserve.");
        }
        else if (backupDrive.AvailableFreeSpace < checked(sourceBytes + reserve) ||
                 dataDrive.AvailableFreeSpace < checked(sourceBytes + reserve))
            throw new SafeError("Insufficient free disk space on a rehearsal filesystem.");
    }

    // Restricted copies are not private from db_owner, dbcreator or sysadmin members.
    // Refuse unexpected database-owner memberships or elevated app logins before copying data.
    using (var command = connection.CreateCommand())
    {
        command.CommandText = $"""
            SELECT COUNT(*) FROM {Identifier(source)}.sys.database_role_members m
            JOIN {Identifier(source)}.sys.database_principals r ON r.principal_id=m.role_principal_id
            JOIN {Identifier(source)}.sys.database_principals u ON u.principal_id=m.member_principal_id
            WHERE r.name=N'db_owner' AND u.name<>N'dbo';
            SELECT COUNT(*) FROM sys.server_principals p
            WHERE p.name IN (N'PlannerWeb',N'PlannerApi',N'PlannerDemoWeb',N'PlannerDemoApi')
              AND (IS_SRVROLEMEMBER(N'sysadmin',p.name)=1 OR IS_SRVROLEMEMBER(N'dbcreator',p.name)=1);
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        if (reader.GetInt32(0) != 0) throw new SafeError("Unexpected database-owner members prevent a private rehearsal.");
        await reader.NextResultAsync();
        await reader.ReadAsync();
        if (reader.GetInt32(0) != 0) throw new SafeError("An application SQL login has elevated server access.");
    }

    // NOINIT never overwrites an existing backup set. The caller supplies a new private directory.
    await Execute(connection, $"BACKUP DATABASE {Identifier(source)} TO DISK=@path WITH COPY_ONLY,CHECKSUM,NOINIT,STOP_ON_ERROR", ("@path", backup));
    await Execute(connection, "RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM", ("@path", backup));
    var files = new List<(string Name, string Type, long Id)>();
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "RESTORE FILELISTONLY FROM DISK=@path";
        command.Parameters.AddWithValue("@path", backup);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            files.Add((reader["LogicalName"].ToString()!, reader["Type"].ToString()!, Convert.ToInt64(reader["FileId"])));
    }
    if (files.Count == 0 || files.Any(file => file.Type is not ("D" or "L")))
        throw new SafeError("The backup contains unsupported database file types.");
    using (var command = connection.CreateCommand())
    {
        command.CommandTimeout = 600;
        command.Parameters.AddWithValue("@path", backup);
        var moves = new List<string>();
        foreach (var file in files)
        {
            var suffix = file.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var physical = Path.Combine(dataDirectory, target + "_" + suffix + (file.Type == "L" ? ".ldf" : ".mdf"));
            if (File.Exists(physical) || Directory.Exists(physical) || new FileInfo(physical).LinkTarget is not null)
                throw new SafeError("A rehearsal database file already exists.");
            moves.Add("MOVE @logical" + suffix + " TO @physical" + suffix);
            command.Parameters.AddWithValue("@logical" + suffix, file.Name);
            command.Parameters.AddWithValue("@physical" + suffix, physical);
        }
        command.CommandText = $"RESTORE DATABASE {Identifier(target)} FROM DISK=@path WITH CHECKSUM,RECOVERY,RESTRICTED_USER," + string.Join(',', moves);
        await command.ExecuteNonQueryAsync();
    }
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT user_access_desc FROM sys.databases WHERE name=@target";
        command.Parameters.AddWithValue("@target", target);
        if (!string.Equals((string?)await command.ExecuteScalarAsync(), "RESTRICTED_USER", StringComparison.Ordinal))
            throw new SafeError("The restored database does not have restricted access.");
    }
    Console.WriteLine("A checksum-verified backup and a separate restricted rehearsal database were created and retained.");
    Console.WriteLine("Rehearsal database: " + target);
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        SafeError safe => safe.Message,
        SqlException sql => $"SQL Server operation failed (SQL {sql.Number}). Retain all rehearsal files and stop.",
        _ => "Rehearsal preparation failed. Retain all rehearsal files and stop."
    });
    Environment.ExitCode = 1;
}

static string ExistingDirectory(string path)
{
    if (!Path.IsPathFullyQualified(path)) throw new SafeError("Rehearsal directories must be absolute paths.");
    path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    if (!Directory.Exists(path)) throw new SafeError("A rehearsal directory is missing.");
    for (var item = new DirectoryInfo(path); item is not null; item = item.Parent)
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new SafeError("Rehearsal directories cannot use symbolic links.");
    return path;
}

static async Task Execute(SqlConnection connection, string sql, params (string Name, string Value)[] parameters)
{
    using var command = connection.CreateCommand();
    command.CommandTimeout = 600;
    command.CommandText = sql;
    foreach (var (name, value) in parameters) command.Parameters.Add(name, SqlDbType.NVarChar, -1).Value = value;
    await command.ExecuteNonQueryAsync();
}

static string Identifier(string value) => "[" + value.Replace("]", "]]") + "]";

static DriveInfo DriveFor(string path)
{
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    return DriveInfo.GetDrives().Where(drive =>
    {
        var root = drive.RootDirectory.FullName;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.Equals(Path.TrimEndingDirectorySeparator(root), comparison) || path.StartsWith(prefix, comparison);
    }).OrderByDescending(drive => drive.RootDirectory.FullName.Length).FirstOrDefault()
        ?? throw new SafeError("Unable to establish a rehearsal filesystem's free space.");
}

sealed class SafeError(string message) : Exception(message);
