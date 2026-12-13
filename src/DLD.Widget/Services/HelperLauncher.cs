using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using DLD.Core.Native;

namespace DLD.Widget.Services;

public enum HelperRunStatus
{
    Succeeded,
    CancelledByUser,
    Failed
}

public sealed record HelperRunResult(HelperRunStatus Status, int ExitCode, string? Message = null);

public sealed class HelperLauncher
{
    private const int ErrorCancelled = 1223;

    public Task<HelperRunResult> RunElevatedAsync(string arguments, int timeoutMs = 30_000) =>
        RunInternalAsync(arguments, elevate: true, timeoutMs);

    public Task<HelperRunResult> RunStandardAsync(string arguments, int timeoutMs = 30_000) =>
        RunInternalAsync(arguments, elevate: false, timeoutMs);

    private static Task<HelperRunResult> RunInternalAsync(string arguments, bool elevate, int timeoutMs)
    {
        return Task.Run(() =>
        {
            string helperPath = RuntimeEnvironmentInfo.GetHelperExecutablePath();
            if (!File.Exists(helperPath))
            {
                return new HelperRunResult(
                    HelperRunStatus.Failed,
                    -1,
                    $"Executável auxiliar não encontrado: {helperPath}");
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = helperPath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                if (elevate)
                {
                    psi.Verb = "runas";
                }

                using var proc = Process.Start(psi);
                if (proc is null)
                {
                    return new HelperRunResult(HelperRunStatus.Failed, -1, "Não foi possível iniciar o DLD.Helper.");
                }

                proc.WaitForExit(timeoutMs);
                if (!proc.HasExited)
                {
                    return new HelperRunResult(HelperRunStatus.Failed, -2, "Tempo esgotado aguardando o DLD.Helper.");
                }

                if (proc.ExitCode == 0)
                {
                    return new HelperRunResult(HelperRunStatus.Succeeded, 0);
                }

                string? lastError = TryReadHelperLastError();
                return new HelperRunResult(
                    HelperRunStatus.Failed,
                    proc.ExitCode,
                    lastError ?? $"DLD.Helper encerrou com código {proc.ExitCode}.");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                return new HelperRunResult(
                    HelperRunStatus.CancelledByUser,
                    ErrorCancelled,
                    "Autorização de Administrador cancelada pelo usuário.");
            }
            catch (Exception ex)
            {
                return new HelperRunResult(HelperRunStatus.Failed, -1, ex.Message);
            }
        });
    }

    private static string? TryReadHelperLastError()
    {
        try
        {
            string path = Path.Combine(RuntimeEnvironmentInfo.GetProgramDataDir(), "helper_last_error.txt");
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch
        {
            return null;
        }
    }
}
