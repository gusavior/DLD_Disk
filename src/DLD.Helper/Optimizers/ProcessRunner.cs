using System.Diagnostics;

namespace DLD.Helper.Optimizers;

public static class ProcessRunner
{
    public static (int ExitCode, string Output) Run(string fileName, string arguments, int timeoutMs = 15_000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Não foi possível iniciar {fileName}.");
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(timeoutMs);

        string combined = string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n{stderr}".Trim();
        return (proc.ExitCode, combined.Trim());
    }
}
