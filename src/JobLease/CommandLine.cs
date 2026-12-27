using System.Globalization;
using System.Text;

namespace JobLease;

internal sealed record RunOptions(string Executable, string[] Arguments, TimeSpan Timeout, string ReportPath);

internal static class CommandLine
{
    internal const string Usage =
        "Usage: JobLease run --timeout <1..86400>s --report <new.json> -- <absolute-executable.exe> [args...]";

    internal static RunOptions Parse(string[] args)
    {
        if (args.Length == 0 || args[0] != "run") throw new ArgumentException(Usage);
        TimeSpan? timeout = null;
        string? report = null;
        int i = 1;
        for (; i < args.Length && args[i] != "--"; i += 2)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(Usage);
            switch (args[i])
            {
                case "--timeout" when timeout is null:
                    string value = args[i + 1];
                    if (!value.EndsWith('s') || !int.TryParse(value[..^1], NumberStyles.None,
                        CultureInfo.InvariantCulture, out int seconds) || seconds is < 1 or > 86400)
                        throw new ArgumentException("Timeout must be an integer between 1s and 86400s.");
                    timeout = TimeSpan.FromSeconds(seconds);
                    break;
                case "--report" when report is null:
                    report = Path.GetFullPath(args[i + 1]);
                    break;
                default: throw new ArgumentException("Unknown or duplicate option: " + args[i]);
            }
        }
        if (i >= args.Length - 1 || args[i] != "--" || timeout is null || report is null)
            throw new ArgumentException(Usage);
        string exe = args[i + 1];
        if (!Path.IsPathFullyQualified(exe) || !string.Equals(Path.GetExtension(exe), ".exe",
                StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
            throw new ArgumentException("Supply an existing executable by absolute .exe path.");
        if (!string.Equals(Path.GetExtension(report), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Report path must use the .json extension.");
        return new RunOptions(Path.GetFullPath(exe), args[(i + 2)..], timeout.Value, report);
    }

    // Microsoft C runtime argument convention. Not shell syntax.
    internal static string Quote(string arg)
    {
        if (arg.Contains('\0')) throw new ArgumentException("NUL is not a valid command-line character.");
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"')) return arg;
        var output = new StringBuilder("\"");
        int slash = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { slash++; continue; }
            output.Append('\\', c == '"' ? slash * 2 + 1 : slash);
            output.Append(c);
            slash = 0;
        }
        output.Append('\\', slash * 2).Append('"');
        return output.ToString();
    }

    internal static StringBuilder Build(string executable, IEnumerable<string> args)
    {
        string command = string.Join(" ", new[] { executable }.Concat(args).Select(Quote));
        if (command.Length >= 32767) throw new ArgumentException("Windows command line is too long.");
        return new StringBuilder(command, command.Length + 1);
    }
}
