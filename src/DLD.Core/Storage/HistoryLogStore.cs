using System.Text.Json;
using DLD.Core.Models;

namespace DLD.Core.Storage;

public static class HistoryLogStore
{
    private static readonly TimeSpan DefaultMinInterval = TimeSpan.FromHours(6);

    private static readonly JsonSerializerOptions LineOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<HealthHistoryEntry> ReadAll(string path)
    {
        if (!File.Exists(path))
        {
            return Array.Empty<HealthHistoryEntry>();
        }

        var result = new List<HealthHistoryEntry>();
        try
        {
            foreach (string line in File.ReadLines(path))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var entry = JsonSerializer.Deserialize<HealthHistoryEntry>(line, LineOptions);
                    if (entry is not null)
                    {
                        result.Add(entry);
                    }
                }
                catch
                {
                    // Skip corrupted line without losing remaining history
                }
            }
        }
        catch
        {
            return Array.Empty<HealthHistoryEntry>();
        }

        return result;
    }

    public static void AppendIfDue(
        string path,
        IEnumerable<HealthHistoryEntry> incomingEntries,
        TimeSpan? minInterval = null,
        int retentionDays = 365,
        DateTimeOffset? nowUtc = null,
        bool grantUsersReadAccess = false)
    {
        TimeSpan interval = minInterval ?? DefaultMinInterval;
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        DateTimeOffset cutoff = now.AddDays(-retentionDays);

        var existing = ReadAll(path)
            .Where(e => e.CapturedAtUtc >= cutoff)
            .ToList();

        var latestByDisk = existing
            .GroupBy(e => e.DiskId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(x => x.CapturedAtUtc), StringComparer.OrdinalIgnoreCase);

        bool changed = existing.Count != (File.Exists(path) ? ReadAll(path).Count : 0);

        foreach (var entry in incomingEntries)
        {
            if (entry.CapturedAtUtc < cutoff)
            {
                continue;
            }

            if (latestByDisk.TryGetValue(entry.DiskId, out DateTimeOffset lastTime) &&
                (entry.CapturedAtUtc - lastTime) < interval)
            {
                continue;
            }

            existing.Add(entry);
            latestByDisk[entry.DiskId] = entry.CapturedAtUtc;
            changed = true;
        }

        if (!changed && File.Exists(path))
        {
            return;
        }

        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var lines = existing
                .OrderBy(e => e.CapturedAtUtc)
                .Select(e => JsonSerializer.Serialize(e, LineOptions));
            File.WriteAllLines(tempPath, lines);
            File.Move(tempPath, path, overwrite: true);

            if (grantUsersReadAccess)
            {
                try
                {
                    var fi = new FileInfo(path);
                    var sec = fi.GetAccessControl();
                    var sid = new System.Security.Principal.SecurityIdentifier(
                        System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
                    sec.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                        sid,
                        System.Security.AccessControl.FileSystemRights.ReadAndExecute,
                        System.Security.AccessControl.AccessControlType.Allow));
                    fi.SetAccessControl(sec);
                }
                catch { /* best effort */ }
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best effort */ }
            }
        }
    }
}
