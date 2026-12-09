using System.Diagnostics;
// Development-only entry point. Legacy published 2025 metrics are archival, never replayed.
if(args.Length>0 && args[0]!="--verify-dev")throw new InvalidOperationException("Use --verify-dev; legacy 2025 snapshot replay and holdout are blocked.");
var root=Directory.GetCurrentDirectory();
var script=Path.Combine(root,"research","tsmom60-preregistered","scripts","prepare_development.py");
if(!File.Exists(script))throw new InvalidOperationException("Execute at repository root.");
var start=new ProcessStartInfo(OperatingSystem.IsWindows()?"python":"python3"){UseShellExecute=false,WorkingDirectory=root};
start.ArgumentList.Add("-I");start.ArgumentList.Add(script);
using var process=Process.Start(start)??throw new InvalidOperationException("Python could not start");
await process.WaitForExitAsync();Environment.ExitCode=process.ExitCode;
