using System.Runtime.InteropServices;
using System.Text;

namespace ApexCamera;

internal static class ShaderCompiler
{
    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int D3DCompile(
        byte[] data,
        nuint length,
        [MarshalAs(UnmanagedType.LPStr)] string? name,
        nint defines,
        nint include,
        [MarshalAs(UnmanagedType.LPStr)] string entry,
        [MarshalAs(UnmanagedType.LPStr)] string target,
        uint flags,
        uint flags2,
        out nint code,
        out nint errors
    );

    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IBlob
    {
        [PreserveSig]
        nint GetBufferPointer();
        [PreserveSig]
        nuint GetBufferSize();
    }

    public static byte[] Compile(string source, string entry, string target)
    {
        var bytes = Encoding.UTF8.GetBytes(source);
        var hr = D3DCompile(bytes, (nuint)bytes.Length, null, 0, 0, entry, target, 1 << 15, 0, out var code, out var errors);
        string message = "";
        if (errors != 0)
        {
            var blob = (IBlob)Marshal.GetObjectForIUnknown(errors);
            try
            {
                message = Marshal.PtrToStringAnsi(blob.GetBufferPointer()) ?? "";
            }
            finally
            {
                Marshal.ReleaseComObject(blob);
                Marshal.Release(errors);
            }
        }

        if (hr < 0)
            throw new InvalidOperationException("HLSL: " + message);
        var result = (IBlob)Marshal.GetObjectForIUnknown(code);
        try
        {
            var output = new byte[(int)result.GetBufferSize()];
            Marshal.Copy(result.GetBufferPointer(), output, 0, output.Length);
            return output;
        }
        finally
        {
            Marshal.ReleaseComObject(result);
            Marshal.Release(code);
        }
    }
}
