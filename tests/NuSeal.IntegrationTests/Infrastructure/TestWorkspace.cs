using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace IntegrationTests;

public sealed record AuthorProject(string PackageId, string Directory, string ProjectFile, string PackageFile);

public sealed record ConsumerProject(string Name, string Directory, string ProjectFile)
{
    // The assemblies of the project in its build output. There are none if the project was not compiled.
    public string[] GetOutputAssemblies()
    {
        var bin = Path.Combine(Directory, "bin");
        return System.IO.Directory.Exists(bin)
            ? System.IO.Directory.EnumerateFiles(bin, $"{Name}.*", SearchOption.AllDirectories)
                .Where(x => x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .ToArray()
            : [];
    }
}

// The environment that the tests share. It's created once per test run, in a temporary directory outside of the repository;
// the projects created here must not pick up the configuration of the repository (Directory.Packages.props, nuget.config).
//
// NuSeal is packed from the source into a local feed. The tests then do what the users do:
// an author references the NuSeal package and packs a protected package, and an end user references that package and builds a project.
// Everything is done by running the real build tools, see BuildHost.
public sealed class TestWorkspace : IDisposable
{
    public const string ProductName = "IT.Product";
    public const string LicenseVariableName = "IT_ProductLicense";

    private static readonly TimeSpan _processTimeout = TimeSpan.FromMinutes(10);

    private readonly string _feed;
    private readonly string _packages;
    private readonly Dictionary<string, AuthorProject> _sharedAuthorPackages = [];
    private int _counter;

    public TestWorkspace()
    {
        // On the Windows runners of the CI the builds with MSBuild.exe must be covered. If it's not found, the tests would silently run without it.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
            && BuildHosts.MSBuildExePath is null)
        {
            throw new InvalidOperationException("MSBuild.exe was not found on the Windows runner.");
        }

        var id = Guid.NewGuid().ToString("N").Substring(0, 8);

        Root = Path.Combine(Path.GetTempPath(), $"NuSealIT_{id}");
        _feed = Path.Combine(Root, "feed");
        _packages = Path.Combine(Root, "packages");
        Directory.CreateDirectory(_feed);
        Directory.CreateDirectory(_packages);

        // The version is unique per test run. The packages created here are never taken from a folder where an earlier run has left them.
        Version = $"0.0.0-it{id}";

        Keys = NuSeal.RsaKeyGenerator.GeneratePem();
        PublicKeyFile = Path.Combine(Root, "public_key.pem");
        File.WriteAllText(PublicKeyFile, Keys.PublicKey);

        WriteNuGetConfig();
        PackNuSeal();
    }

    public string Root { get; }
    public string Version { get; }
    public NuSeal.RsaPemPair Keys { get; }
    public string PublicKeyFile { get; }
    public string NuSealPackageFile => Path.Combine(_feed, $"NuSeal.{Version}.nupkg");

    // A project of a package author. It references NuSeal, and it defines one PEM unless the item is provided.
    public AuthorProject CreateAuthorProject(string properties = "", string? pemItem = null, string targetFrameworks = "netstandard2.0")
    {
        var packageId = $"ItAuthor{++_counter}";
        var directory = Path.Combine(Root, "author", packageId);
        var projectFile = Path.Combine(directory, $"{packageId}.csproj");
        Directory.CreateDirectory(directory);

        var targetFramework = targetFrameworks.Contains(';')
            ? $"<TargetFrameworks>{targetFrameworks}</TargetFrameworks>"
            : $"<TargetFramework>{targetFrameworks}</TargetFramework>";

        File.WriteAllText(projectFile, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                {targetFramework}
                <PackageId>{packageId}</PackageId>
                <Version>{Version}</Version>
                {properties}
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="NuSeal" Version="{Version}" PrivateAssets="all" />
              </ItemGroup>
              <ItemGroup>
                {pemItem ?? $"<NuSealPem Include=\"{PublicKeyFile}\" ProductName=\"{ProductName}\" />"}
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(directory, "Class1.cs"), $"namespace {packageId}{Environment.NewLine}{{{Environment.NewLine}    public class Class1 {{ }}{Environment.NewLine}}}{Environment.NewLine}");

        return new AuthorProject(packageId, directory, projectFile, Path.Combine(_feed, $"{packageId}.{Version}.nupkg"));
    }

