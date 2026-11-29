using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace ApexCamera;

public sealed class VirtualFrameChannel : IDisposable
{
    public const long Capacity = 64 + 3840L * 2160 * 4;
    readonly object gate = new();
    readonly FileStream file;
    readonly MemoryMappedFile mapping;
    readonly MemoryMappedViewAccessor view;
    readonly Mutex mutex;
    bool disposed;

    public string Path
    {
        get;
    }
    public string MutexName
    {
        get;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes
    {
        public int Length;
        public nint Descriptor;
        [MarshalAs(UnmanagedType.Bool)]
        public bool Inherit;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out nint descriptor, out uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern nint CreateMutex(ref SecurityAttributes attributes, bool initialOwner, string name);
    [DllImport("kernel32.dll")]
    static extern nint LocalFree(nint address);

    public VirtualFrameChannel(string folder)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        Path = System.IO.Path.Combine(folder, token + ".bin");
        MutexName = @"Global\APEXCameraD.Video." + token;
        string sid = WindowsIdentity.GetCurrent().User!.Value;
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor($"D:P(A;;GA;;;{sid})(A;;GA;;;SY)(A;;0x00100001;;;LS)", 1, out var descriptor, out _))
            throw new System.ComponentModel.Win32Exception();
        nint handle;
        try
        {
            var security = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                Descriptor = descriptor
            };
            handle = CreateMutex(ref security, false, MutexName);
            if (handle == 0)
                throw new System.ComponentModel.Win32Exception();
        }
        finally
        {
            LocalFree(descriptor);
        }

        mutex = new Mutex();
        var old = mutex.SafeWaitHandle;
        mutex.SafeWaitHandle = new SafeWaitHandle(handle, true);
        old.Dispose();
        FileStream? opened = null;
        MemoryMappedFile? mapped = null;
        MemoryMappedViewAccessor? accessor = null;
        try
        {
            opened = new FileStream(Path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            file = opened;
            file.SetLength(Capacity);
            mapped = MemoryMappedFile.CreateFromFile(file, null, Capacity, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, true);
            mapping = mapped;
            accessor = mapping.CreateViewAccessor();
            view = accessor;
            view.Write(0, 0x44585041);
            view.Write(4, 1);
        }
        catch
        {
            accessor?.Dispose();
            mapped?.Dispose();
            opened?.Dispose();
            mutex.Dispose();
            try
            {
                File.Delete(Path);
            }
            catch
            {
            }

            throw;
        }
    }

    public bool ConsumersActive
    {
        get
        {
            lock (gate)
            {
                if (disposed)
                    return false;
                long last = view.ReadInt64(32), now = Environment.TickCount64;
                return last > 0 && now >= last && now - last <= 1000;
            }
        }
    }

    public bool Publish(OutputFrame frame)
    {
        lock (gate)
        {
            if (disposed || !ConsumersActive || frame.Width < 1 || frame.Height < 1 || frame.Width > 3840 || frame.Height > 3840 || frame.Bgra.LongLength != (long)frame.Width * frame.Height * 4 || frame.Bgra.LongLength > Capacity - 64)
                return false;
            bool held = false;
            try
            {
                try
                {
                    held = mutex.WaitOne(2);
                }
                catch (AbandonedMutexException)
                {
                    held = true;
                }

                if (!held)
                    return false;
                view.Write(8, frame.Width);
                view.Write(12, frame.Height);
                view.Write(16, frame.Bgra.Length);
                view.WriteArray(64, frame.Bgra, 0, frame.Bgra.Length);
                view.Write(24, Environment.TickCount64);
                return true;
            }
            finally
            {
                if (held)
                    mutex.ReleaseMutex();
            }
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            if (disposed)
                return;
            view.Write(24, 0L);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            Clear();
            disposed = true;
            view.Dispose();
            mapping.Dispose();
            file.Dispose();
            mutex.Dispose();
            try
            {
                File.Delete(Path);
            }
            catch (IOException)
            {
            }
        }
    }
}
