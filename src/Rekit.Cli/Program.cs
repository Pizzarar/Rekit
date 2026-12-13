using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Rekit.Cli;

internal static class Program
{
    private static Process? _child;

    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        var dir = AppDomain.CurrentDomain.BaseDirectory;
        var exe = Path.Combine(dir, "Rekit.exe");
        if (!File.Exists(exe))
        {
            Console.Error.WriteLine("Rekit.exe isn't in the same folder as Rekit.com (" + dir + ").");
            return 9009;
        }

        var psi = new ProcessStartInfo(exe, JoinArgs(args))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Environment.CurrentDirectory,
        };
        psi.EnvironmentVariables["REKIT_CONSOLE"] = "1";

        Console.CancelKeyPress += (_, e) =>
        {
            Console.Error.WriteLine("Stopping Rekit…");
            try { if (_child is { HasExited: false }) _child.Kill(); } catch { }
        };

        try
        {
            using var p = Process.Start(psi)!;
            _child = p;
            p.OutputDataReceived += (_, e) => { if (e.Data is not null) Console.Out.WriteLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data is not null) Console.Error.WriteLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.WaitForExit();
            p.WaitForExit(); // the no-argument wait also drains the output pipes
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Couldn't start Rekit.exe: " + ex.Message);
            return 1;
        }
    }

    /// <summary>Quotes arguments the way CommandLineToArgvW reads them back.</summary>
    internal static string JoinArgs(string[] args)
    {
        var sb = new StringBuilder();
        foreach (var a in args)
        {
            if (sb.Length > 0) sb.Append(' ');
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) { sb.Append(a); continue; }
            sb.Append('"');
            var slashes = 0;
            foreach (var c in a)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1).Append('"'); slashes = 0; continue; }
                sb.Append('\\', slashes).Append(c);
                slashes = 0;
            }
            sb.Append('\\', slashes * 2).Append('"');
        }
        return sb.ToString();
    }
}
