using System.Security.Principal;

namespace DLD.Helper;

public static class ElevationGuard
{
    public const int ExitCodeAccessDenied = 5;

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
