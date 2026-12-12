using DLD.Core.Models;
using DLD.Helper.Optimizers;
using Xunit;

namespace DLD.Core.Tests;

public sealed class OptimizerCoordinatorTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "dld_opt_tests_" + Guid.NewGuid().ToString("N"));

    public OptimizerCoordinatorTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class FakeOptimizationAction : IOptimizationAction
    {
        public OptimizationId Id => OptimizationId.Hibernation;
        public string CurrentValue { get; set; } = "1";
        public string? LastRevertedValue { get; private set; }

        public OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null) =>
            new(
                Id,
                "Desativar Hibernação",
                "Libera espaço no SSD",
                "Remove Hibernar",
                true,
                CurrentValue == "0",
                backup.Entries.ContainsKey(OptimizerCoordinator.BuildKey(Id, targetVolume)),
                CurrentValue == "0" ? "Desativada" : "Ativa",
                targetVolume);

        public string CaptureCurrentState(string? targetVolume = null) => CurrentValue;

        public void Apply(string? targetVolume = null) => CurrentValue = "0";

        public void Revert(string originalState, string? targetVolume = null)
        {
            LastRevertedValue = originalState;
            CurrentValue = originalState;
        }
    }

    [Fact]
    public void Apply_FirstTime_SavesOriginalValueInBackup_AndReapplyDoesNotOverwriteOriginal()
    {
        string backupPath = Path.Combine(_tempDir, "optimizer_backup.json");
        var fake = new FakeOptimizationAction { CurrentValue = "1" };
        var coordinator = new OptimizerCoordinator([fake], backupPath);

        coordinator.Apply(OptimizationId.Hibernation);
        Assert.Equal("0", fake.CurrentValue);

        // Reapplying when already "0" MUST NOT overwrite the original "1" stored in backup
        coordinator.Apply(OptimizationId.Hibernation);

        coordinator.Revert(OptimizationId.Hibernation);
        Assert.Equal("1", fake.LastRevertedValue);
        Assert.Equal("1", fake.CurrentValue);
    }

    [Fact]
    public void Apply_WithCorruptedBackupFile_RecoversCleanlyWithoutCrashing()
    {
        string backupPath = Path.Combine(_tempDir, "optimizer_backup.json");
        File.WriteAllText(backupPath, "{ broken json !!!");

        var fake = new FakeOptimizationAction { CurrentValue = "1" };
        var coordinator = new OptimizerCoordinator([fake], backupPath);

        coordinator.Apply(OptimizationId.Hibernation);
        Assert.Equal("0", fake.CurrentValue);

        coordinator.Revert(OptimizationId.Hibernation);
        Assert.Equal("1", fake.CurrentValue);
    }

    [Fact]
    public void SearchIndexing_RejectsSystemDriveC()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SearchIndexingOptimization.ValidateTargetVolume("C:", systemDrive: "C:"));

        Assert.Contains("sistema", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SysMain_IsNotApplicable_WhenSystemDriveIsHdd()
    {
        var action = new SysMainOptimization(isSystemDriveSsdProvider: () => false);
        var status = action.CheckStatus(new OptimizerBackupFile());

        Assert.False(status.IsApplicable);
    }

    [Fact]
    public void SearchIndexing_ComVtableReadOnlyQuery_DoesNotCrash()
    {
        // Non-destructive read-only query validating ISearchManager -> ISearchCatalogManager -> ISearchCrawlScopeManager COM vtables
        bool? included = SearchIndexingOptimization.TryIsVolumeIncludedInSearchScope("C:");
        // On systems with Windows Search running this returns true/false; if service is disabled it returns null gracefully.
        Assert.True(included is null or true or false);
    }
}
