// Dependency-free unit checks plus an intentionally benign integration-test fixture.
using System.Diagnostics;
using System.Runtime.InteropServices;
using JobLease;

if (args is ["--worker", "exit", var exit])
    return int.Parse(exit, System.Globalization.CultureInfo.InvariantCulture);
if (args is ["--worker", "sleep"])
{
    Thread.Sleep(TimeSpan.FromSeconds(30));
    return 0;
}
if (args is ["--worker", "tree"])
{
    string self = Environment.ProcessPath ?? throw new InvalidOperationException("No apphost.");
    var start = new ProcessStartInfo(self) { UseShellExecute = false };
    start.ArgumentList.Add("--worker");
    start.ArgumentList.Add("sleep");
    using Process child = Process.Start(start) ?? throw new InvalidOperationException("No child.");
    // Exit without waiting: JobLease should continue monitoring the descendant.
    return 0;
}

int checks = 0;
void Equal<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{label}: expected [{expected}], actual [{actual}]");
    checks++;
}
void Reject(Action action, string label)
{
    try { action(); }
    catch (ArgumentException) { checks++; return; }
    throw new InvalidOperationException($"{label}: expected ArgumentException");
}

Equal("abc", CommandLine.Quote("abc"), "simple");
Equal("\"\"", CommandLine.Quote(""), "empty");
Equal("\"a b\"", CommandLine.Quote("a b"), "space");
Equal("\"a\\\"b\"", CommandLine.Quote("a\"b"), "embedded quote");
Equal("\"x y\\\\\"", CommandLine.Quote("x y\\"), "trailing backslash");
Equal("C:\\simple\\file.exe", CommandLine.Quote("C:\\simple\\file.exe"), "unchanged backslashes");
Reject(() => CommandLine.Quote("x\0y"), "NUL");
Reject(() => CommandLine.Build("app.exe", [new string('x', 32767)]), "command limit");
Reject(() => CommandLine.Parse(["run", "--timeout", "0s", "--report", "file.json", "--", "app.exe"]), "zero timeout");
Reject(() => CommandLine.Parse(["run", "--timeout", "1s", "--timeout", "2s", "--", "app.exe"]), "duplicate option");
Equal(48, Marshal.SizeOf<NativeMethods.Accounting>(), "accounting ABI");
Equal(IntPtr.Size == 8 ? 64 : 48, Marshal.SizeOf<NativeMethods.BasicLimits>(), "basic limits ABI");
Equal(IntPtr.Size == 8 ? 144 : 112, Marshal.SizeOf<NativeMethods.ExtendedLimits>(), "extended limits ABI");
Equal(IntPtr.Size == 8 ? 104 : 68, Marshal.SizeOf<NativeMethods.StartupInfo>(), "startup ABI");
Equal(IntPtr.Size == 8 ? 24 : 16, Marshal.SizeOf<NativeMethods.ProcessInformation>(), "process info ABI");
Equal(IntPtr.Size == 8 ? 16 : 8, Marshal.OffsetOf<NativeMethods.ProcessInformation>("dwProcessId").ToInt32(), "PID offset");
Console.WriteLine($"PASS: {checks} platform-independent checks ({RuntimeInformation.ProcessArchitecture})");
return 0;
