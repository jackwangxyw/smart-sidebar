namespace SmartSidebar;

/// <summary>Finds the processes of a player, for its volume. Windows' media controls only give the app's id.</summary>
static class PlayerApp
{
    /// <param name="id">Like SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify, vlc.exe or Chrome.</param>
    /// <returns>Whether a process belongs to it. The sound often comes from another process than the window: Apple Music has one in its package, a browser has one with the same exe.</returns>
    public static Func<int, bool> Of(string id)
    {
        if (id.IndexOf('!') is > 0 and var end) return pid => id[..end].Equals(Native.FamilyOf(pid), StringComparison.OrdinalIgnoreCase);
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return MixerVolume.Named(System.IO.Path.GetFileNameWithoutExtension(id));
        string? path = ShortcutOf(id);
        return pid => path != null && path.Equals(Native.PathOf(pid), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Browsers make up their own id. Apps from the Store have a ! in it, others the name of their exe.</summary>
    public static bool MaybeBrowser(string id) => !id.Contains('!') && !id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>A website installed as an app starts through a small program next to the browser.</summary>
    public static string Plays(string shortcut) => shortcut.Replace("_proxy.exe", ".exe", StringComparison.OrdinalIgnoreCase);

    // An id an app made up itself is on its shortcut in the Start menu.
    static string? ShortcutOf(string id)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        return shell.NameSpace("shell:AppsFolder").ParseName(id)?.ExtendedProperty("System.Link.TargetParsingPath") is string path ? Plays(path) : null;
    }
}
