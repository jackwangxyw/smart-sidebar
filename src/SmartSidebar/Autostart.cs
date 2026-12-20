using Microsoft.Win32;

namespace SmartSidebar;

/// <summary>Whether Windows starts the sidebar when the user signs in.</summary>
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "SmartSidebar";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // where Task Manager and the Windows settings turn it off, with an odd first byte
    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool On
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            using var approved = Registry.CurrentUser.OpenSubKey(Approved);
            bool off = approved?.GetValue(Name) is byte[] { Length: > 0 } state && state[0] % 2 == 1;
            return key?.GetValue(Name) as string == Command && !off;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Name, Command); else key.DeleteValue(Name, throwOnMissingValue: false);
            using var approved = Registry.CurrentUser.OpenSubKey(Approved, writable: true);
            approved?.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
