using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace SigmaStudio.Bridge;

/// <summary>
/// Finds the locally installed classic SigmaStudio 4.7 server assembly without
/// copying any Analog Devices binary into the repository.
/// Discovery order: explicit path, explicit install directory, uninstall
/// registry entries (4.7 ranked before other SigmaStudio installs), common
/// default locations, then a bounded recursive search under Program Files.
/// </summary>
internal static class SigmaStudioInstallLocator
{
    private const string ServerDllName = "Analog.SigmaStudioServer.dll";

    public static string? FindServerDll(string? configuredPath = null, string? configuredInstallPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath)) return Path.GetFullPath(configuredPath);
        foreach (var directory in CandidateInstallDirectories(configuredInstallPath))
        {
            var dll = Path.Combine(directory, ServerDllName);
            if (File.Exists(dll)) return dll;
        }
        foreach (var root in ProgramRoots())
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var match = Directory.EnumerateFiles(root, ServerDllName, SearchOption.AllDirectories).FirstOrDefault();
                if (match is not null) return match;
            }
            catch
            {
                // A permission-denied subfolder must not prevent the remaining roots from being searched.
            }
        }
        return null;
    }

    public static string? FindInstallDirectory(string? configuredInstallPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredInstallPath) && Directory.Exists(configuredInstallPath)) return Path.GetFullPath(configuredInstallPath);
        foreach (var directory in CandidateInstallDirectories(null))
        {
            if (File.Exists(Path.Combine(directory, ServerDllName))) return directory;
        }
        return null;
    }

    private static IEnumerable<string> CandidateInstallDirectories(string? configuredInstallPath)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(configuredInstallPath) && Directory.Exists(configuredInstallPath) && seen.Add(Path.GetFullPath(configuredInstallPath)))
            yield return Path.GetFullPath(configuredInstallPath);

        foreach (var directory in RegistryInstallDirectories())
            if (seen.Add(directory)) yield return directory;

        foreach (var root in ProgramRoots())
        {
            foreach (var candidate in new[] { Path.Combine(root, "Analog Devices", "SigmaStudio 4.7"), Path.Combine(root, "Analog Devices", "SigmaStudio 4.6"), Path.Combine(root, "SigmaStudio 4.7") })
            {
                if (Directory.Exists(candidate) && seen.Add(candidate)) yield return candidate;
            }
        }
    }

    private static IEnumerable<string> RegistryInstallDirectories()
    {
        var found = new List<(int Rank, string Path)>();
        var roots = new[]
        {
            Tuple.Create(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            Tuple.Create(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            Tuple.Create(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };
        foreach (var (hive, uninstallPath) in roots)
        {
            try
            {
                using var uninstall = hive.OpenSubKey(uninstallPath);
                if (uninstall is null) continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var item = uninstall.OpenSubKey(name);
                    if (item is null) continue;
                    var displayName = item.GetValue("DisplayName") as string;
                    var location = item.GetValue("InstallLocation") as string;
                    if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(location)) continue;
                    if (displayName!.IndexOf("SigmaStudio", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (displayName.IndexOf("SigmaStudio+", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (!Directory.Exists(location!)) continue;
                    var rank = displayName.IndexOf("4.7", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
                    found.Add((rank, location!.TrimEnd('\\', '/')));
                }
            }
            catch
            {
                // Registry access can be denied by policy; fall back to default paths.
            }
        }
        return found.OrderBy(entry => entry.Rank).Select(entry => entry.Path).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string[] ProgramRoots() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        }.Where(root => !string.IsNullOrWhiteSpace(root)).ToArray();
}
