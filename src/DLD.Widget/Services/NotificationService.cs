using System.IO;
using DLD.Core.Localization;
using DLD.Core.Models;
using DLD.Core.Native;
using DLD.Core.Storage;
using Microsoft.Toolkit.Uwp.Notifications;

namespace DLD.Widget.Services;

public sealed class NotificationService
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromHours(6);
    private readonly string _cooldownFilePath = Path.Combine(RuntimeEnvironmentInfo.GetLocalAppDataDir(), "toast_cooldown.json");
    private readonly Dictionary<string, DateTimeOffset> _lastSentUtc;

    public NotificationService()
    {
        _lastSentUtc = JsonAtomicStore.TryRead<Dictionary<string, DateTimeOffset>>(_cooldownFilePath)
            ?? new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
    }

    public void NotifyNewAlerts(
        string diskId,
        string diskName,
        IReadOnlyList<DiskAlert> alerts,
        IReadOnlyCollection<string> mutedDiskIds,
        AppLanguage language = AppLanguage.Auto)
    {
        if (alerts.Count == 0 || mutedDiskIds.Contains(diskId, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        bool updated = false;

        foreach (var alert in alerts.Where(a => a.Severity is AlertSeverity.Warning or AlertSeverity.Critical))
        {
            string key = $"{diskId}:{alert.Code}";
            if (_lastSentUtc.TryGetValue(key, out var last) && (now - last) < Cooldown)
            {
                continue;
            }

            try
            {
                string prefix = alert.Severity == AlertSeverity.Critical
                    ? DldStrings.Get("ToastPrefixCritical", language)
                    : DldStrings.Get("ToastPrefixWarning", language);
                string title = DldStrings.Format("ToastTitle", language, prefix, diskName);

                new ToastContentBuilder()
                    .AddText(title)
                    .AddText(alert.Message)
                    .Show();

                _lastSentUtc[key] = now;
                updated = true;
            }
            catch
            {
                // Toast notifications may be disabled by Focus Assist or group policy
            }
        }

        if (updated)
        {
            try
            {
                JsonAtomicStore.WriteAtomic(_cooldownFilePath, _lastSentUtc);
            }
            catch { /* best effort */ }
        }
    }
}
