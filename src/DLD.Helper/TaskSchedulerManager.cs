using System.Security;
using System.Security.Principal;
using DLD.Core.Native;
using DLD.Helper.Optimizers;

namespace DLD.Helper;

public static class TaskSchedulerManager
{
    public static bool IsScheduleInstalled()
    {
        var (exitCode, _) = ProcessRunner.Run("schtasks.exe", $"/Query /TN \"{RuntimeEnvironmentInfo.ScheduledTaskName}\"");
        return exitCode == 0;
    }

    public static void InstallHourlySchedule()
    {
        string commandPath = RuntimeEnvironmentInfo.GetHelperScheduledCommand();
        string userSid = WindowsIdentity.GetCurrent().User?.Value
            ?? throw new InvalidOperationException("Não foi possível identificar o SID do usuário atual.");

        string xml = BuildTaskXml(userSid, commandPath);
        string tempXml = Path.Combine(Path.GetTempPath(), $"dld_task_{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tempXml, xml, System.Text.Encoding.Unicode);
            var (exitCode, output) = ProcessRunner.Run(
                "schtasks.exe",
                $"/Create /TN \"{RuntimeEnvironmentInfo.ScheduledTaskName}\" /XML \"{tempXml}\" /F");
            if (exitCode != 0)
            {
                throw new InvalidOperationException($"Falha ao registrar tarefa agendada (código {exitCode}): {output}");
            }
        }
        finally
        {
            if (File.Exists(tempXml))
            {
                try { File.Delete(tempXml); } catch { /* ignore */ }
            }
        }
    }

    public static void RemoveHourlySchedule()
    {
        ProcessRunner.Run("schtasks.exe", $"/Delete /TN \"{RuntimeEnvironmentInfo.ScheduledTaskName}\" /F");
    }

    private static string BuildTaskXml(string userSid, string commandPath)
    {
        string escapedSid = SecurityElement.Escape(userSid) ?? userSid;
        string escapedCmd = SecurityElement.Escape(commandPath) ?? commandPath;

        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Atualiza periodicamente (a cada 1 hora) os dados SMART/NVMe dos discos para o DLD Disk.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{escapedSid}</UserId>
      <Repetition>
        <Interval>PT1H</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
    </LogonTrigger>
    <TimeTrigger>
      <StartBoundary>2026-01-01T00:00:00</StartBoundary>
      <Enabled>true</Enabled>
      <Repetition>
        <Interval>PT1H</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
    </TimeTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>{escapedSid}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <Hidden>true</Hidden>
    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{escapedCmd}</Command>
      <Arguments>--scan-health</Arguments>
    </Exec>
  </Actions>
</Task>
""";
    }
}
