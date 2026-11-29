using System.IO;
using System.Runtime.InteropServices;

namespace ApexCamera;

public static class VirtualCameraComponentFiles
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool MoveFileEx(string existing, string? destination, uint flags);

    public static bool Owned(string root, string path)
    {
        var full = Path.GetFullPath(path);
        return full.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(full) == "APEXCameraD.VirtualCamera.dll";
    }

    public static string[] Files(string root)
    {
        if (!Directory.Exists(root))
            return [];
        var files = new List<string>();
        var original = Path.Combine(root, "APEXCameraD.VirtualCamera.dll");
        if (File.Exists(original))
            files.Add(original);
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(directory);
            if (name.Length != 64 || name.Any(c => !Uri.IsHexDigit(c)) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                continue;
            var path = Path.Combine(directory, "APEXCameraD.VirtualCamera.dll");
            if (File.Exists(path))
                files.Add(path);
        }

        return files.ToArray();
    }

    // Returns true when physical deletion is deferred. Registration is removed
    // separately first, so an in-use DLL can no longer activate new sources.
    public static bool Retire(string root, string path, Action<string>? defer = null)
    {
        if (!Owned(root, path))
            throw new IOException("Unexpected virtual camera component path");
        if (!File.Exists(path))
            return false;
        try
        {
            File.Delete(path);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            (defer ?? ScheduleDelete)(Path.GetFullPath(path));
            return true;
        }
    }

    static void ScheduleDelete(string path)
    {
        if (!MoveFileEx(path, null, 4))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
