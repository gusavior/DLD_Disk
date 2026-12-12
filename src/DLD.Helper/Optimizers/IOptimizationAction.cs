using DLD.Core.Models;

namespace DLD.Helper.Optimizers;

public interface IOptimizationAction
{
    OptimizationId Id { get; }
    OptimizationItemStatus CheckStatus(OptimizerBackupFile backup, string? targetVolume = null);
    string CaptureCurrentState(string? targetVolume = null);
    void Apply(string? targetVolume = null);
    void Revert(string originalState, string? targetVolume = null);
}
