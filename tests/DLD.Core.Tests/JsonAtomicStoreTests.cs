using DLD.Core.Models;
using DLD.Core.Storage;
using Xunit;

namespace DLD.Core.Tests;

public sealed class JsonAtomicStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "dld_disk_tests_" + Guid.NewGuid().ToString("N"));

    public JsonAtomicStoreTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void WriteAtomic_And_TryRead_RoundTripsWithoutLeavingTmpFile()
    {
        string path = Path.Combine(_tempDir, "settings.json");
        var original = new UserSettings
        {
            Opacity = 0.82,
            LockPosition = true,
            LowFreeSpaceWarningPercent = 20
        };

        JsonAtomicStore.WriteAtomic(path, original);
        var loaded = JsonAtomicStore.TryRead<UserSettings>(path);

        Assert.NotNull(loaded);
        Assert.Equal(0.82, loaded!.Opacity);
        Assert.True(loaded.LockPosition);
        Assert.Equal(20, loaded.LowFreeSpaceWarningPercent);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
    }

    [Fact]
    public void TryRead_CorruptedOrTruncatedJson_ReturnsNullWithoutThrowing()
    {
        string path = Path.Combine(_tempDir, "corrupted.json");
        File.WriteAllText(path, "{ \"Opacity\": 0.9, \"LockPos");

        var loaded = JsonAtomicStore.TryRead<UserSettings>(path);

        Assert.Null(loaded);
    }

    [Fact]
    public void TryRead_MissingFile_ReturnsNull()
    {
        string path = Path.Combine(_tempDir, "does_not_exist.json");

        var loaded = JsonAtomicStore.TryRead<UserSettings>(path);

        Assert.Null(loaded);
    }

    [Fact]
    public void HistoryLogStore_AppendIfDue_ThrottlesWithin6HoursAndPrunesOlderThan365Days()
    {
        string path = Path.Combine(_tempDir, "history.jsonl");
        var now = new DateTimeOffset(2026, 12, 12, 18, 0, 0, TimeSpan.Zero);

        var oldEntry = new HealthHistoryEntry(now.AddDays(-370), "DISK-A", 99, 1, 100, 100_000_000_000UL, 0, 40);
        var recentEntry = new HealthHistoryEntry(now.AddHours(-2), "DISK-A", 98, 2, 100, 120_000_000_000UL, 0, 41);
        var tooSoonEntry = new HealthHistoryEntry(now, "DISK-A", 98, 2, 100, 125_000_000_000UL, 0, 42);
        var otherDiskEntry = new HealthHistoryEntry(now, "DISK-B", 95, 5, 100, 200_000_000_000UL, 0, 39);

        HistoryLogStore.AppendIfDue(path, [oldEntry], nowUtc: now.AddDays(-370));
        HistoryLogStore.AppendIfDue(path, [recentEntry], nowUtc: now.AddHours(-2));
        HistoryLogStore.AppendIfDue(path, [tooSoonEntry, otherDiskEntry], nowUtc: now);

        var all = HistoryLogStore.ReadAll(path);

        Assert.Equal(2, all.Count);
        Assert.DoesNotContain(all, e => e.CapturedAtUtc == oldEntry.CapturedAtUtc);
        Assert.Contains(all, e => e.DiskId == "DISK-A" && e.CapturedAtUtc == recentEntry.CapturedAtUtc);
        Assert.Contains(all, e => e.DiskId == "DISK-B" && e.CapturedAtUtc == otherDiskEntry.CapturedAtUtc);
    }
}
