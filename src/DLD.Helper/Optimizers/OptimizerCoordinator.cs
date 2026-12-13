using DLD.Core.Models;
using DLD.Core.Storage;

namespace DLD.Helper.Optimizers;

public sealed class OptimizerCoordinator
{
    private readonly Dictionary<OptimizationId, IOptimizationAction> _actions;
    private readonly string _backupPath;

    public OptimizerCoordinator(IEnumerable<IOptimizationAction> actions, string backupPath)
    {
        _actions = actions.ToDictionary(a => a.Id);
        _backupPath = backupPath;
    }

    public static string BuildKey(OptimizationId id, string? targetVolume)
    {
        if (string.IsNullOrWhiteSpace(targetVolume))
        {
            return id.ToString();
        }

        string norm = targetVolume.Trim().TrimEnd('\\').ToUpperInvariant();
        if (norm.Length == 1 && char.IsLetter(norm[0]))
        {
            norm += ":";
        }
        return $"{id}:{norm}";
    }

    public OptimizerBackupFile LoadBackup() =>
        JsonAtomicStore.TryRead<OptimizerBackupFile>(_backupPath) ?? new OptimizerBackupFile();

    public IReadOnlyList<OptimizationItemStatus> CheckAll(IReadOnlyList<string> secondarySsdVolumes)
    {
        var backup = LoadBackup();
        var items = new List<OptimizationItemStatus>();

        foreach (OptimizationId id in new[] { OptimizationId.Trim, OptimizationId.Hibernation, OptimizationId.NtfsLastAccess, OptimizationId.SysMain })
        {
            if (_actions.TryGetValue(id, out var action))
            {
                items.Add(action.CheckStatus(backup));
            }
        }

        if (_actions.TryGetValue(OptimizationId.SearchIndexing, out var indexingAction))
        {
            if (secondarySsdVolumes.Count == 0)
            {
                items.Add(indexingAction.CheckStatus(backup, targetVolume: null));
            }
            else
            {
                foreach (string vol in secondarySsdVolumes)
                {
                    items.Add(indexingAction.CheckStatus(backup, targetVolume: vol));
                }
            }
        }

        return items;
    }

    public void Apply(OptimizationId id, string? targetVolume = null)
    {
        if (!_actions.TryGetValue(id, out var action))
        {
            throw new ArgumentOutOfRangeException(nameof(id), $"Otimização desconhecida: {id}");
        }

        var backup = LoadBackup();
        string key = BuildKey(id, targetVolume);

        // Preserve original value captured before the very first application
        if (!backup.Entries.ContainsKey(key))
        {
            string originalValue = action.CaptureCurrentState(targetVolume);
            backup.Entries[key] = new OptimizationBackupEntry(key, id, targetVolume, originalValue, DateTimeOffset.UtcNow);
            JsonAtomicStore.WriteAtomic(_backupPath, backup, grantUsersReadAccess: true);
        }

        action.Apply(targetVolume);
    }

    public void Revert(OptimizationId id, string? targetVolume = null)
    {
        if (!_actions.TryGetValue(id, out var action))
        {
            throw new ArgumentOutOfRangeException(nameof(id), $"Otimização desconhecida: {id}");
        }

        var backup = LoadBackup();
        string key = BuildKey(id, targetVolume);
        if (!backup.Entries.TryGetValue(key, out var entry))
        {
            throw new InvalidOperationException("Não há backup original salvo para reverter esta otimização.");
        }

        action.Revert(entry.OriginalValue, targetVolume);
        backup.Entries.Remove(key);
        JsonAtomicStore.WriteAtomic(_backupPath, backup, grantUsersReadAccess: true);
    }
}