    // A protected package that several tests consume. It's packed once, on first use.
    public AuthorProject GetAuthorPackage(string properties = "")
    {
        if (!_sharedAuthorPackages.TryGetValue(properties, out var author))
        {
            author = CreateAuthorProject(properties);
            Pack(BuildHost.Dotnet, author.ProjectFile).ShouldSucceed();
            _sharedAuthorPackages[properties] = author;
        }
        return author;
    }

    // A project of an end user. It references the protected package; directly, or through another project that references it.
    // MSBuild.exe is what builds the .NET Framework applications in the real world, so that's what the project targets there.
    public ConsumerProject CreateConsumerProject(BuildHost host, string? packageId, string? targetFrameworks = null, string outputType = "Exe", string? projectReference = null)
    {
        var name = $"ItConsumer{++_counter}";
        var directory = Path.Combine(Root, "consumer", name);
        var projectFile = Path.Combine(directory, $"{name}.csproj");
        Directory.CreateDirectory(directory);

        targetFrameworks ??= GetConsumerTargetFramework(host);
        var targetFramework = targetFrameworks.Contains(';')
            ? $"<TargetFrameworks>{targetFrameworks}</TargetFrameworks>"
            : $"<TargetFramework>{targetFrameworks}</TargetFramework>";

        var reference = packageId is not null
            ? $"<PackageReference Include=\"{packageId}\" Version=\"{Version}\" />"
            : $"<ProjectReference Include=\"{projectReference}\" />";

        File.WriteAllText(projectFile, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>{outputType}</OutputType>
                {targetFramework}
              </PropertyGroup>
              <ItemGroup>
                {reference}
              </ItemGroup>
            </Project>
            """);
        WriteProgram(directory, name);

        return new ConsumerProject(name, directory, projectFile);
    }

    // The directory of a solution whose projects use packages.config. The packages are installed in its `packages` directory.
    public string CreatePackagesConfigSolution()
    {
        var directory = Path.Combine(Root, "packagesconfig", $"ItSolution{++_counter}");
        Directory.CreateDirectory(directory);

        File.WriteAllText(Path.Combine(directory, "nuget.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <config>
                <add key="repositoryPath" value="packages" />
              </config>
            </configuration>
            """);

        return directory;
    }

