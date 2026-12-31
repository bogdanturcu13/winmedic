using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace WinMedic.Windows;

/// <summary>
/// Reads program icons from files: an icon inside an .exe or .dll, an .ico file, or the icon Windows shows for any other
/// file (a shortcut, for example). The caller owns the returned handle and frees it with <see cref="Destroy"/>.
/// <see cref="Load"/> must run on an STA thread, because the shell is asked for files that are not .exe, .dll or .ico.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class ShellIcons
{
    private const uint ShgfiIcon = 0x100;
    private const uint ShgfiLargeIcon = 0x0;

    /// <summary>Returns an icon handle of about <paramref name="size"/> pixels, or 0 when the file has none.</summary>
    public static nint Load(string path, int index, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return 0;
        }

        var ext = Path.GetExtension(path);
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ico", StringComparison.OrdinalIgnoreCase))
        {
            var icons = new nint[1];
            var ids = new uint[1];
            var count = PrivateExtractIconsW(path, index, size, size, icons, ids, 1, 0);
            if (count is > 0 and not uint.MaxValue && icons[0] != 0)
            {
                return icons[0];
            }

            if (index != 0)
            {
                return 0;
            }
        }

        var info = default(ShFileInfo);
        var result = SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiIcon | ShgfiLargeIcon);
        return result != 0 ? info.Icon : 0;
    }

    /// <summary>The icon Windows gives to programs that have none of their own.</summary>
    public static nint Generic()
    {
        const uint normalFile = 0x80;
        const uint useAttributes = 0x10;
        var info = default(ShFileInfo);
        var result = SHGetFileInfoW("program.exe", normalFile, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiIcon | ShgfiLargeIcon | useAttributes);
        return result != 0 ? info.Icon : 0;
    }

    public static void Destroy(nint icon)
    {
        if (icon != 0)
        {
            DestroyIcon(icon);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct ShFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        public fixed char DisplayName[260];
        public fixed char TypeName[80];
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SHGetFileInfoW(string path, uint fileAttributes, ref ShFileInfo info, uint size, uint flags);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PrivateExtractIconsW(string file, int index, int cx, int cy,
        [Out] nint[] icons, [Out] uint[] ids, uint count, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
