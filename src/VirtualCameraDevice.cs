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
    public const string ClassId="{D7F90BB3-C29C-4F31-A7DD-79F40334B106}";
    public static string BundledDll=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"Native/APEXCameraD.VirtualCamera.dll"));
    public static string InstalledDll=>Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"APEX CameraD/VirtualCamera/APEXCameraD.VirtualCamera.dll"));
    public static string ChannelFolder(string sid)=>Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"APEX CameraD/channels",new SecurityIdentifier(sid).Value));
    public static bool Supported=>OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
    nint handle,library;VirtualFrameChannel? channel;double lastFrame;readonly object gate=new();
    [UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Unicode)]delegate int StartNative(string file,string mutex,out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void StopNative(nint handle);
    StopNative? stop;public bool Installed {get;private set;}public bool Active {get{lock(gate)return handle!=0;}}public bool ConsumersActive {get{if(Volatile.Read(ref handle)==0)return false;lock(gate)return channel?.ConsumersActive==true;}}
    public VirtualCameraDevice()=>RefreshInstallation();
    public void RefreshInstallation(){try{using var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\CLSID\"+ClassId+@"\InprocServer32");Installed=File.Exists(BundledDll)&&File.Exists(InstalledDll)&&string.Equals(key?.GetValue(null) as string,InstalledDll,StringComparison.OrdinalIgnoreCase)&&SHA256.HashData(File.ReadAllBytes(BundledDll)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(InstalledDll)));}catch{Installed=false;}}
    public async Task Start(){if(!Supported)throw new PlatformNotSupportedException("Windows 11 is required");if(!Installed)throw new InvalidOperationException("Install or update the virtual camera component first");if(Active)return;await Task.Run(()=>{lock(gate){try{channel=new(ChannelFolder(WindowsIdentity.GetCurrent().User!.Value));library=NativeLibrary.Load(BundledDll);var start=Marshal.GetDelegateForFunctionPointer<StartNative>(NativeLibrary.GetExport(library,"ApexVcamStart"));stop=Marshal.GetDelegateForFunctionPointer<StopNative>(NativeLibrary.GetExport(library,"ApexVcamStop"));Marshal.ThrowExceptionForHR(start(channel.Path,channel.MutexName,out handle));}catch{channel?.Dispose();channel=null;if(library!=0)NativeLibrary.Free(library);library=0;throw;}}});}
    public void Publish(OutputFrame frame){if(Volatile.Read(ref handle)==0)return;lock(gate){if(handle==0||Clock.Ms-lastFrame<1000d/30)return;if(channel?.Publish(frame)==true)lastFrame=Clock.Ms;}}
    public void Clear(){lock(gate)channel?.Clear();}
    public async Task Stop(){await Task.Run(()=>{lock(gate){channel?.Clear();if(handle!=0)stop?.Invoke(handle);handle=0;channel?.Dispose();channel=null;if(library!=0)NativeLibrary.Free(library);library=0;stop=null;}});}
    public async Task Install(bool remove){var executable=Environment.ProcessPath??throw new InvalidOperationException("Executable path unavailable");var start=new ProcessStartInfo(executable){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};if(Path.GetFileNameWithoutExtension(executable).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(VirtualCameraDevice).Assembly.Location);start.ArgumentList.Add(remove?"--remove-vcam":"--install-vcam");start.ArgumentList.Add(WindowsIdentity.GetCurrent().User!.Value);using var process=Process.Start(start)??throw new IOException("Component setup failed");await process.WaitForExitAsync();RefreshInstallation();if(process.ExitCode!=0)throw new IOException("Virtual camera component setup failed");}
    public static void SetupComponent(string sid,bool remove){
        var user=new SecurityIdentifier(sid);string directory=Path.GetDirectoryName(InstalledDll)!;
        if(remove){if(File.Exists(InstalledDll)){using var check=File.Open(InstalledDll,FileMode.Open,FileAccess.ReadWrite,FileShare.None);}Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Classes\CLSID\"+ClassId,false);if(File.Exists(InstalledDll))File.Delete(InstalledDll);return;}
        var channels=ChannelFolder(sid);Directory.CreateDirectory(channels);var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);foreach(var identity in new[]{user,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})acl.AddAccessRule(new FileSystemAccessRule(identity,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));var service=new SecurityIdentifier(WellKnownSidType.LocalServiceSid,null);acl.AddAccessRule(new FileSystemAccessRule(service,FileSystemRights.ReadAndExecute,AccessControlType.Allow));acl.AddAccessRule(new FileSystemAccessRule(service,FileSystemRights.ReadAndExecute|FileSystemRights.Write|FileSystemRights.Synchronize,InheritanceFlags.ObjectInherit,PropagationFlags.InheritOnly,AccessControlType.Allow));new DirectoryInfo(channels).SetAccessControl(acl);
        Directory.CreateDirectory(directory);File.Copy(BundledDll,InstalledDll,true);using(var key=Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Classes\CLSID\"+ClassId+@"\InprocServer32")){key.SetValue(null,InstalledDll);key.SetValue("ThreadingModel","Both");}
    }
    public async ValueTask DisposeAsync()=>await Stop();
}