    // An old-style .NET Framework project of an end user (not an SDK-style project). The protected package is installed with packages.config;
    // the project file imports the assets of the package from the `packages` directory, the way Visual Studio writes it when the package is installed.
    // Only MSBuild.exe builds these projects.
    public ConsumerProject CreatePackagesConfigProject(string solutionDirectory, string? packageId, string outputType = "Exe", ConsumerProject? projectReference = null)
    {
        var name = $"ItConsumer{++_counter}";
        var directory = Path.Combine(solutionDirectory, name);
        var projectFile = Path.Combine(directory, $"{name}.csproj");
        Directory.CreateDirectory(directory);

        var propsImport = "";
        var targetsImport = "";
        var packageReference = "";
        if (packageId is not null)
        {
            var packageDirectory = $@"..\packages\{packageId}.{Version}";
            propsImport = $"<Import Project=\"{packageDirectory}\\build\\{packageId}.props\" Condition=\"Exists('{packageDirectory}\\build\\{packageId}.props')\" />";
            targetsImport = $"<Import Project=\"{packageDirectory}\\build\\{packageId}.targets\" Condition=\"Exists('{packageDirectory}\\build\\{packageId}.targets')\" />";
            packageReference = $"<Reference Include=\"{packageId}\"><HintPath>{packageDirectory}\\lib\\netstandard2.0\\{packageId}.dll</HintPath></Reference>";

            File.WriteAllText(Path.Combine(directory, "packages.config"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <packages>
                  <package id="{packageId}" version="{Version}" targetFramework="net48" />
                </packages>
                """);
        }

        var projectReferenceItem = projectReference is null
            ? ""
            : $"<ProjectReference Include=\"..\\{projectReference.Name}\\{projectReference.Name}.csproj\" />";

        File.WriteAllText(projectFile, $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              {propsImport}
              <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
              <PropertyGroup>
                <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
                <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
                <ProjectGuid>{Guid.NewGuid():B}</ProjectGuid>
                <OutputType>{outputType}</OutputType>
                <RootNamespace>{name}</RootNamespace>
                <AssemblyName>{name}</AssemblyName>
                <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
                <OutputPath>bin\$(Configuration)\</OutputPath>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="System" />
                {packageReference}
                {projectReferenceItem}
              </ItemGroup>
              <ItemGroup>
                <Compile Include="Program.cs" />
              </ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
              {targetsImport}
            </Project>
            """);
        // The program uses a type of the package. If the package was not restored, the build fails; it doesn't pass just because nothing was imported.
        WriteProgram(directory, name, packageId is null ? "" : $"System.Console.WriteLine(typeof({packageId}.Class1));");

        return new ConsumerProject(name, directory, projectFile);
    }

    public static string GetConsumerTargetFramework(BuildHost host)
        => host == BuildHost.MSBuildExe ? "net48" : $"net{Environment.Version.Major}.0";

    public string CreateLicense(DateTimeOffset? startDate = null, DateTimeOffset? expirationDate = null, int? gracePeriodInDays = null, string? privateKeyPem = null)
    {
        return NuSeal.License.Create(new()
        {
            PrivateKeyPem = privateKeyPem ?? Keys.PrivateKey,
            ProductName = ProductName,
            StartDate = startDate ?? DateTimeOffset.UtcNow.AddDays(-1),
            ExpirationDate = expirationDate ?? DateTimeOffset.UtcNow.AddYears(1),
            GracePeriodInDays = gracePeriodInDays,
        });
    }

    public BuildResult Pack(BuildHost host, string projectFile)
    {
        return host == BuildHost.Dotnet
            ? Run("dotnet", ["pack", projectFile, "-c", "Release", "-o", _feed, "-v:m", "-nologo", "-tl:off"])
            : Run(BuildHosts.MSBuildExePath!, [projectFile, "-restore", "-t:Pack", "-p:Configuration=Release", $"-p:PackageOutputPath={_feed}", "-v:m", "-nologo", "-nodeReuse:false"]);
    }

    public BuildResult Build(BuildHost host, string projectFile, Dictionary<string, string>? environment = null)
    {
        return host == BuildHost.Dotnet
            ? Run("dotnet", ["build", projectFile, "-v:m", "-nologo", "-tl:off"], environment)
            : Run(BuildHosts.MSBuildExePath!, [projectFile, "-restore", "-p:RestorePackagesConfig=true", "-v:m", "-nologo", "-nodeReuse:false"], environment);
    }

    public BuildResult Clean(BuildHost host, string projectFile)
    {
        return host == BuildHost.Dotnet
            ? Run("dotnet", ["clean", projectFile, "-c", "Release", "-v:m", "-nologo", "-tl:off"])
            : Run(BuildHosts.MSBuildExePath!, [projectFile, "-t:Clean", "-p:Configuration=Release", "-v:m", "-nologo", "-nodeReuse:false"]);
    }

    public static string[] GetPackageEntries(string packageFile)
    {
        using var archive = ZipFile.OpenRead(packageFile);
        return archive.Entries.Select(x => x.FullName).ToArray();
    }

    public static string ReadPackageEntry(string packageFile, string entryName)
    {
        using var archive = ZipFile.OpenRead(packageFile);
        var entry = archive.GetEntry(entryName) ?? throw new InvalidOperationException($"The package '{packageFile}' has no entry '{entryName}'.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch
        {
        }
    }

    // NuSeal is packed from a copy of the source. The build must not touch the bin and obj directories of the repository;
    // they may be in use (e.g. by the IDE), and they may hold the output of another configuration.
    private void PackNuSeal()
    {
        var repositoryRoot = GetRepositoryRoot();
        var source = Path.Combine(Root, "nuseal");

        CopyDirectory(Path.Combine(repositoryRoot, "src"), Path.Combine(source, "src"));
        foreach (var file in new[] { "Directory.Packages.props", "icon.png", "LICENSE.txt", "readme-nuget.md" })
        {
            File.Copy(Path.Combine(repositoryRoot, file), Path.Combine(source, file));
        }

        var projectFile = Path.Combine(source, "src", "NuSeal", "NuSeal.csproj");
        var result = Run("dotnet", ["pack", projectFile, "-c", "Release", $"-p:Version={Version}", "-p:GeneratePackageOnBuild=false", "-o", _feed, "-v:m", "-nologo", "-tl:off"]);

        result.ShouldSucceed();
        Assert.True(File.Exists(NuSealPackageFile), $"The NuSeal package was not created.{Environment.NewLine}{result}");
    }

    // The packages created by the tests are installed in a folder of the workspace, and they are restored only from the local feed and nuget.org.
    // The packages folder of the machine is used as a fallback (read-only), so the packages that are already there are not downloaded again.
    private void WriteNuGetConfig()
    {
        var machinePackages = GetMachinePackagesFolder();
        var fallbackFolder = machinePackages is null ? "" : $"<add key=\"machine\" value=\"{machinePackages}\" />";

        File.WriteAllText(Path.Combine(Root, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <config>
                <add key="globalPackagesFolder" value="{_packages}" />
              </config>
              <fallbackPackageFolders>
                <clear />
                {fallbackFolder}
              </fallbackPackageFolders>
              <packageSources>
                <clear />
                <add key="nuget" value="https://api.nuget.org/v3/index.json" />
                <add key="local" value="{_feed}" />
              </packageSources>
              <packageSourceMapping>
                <clear />
              </packageSourceMapping>
            </configuration>
            """);
    }

    private string? GetMachinePackagesFolder()
    {
        var folder = Environment.GetEnvironmentVariable("NUGET_PACKAGES");

        if (string.IsNullOrWhiteSpace(folder))
        {
            // The output is a single line, e.g. "global-packages: C:\Users\user\.nuget\packages\"
            const string prefix = "global-packages:";
            var result = Run("dotnet", ["nuget", "locals", "global-packages", "--list"], isolatePackages: false);
            folder = result.Output
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Where(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Substring(prefix.Length).Trim())
                .FirstOrDefault();
        }

        return !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder) ? folder : null;
    }

    private BuildResult Run(string fileName, string[] arguments, Dictionary<string, string>? environment = null, bool isolatePackages = true)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // The tests are run by MSBuild (`dotnet test`), and its variables are inherited. They point to the MSBuild and the SDK
        // that run the tests, and they would break the builds started here; especially the ones of MSBuild.exe.
        // The license variable must be defined only by the tests that need it.
        foreach (var name in startInfo.Environment.Keys.ToArray())
        {
            if (name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || name.Equals(LicenseVariableName, StringComparison.OrdinalIgnoreCase))
            {
                startInfo.Environment.Remove(name);
            }
        }

        // No process is left running once the build ends. Those would keep the files of the workspace locked,
        // and the processes that inherit the redirected output would keep us waiting for it.
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["MSBUILDUSESERVER"] = "0";
        startInfo.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "false";
        startInfo.Environment["UseSharedCompilation"] = "false";

        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

        if (isolatePackages)
        {
            startInfo.Environment["NUGET_PACKAGES"] = _packages;
        }

        foreach (var variable in environment ?? [])
        {
            startInfo.Environment[variable.Key] = variable.Value;
        }

        var output = new StringBuilder();
        void Append(string? line)
        {
            if (line is not null)
            {
                lock (output)
                {
                    output.AppendLine(line);
                }
            }
        }

        var command = $"{Path.GetFileName(fileName)} {string.Join(" ", arguments)}";

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        if (!process.WaitForExit((int)_processTimeout.TotalMilliseconds))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
            }
            throw new TimeoutException($"The command has not finished in {_processTimeout.TotalMinutes} minutes: {command}{Environment.NewLine}{output}");
        }

        // The process has exited, the rest of its output is read. We don't wait for it forever; a process that outlives the build may still hold the output open.
        Task.Run(process.WaitForExit).Wait(TimeSpan.FromSeconds(15));

        lock (output)
        {
            return new BuildResult(command, process.ExitCode, output.ToString());
        }
    }

    private static void WriteProgram(string directory, string name, string statement = "")
    {
        File.WriteAllText(Path.Combine(directory, "Program.cs"), $$"""
            namespace {{name}}
            {
                public static class Program
                {
                    public static void Main() { {{statement}} }
                }
            }
            """);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            var name = Path.GetFileName(directory);
            if (name is not ("bin" or "obj"))
            {
                CopyDirectory(directory, Path.Combine(destination, name));
            }
        }
    }

    private static string GetRepositoryRoot([CallerFilePath] string callerFilePath = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "..", "..", ".."));
}

[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<TestWorkspace>
{
    public const string Name = "Integration";
}
