using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32;

namespace ApexCamera;

public sealed class VirtualCameraDevice : IAsyncDisposable
{
    public const string ClassId = "{D7F90BB3-C29C-4F31-A7DD-79F40334B106}";

    public static string BundledDll => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Native/APEXCameraD.VirtualCamera.dll"));

    public static string ComponentRoot => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "APEX CameraD/VirtualCamera"));

    public static string ChannelFolder(string sid) => Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "APEX CameraD/channels", new SecurityIdentifier(sid).Value));

    public static bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    VirtualCameraHost? host;
    VirtualFrameChannel? channel;
    readonly FrameCadence cadence = new();
    readonly object gate = new();
    readonly SemaphoreSlim transitions = new(1);

    public bool LastStopForced
    {
        get; private set;
    }
    public VirtualVideoFormat Format { get; private set; } = new();
    public bool Installed
    {
        get; private set;
    }
    public bool ComponentPresent
    {
        get; private set;
    }
    public bool Registered
    {
        get; private set;
    }
    public bool PendingCleanup
    {
        get; private set;
    }

    public bool Active
    {
        get
        {
            lock (gate)
                return host != null;
        }
    }

    public bool ConsumersActive
    {
        get
        {
            lock (gate)
                return host != null && channel?.ConsumersActive == true;
        }
    }

    public VirtualCameraDevice() => RefreshInstallation();

    public void RefreshInstallation()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + ClassId + @"\InprocServer32");
            var registered = key?.GetValue(null) as string;
            Registered = registered != null;
            ComponentPresent = Registered || VirtualCameraComponentFiles.Files(ComponentRoot).Length > 0;
            Installed = registered != null && VirtualCameraComponentFiles.Owned(ComponentRoot, registered) && File.Exists(BundledDll) && File.Exists(registered) && SHA256.HashData(File.ReadAllBytes(BundledDll)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(registered)));
        }
        catch
        {
            Installed = false;
        }
    }

    public async Task Start(VirtualVideoFormat? format = null)
    {
        format ??= new();
        format.Validate();
        await transitions.WaitAsync();
        VirtualFrameChannel? created = null;
        try
        {
            if (!Supported)
                throw new PlatformNotSupportedException("Windows 11 is required");
            if (!Installed)
                throw new InvalidOperationException("Install or update the virtual camera component first");
            if (Active)
                return;
            created = new(ChannelFolder(WindowsIdentity.GetCurrent().User!.Value));
            var started = await VirtualCameraHost.Start(created.Path, created.MutexName, format: format);
            lock (gate)
            {
                channel = created;
                host = started;
                Format = format;
                cadence.Reset();
                LastStopForced = false;
            }

            created = null;
        }
        finally
        {
            created?.Dispose();
            transitions.Release();
        }
    }

    public void Publish(OutputFrame frame)
    {
        lock (gate)
        {
            if (host == null || !cadence.Take(Clock.Ms, Format.Fps))
                return;
            channel?.Publish(frame);
        }
    }

    public void Clear()
    {
        lock (gate)
            channel?.Clear();
    }

    public async Task Stop()
    {
        await transitions.WaitAsync();
        VirtualCameraHost? previous;
        VirtualFrameChannel? frames;
        try
        {
            lock (gate)
            {
                previous = host;
                frames = channel;
                host = null;
                channel = null;
                frames?.Clear();
            }

            try
            {
                if (previous != null)
                    LastStopForced = await previous.Stop();
            }
            finally
            {
                frames?.Dispose();
            }
        }
        finally
        {
            transitions.Release();
        }
    }

    public async Task Install(bool remove)
    {
        if (remove)
            await Stop();
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(VirtualCameraDevice).Assembly.Location);
        start.ArgumentList.Add(remove ? "--remove-vcam" : "--install-vcam");
        start.ArgumentList.Add(WindowsIdentity.GetCurrent().User!.Value);
        using var process = Process.Start(start) ?? throw new IOException("Component setup failed");
        await process.WaitForExitAsync();
        RefreshInstallation();
        PendingCleanup = process.ExitCode == 3010;
        if (process.ExitCode is not 0 and not 3010)
            throw new IOException("Virtual camera component setup failed");
    }

    public static int SetupComponent(string sid, bool remove)
    {
        if (remove)
        {
            Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Classes\CLSID\" + ClassId, false);
            bool deferred = false;
            foreach (var path in VirtualCameraComponentFiles.Files(ComponentRoot))
                deferred |= VirtualCameraComponentFiles.Retire(ComponentRoot, path);
            return deferred ? 3010 : 0;
        }

        var user = new SecurityIdentifier(sid);
        var installDll = Path.Combine(ComponentRoot, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)), "APEXCameraD.VirtualCamera.dll");
        string directory = Path.GetDirectoryName(installDll)!;
        var channels = ChannelFolder(sid);
        Directory.CreateDirectory(channels);
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var identity in new[] {
            user,
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
        }

        )
            acl.AddAccessRule(new FileSystemAccessRule(
                    identity,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                ));
        var service = new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null);
        acl.AddAccessRule(new FileSystemAccessRule(service, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(
                service,
                FileSystemRights.ReadAndExecute | FileSystemRights.Write | FileSystemRights.Synchronize,
                InheritanceFlags.ObjectInherit,
                PropagationFlags.InheritOnly,
                AccessControlType.Allow
            ));
        new DirectoryInfo(channels).SetAccessControl(acl);
        Directory.CreateDirectory(directory);
        File.Copy(BundledDll, installDll);
        using (var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Classes\CLSID\" + ClassId + @"\InprocServer32"))
        {
            key.SetValue(null, installDll);
            key.SetValue("ThreadingModel", "Both");
        }

        bool cleanup = false;
        foreach (var path in VirtualCameraComponentFiles.Files(ComponentRoot).Where(p => !string.Equals(p, installDll, StringComparison.OrdinalIgnoreCase)))
            cleanup |= VirtualCameraComponentFiles.Retire(ComponentRoot, path);
        return cleanup ? 3010 : 0;
    }

    public async ValueTask DisposeAsync() => await Stop();
}
