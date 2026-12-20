using Microsoft.Win32;

namespace SmartSidebar;

/// <summary>Whether Windows starts the sidebar when the user signs in.</summary>
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "SmartSidebar";
    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool On
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Name) as string == Command; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Name, Command); else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
