using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace IntegrationTests;

// The program that builds the projects.
// Dotnet is the .NET SDK (`dotnet build`), MSBuild runs on .NET there.
// MSBuildExe is the MSBuild of Visual Studio, it runs on .NET Framework. It's the only way to build the old-style projects, and it exists only on Windows.
public enum BuildHost
{
    Dotnet,
    MSBuildExe,
}

public static class BuildHosts
{
    private static readonly Lazy<string?> _msBuildExePath = new(FindMSBuildExe);

    public static string? MSBuildExePath => _msBuildExePath.Value;

    // The hosts available on this machine. The tests run once for each of them.
    public static TheoryData<BuildHost> Available
    {
        get
        {
            var hosts = new TheoryData<BuildHost> { BuildHost.Dotnet };
            if (MSBuildExePath is not null)
            {
                hosts.Add(BuildHost.MSBuildExe);
            }
            return hosts;
        }
    }

    private static string? FindMSBuildExe()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return null;

        var programFiles = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (string.IsNullOrEmpty(programFiles))
            return null;

        var vsWhere = Path.Combine(programFiles, "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(vsWhere))
            return null;

        try
        {
            var startInfo = new ProcessStartInfo(vsWhere)
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var argument in new[] { "-latest", "-prerelease", "-requires", "Microsoft.Component.MSBuild", "-find", @"MSBuild\**\Bin\MSBuild.exe" })
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            var path = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            return path is not null && File.Exists(path) ? path : null;
        }
        catch
        {
            return null;
        }
    }
}

// A test that needs MSBuild.exe. It's skipped where MSBuild.exe is not available (e.g. on Linux).
public sealed class MSBuildExeFactAttribute : FactAttribute
{
    public MSBuildExeFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1) : base(sourceFilePath, sourceLineNumber)
    {
        if (BuildHosts.MSBuildExePath is null)
        {
            Skip = "MSBuild.exe is not available on this machine.";
        }
    }
}
