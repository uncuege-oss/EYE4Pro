using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Kst.Acoustics.App;

[SupportedOSPlatform("windows")]
internal static class BinaFileAssociation
{
    private const string ProgId = "EYE4PRO.BinaGeometrisi";

    public static void RegisterPublishedExecutable()
    {
        var exe = Environment.ProcessPath;
        if (exe is null || !string.Equals(Path.GetFileName(exe), "EYE4PRO.exe", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
            bool changed = SetDefault(classes, ProgId, "EYE4PRO Bina Geometrisi");
            changed |= SetDefault(classes, ProgId + @"\DefaultIcon", $"\"{exe}\",0");
            changed |= SetDefault(classes, ProgId + @"\shell\open\command", $"\"{exe}\" \"%1\"");
            changed |= SetDefault(classes, ".e4bina", ProgId);
            const string acousticId = "EYE4PRO.HacimAkustigi";
            changed |= SetDefault(classes, acousticId, "EYE4PRO Hacim Akustiği Projesi");
            changed |= SetDefault(classes, acousticId + @"\DefaultIcon", $"\"{exe}\",0");
            changed |= SetDefault(classes, acousticId + @"\shell\open\command", $"\"{exe}\" \"%1\"");
            changed |= SetDefault(classes, ".e4p01", acousticId);
            const string insulationId = "EYE4PRO.SesYalitimi";
            changed |= SetDefault(classes, insulationId, "EYE4PRO Ses Yalıtımı Projesi");
            changed |= SetDefault(classes, insulationId + @"\DefaultIcon", $"\"{exe}\",0");
            changed |= SetDefault(classes, insulationId + @"\shell\open\command", $"\"{exe}\" \"%1\"");
            changed |= SetDefault(classes, ".e4p03", insulationId);
            if (changed)
                SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Trace.TraceWarning("EYE4PRO dosya ilişkilendirmesi kaydedilemedi: {0}", ex.Message);
        }
    }

    private static bool SetDefault(RegistryKey classes, string path, string value)
    {
        using var key = classes.CreateSubKey(path);
        if (string.Equals(key.GetValue(null) as string, value, StringComparison.Ordinal))
            return false;
        key.SetValue("", value, RegistryValueKind.String);
        return true;
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
