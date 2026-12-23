using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Mue;

/// <summary>Lecture facultative : une identité complète est vérifiée sur le même handle que le PEB.</summary>
public interface IProcessWorkingDirectoryReader
{
    string? Read(int pid, long started);
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsProcessWorkingDirectoryReader : IProcessWorkingDirectoryReader
{
    public string? Read(int pid, long started)
    {
        // Un hôte 32 bits ne lit pas le PEB d'un processus 64 bits. ARM64 est également ignoré.
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || started <= 0) return null;
        var handle = OpenProcess(0x410, false, pid); // QUERY_INFORMATION | VM_READ
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!GetProcessTimes(handle, out var creation, out _, out _, out _) || creation != started) return null;
            if (!IsWow64Process(handle, out var wow64)) return null;
            nint peb;
            if (wow64)
            {
                if (NtQueryInformationProcess(handle, 26, out peb, IntPtr.Size, out _) != 0 || peb == 0) return null;
            }
            else
            {
                if (NtQueryInformationProcess(handle, 0, out BasicInformation info, Marshal.SizeOf<BasicInformation>(), out _) != 0) return null;
                peb = info.Peb;
            }
            var pointerSize = wow64 ? 4 : 8;
            var parameters = ReadPointer(handle, peb + (wow64 ? 0x10 : 0x20), pointerSize);
            if (parameters == 0) return null;
            return ReadUnicode(handle, parameters + (wow64 ? 0x24 : 0x38), wow64);
        }
        // Un processus peut disparaître ou modifier ses paramètres entre deux lectures.
        catch { return null; }
        finally { CloseHandle(handle); }
    }
    internal static WindowsUpdateBlockerFinder.ProcessMetadata? ReadMetadata(int pid)
    {
        var handle = OpenProcess(0x410, false, pid);
        if (handle == 0) handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return null;
        try
        {
            if (NtQueryInformationProcess(handle, 0, out BasicInformation info, Marshal.SizeOf<BasicInformation>(), out _) != 0) return null;
            var image = new StringBuilder(32767);
            var size = (uint)image.Capacity;
            var path = QueryFullProcessImageName(handle, 0, image, ref size) ? image.ToString() : "";
            string? commandLine = null;
            if (IsWow64Process(handle, out var wow64))
            {
                var peb = info.Peb;
                if (wow64 && NtQueryInformationProcess(handle, 26, out peb, IntPtr.Size, out _) != 0) peb = 0;
                if (peb != 0)
                {
                    var parameters = ReadPointer(handle, peb + (wow64 ? 0x10 : 0x20), wow64 ? 4 : 8);
                    if (parameters != 0) commandLine = ReadUnicode(handle, parameters + (wow64 ? 0x40 : 0x70), wow64);
                }
            }
            return new((int)info.Parent, Path.GetFileName(path), path, commandLine);
        }
        catch { return null; }
        finally { CloseHandle(handle); }
    }

    private static string? ReadUnicode(nint handle, nint address, bool wow64)
    {
        var header = ReadBytes(handle, address, wow64 ? 8 : 16);
        if (header == null) return null;
        var length = BitConverter.ToUInt16(header, 0);
        if (length == 0 || length > 65534 || length % 2 != 0) return null;
        var buffer = wow64 ? (nint)BitConverter.ToUInt32(header, 4) : (nint)BitConverter.ToInt64(header, 8);
        var bytes = ReadBytes(handle, buffer, length);
        return bytes == null ? null : Encoding.Unicode.GetString(bytes);
    }

    private static nint ReadPointer(nint process, nint address, int size)
    {
        var bytes = ReadBytes(process, address, size);
        return bytes == null ? 0 : size == 4 ? (nint)BitConverter.ToUInt32(bytes) : (nint)BitConverter.ToInt64(bytes);
    }
    private static byte[]? ReadBytes(nint process, nint address, int length)
    {
        var bytes = new byte[length];
        return address != 0 && ReadProcessMemory(process, address, bytes, (nuint)length, out var read) && read == (nuint)length ? bytes : null;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInformation { public nint Reserved, Peb, Reserved2, Reserved3, Pid, Parent; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder name, ref uint size);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern bool IsWow64Process(nint process, out bool wow64);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(nint process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(nint process, nint address, byte[] buffer, nuint size, out nuint read);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int kind, out BasicInformation info, int size, out int returned);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int kind, out nint info, int size, out int returned);
}
