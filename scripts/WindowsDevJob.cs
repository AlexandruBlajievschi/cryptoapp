using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Run the parallel Make invocation in a private Windows job. Its descendants
// inherit job membership, even when npm or a CLI wrapper exits before them.
if (!OperatingSystem.IsWindows() || args.Length == 0)
    throw new InvalidOperationException("Expected a Windows executable and its arguments.");

const int JobObjectExtendedLimitInformation = 9;
const uint KillOnJobClose = 0x2000;
var limits = new ExtendedLimitInformation { LimitFlags = KillOnJobClose };

// Only this short-lived launcher owns the non-inheritable handle. Windows
// closes it on process exit, including Ctrl+C and abrupt termination by Make.
var job = CreateJobObject(0, null);
if (job == 0 ||
    !SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref limits, Marshal.SizeOf<ExtendedLimitInformation>()) ||
    !AssignProcessToJobObject(job, new nint(-1)))
    throw new Win32Exception(Marshal.GetLastWin32Error());

var start = new ProcessStartInfo(args[0]) { UseShellExecute = false };
foreach (var argument in args.Skip(1))
    start.ArgumentList.Add(argument);

using var services = Process.Start(start) ?? throw new InvalidOperationException("Could not start Make.");
services.WaitForExit();
return services.ExitCode;

[DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
static extern nint CreateJobObject(nint attributes, string? name);

[DllImport("kernel32.dll", SetLastError = true)]
static extern bool SetInformationJobObject(nint job, int infoClass, ref ExtendedLimitInformation info, int size);

[DllImport("kernel32.dll", SetLastError = true)]
static extern bool AssignProcessToJobObject(nint job, nint process);

// JOBOBJECT_EXTENDED_LIMIT_INFORMATION. Only LimitFlags is set.
[StructLayout(LayoutKind.Sequential)]
struct ExtendedLimitInformation
{
    public long ProcessTime, JobTime;
    public uint LimitFlags;
    public nuint MinimumWorkingSet, MaximumWorkingSet;
    public uint ActiveProcessLimit;
    public nuint Affinity;
    public uint PriorityClass, SchedulingClass;
    public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemory, PeakJobMemory;
}
