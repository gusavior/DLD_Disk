using System.IO;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace DLD.Widget.Services;

public sealed class SettingsService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "DLD_Disk";

    public UserSettings Load() =>
        JsonAtomicStore.TryRead<UserSettings>(RuntimeEnvironmentInfo.GetUserSettingsPath())
        ?? new UserSettings();

    public void Save(UserSettings settings)
    {
        JsonAtomicStore.WriteAtomic(RuntimeEnvironmentInfo.GetUserSettingsPath(), settings);
    }

    public async Task<bool> ApplyStartupSettingAsync(bool enabled)
    {
        if (RuntimeEnvironmentInfo.IsPackagedMsix())
        {
            try
            {
                var task = await StartupTask.GetAsync(RuntimeEnvironmentInfo.MsixStartupTaskId);
                if (enabled)
                {
                    var state = await task.RequestEnableAsync();
                    return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
                }
                else
                {
                    task.Disable();
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enabled)
            {
                string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "DLD.Widget.exe");
                key.SetValue(RunValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsWindowsDarkThemeEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
            object? val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return true;
        }
    }
}
