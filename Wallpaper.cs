using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WallNote;

/// <summary>Reads and sets the Windows desktop wallpaper.</summary>
public static class Wallpaper
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);

    const uint SPI_SETDESKWALLPAPER = 0x0014;
    const uint SPIF_UPDATEINIFILE = 0x01;
    const uint SPIF_SENDCHANGE = 0x02;

    /// <summary>Physical pixel size of the primary screen.</summary>
    public static (int W, int H) PrimaryScreenPixels() => (GetSystemMetrics(0), GetSystemMetrics(1));

    /// <summary>Path of the image currently used as wallpaper, or null (e.g. solid colour).</summary>
    public static string? GetCurrentPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            if (key?.GetValue("WallPaper") is string p && !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                return p;
        }
        catch { /* fall through */ }

        var transcoded = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(transcoded) ? transcoded : null;
    }

    public static void Set(string path)
    {
        // "Fill" style so the picture covers the screen exactly like the editor showed it.
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true);
            key?.SetValue("WallpaperStyle", "10");
            key?.SetValue("TileWallpaper", "0");
        }
        catch { /* non-fatal */ }

        if (!SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE))
            throw new InvalidOperationException("Windows refused to set the wallpaper (error " +
                                                Marshal.GetLastWin32Error() + ").");
    }
}
