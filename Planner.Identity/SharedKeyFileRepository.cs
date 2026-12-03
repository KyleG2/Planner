// Planner.Identity/SharedKeyFileRepository.cs
// Shared login-key publication used when certificate protection is configured. Atomic in-directory
// writes preserve Unix group readability between the MVC and API service accounts.

using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Logging;

namespace Planner.Identity;

/// <summary>Atomically publishes encrypted keys readable by both service accounts.</summary>
public sealed class SharedKeyFileRepository(DirectoryInfo directory, ILoggerFactory loggerFactory)
    : FileSystemXmlRepository(directory, loggerFactory)
{
    /// <summary>
    /// Writes an encrypted key in the shared directory, flushes it and atomically publishes it with
    /// service-group read access on Unix.
    /// </summary>
    public override void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);
        var name = !string.IsNullOrEmpty(friendlyName) && friendlyName.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? friendlyName : Guid.NewGuid().ToString();
        Directory.Create();
        var temporary = Path.Combine(Directory.FullName, Guid.NewGuid() + ".tmp");
        var final = Path.Combine(Directory.FullName, name + ".xml");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        // The built-in repository moves a 0600 file from /tmp, losing group access.
        // Create here instead: the server's setgid directory supplies planner-keys
        // as the group, with read access present BEFORE the atomic publication.
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
        try
        {
            using (var stream = new FileStream(temporary, options))
            {
                element.Save(stream);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, final);
        }
        finally { File.Delete(temporary); }
    }
}
