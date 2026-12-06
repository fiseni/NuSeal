using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Tests;

public sealed class PackageAssemblyTests : IDisposable
{
    private static readonly byte[] _nuSealAssembly = File.ReadAllBytes(typeof(GenerateConsumerAssetsTask).Assembly.Location);

    private readonly string _testDirectory;

    public PackageAssemblyTests()
    {
        _testDirectory = Path.Combine(Path.GetTempPath(), $"NuSealTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDirectory);
    }

    [Theory]
    [InlineData("Author.Package")]
    [InlineData("a")]
    [InlineData("Some.Very.Long.Package.Id.Some.Very.Long.Package.Id.Some.Very.Long.Package.Id.Some.Very.Long.Package.Id")]
    public void GetToken_ReturnsLowercaseHex(string packageId)
    {
        var token = PackageAssembly.GetToken(packageId);

        token.Should().MatchRegex("^[0-9a-f]{16}$");
    }

    [Fact]
    public void GetToken_ReturnsSameToken_GivenSamePackageId()
    {
        // NuGet package IDs are case-insensitive.
        PackageAssembly.GetToken("Author.Package").Should().Be(PackageAssembly.GetToken("Author.Package"));
        PackageAssembly.GetToken("Author.Package").Should().Be(PackageAssembly.GetToken("author.PACKAGE"));
    }

    [Fact]
    public void GetToken_ReturnsDifferentTokens_GivenDifferentPackageIds()
    {
        var packageIds = new[] { "Author.Package", "Author.Package2", "AuthorPackage", "Author1.Package", "Author2.Package" };

        var tokens = packageIds.Select(PackageAssembly.GetToken).ToArray();

        tokens.Should().OnlyHaveUniqueItems();
    }

    // The names of the assembly and the task contain nothing but the token to tell the NuSeal versions apart.
    // The end users may consume different versions of a protected package in a single build (e.g. in two projects),
    // created with different NuSeal versions. Their assemblies are different, so they must have different names.
    [Fact]
    public void GetToken_ReturnsDifferentTokens_GivenDifferentNuSealVersions()
    {
        var versions = new[] { "0.7.0", "0.7.1", "0.8.0", "0.7.0-preview.1", "1.0.0" };

        var tokens = versions.Select(x => PackageAssembly.GetToken("Author.Package", x)).ToArray();

        tokens.Should().OnlyHaveUniqueItems();
        PackageAssembly.GetToken("Author.Package").Should().Be(PackageAssembly.GetToken("Author.Package", NuSealMetadata.Version));
    }

    [Fact]
    public void GetAssemblyNameAndTaskName_ReturnNamesWithToken()
    {
        var token = PackageAssembly.GetToken("Author.Package");

        PackageAssembly.GetAssemblyName("Author.Package").Should().Be($"NuSeal_{token}");
        PackageAssembly.GetTaskName("Author.Package").Should().Be($"ValidateLicenseTask_{token}");
    }

    [Fact]
    public void Create_DoesNotAlterTheInput()
    {
        var input = (byte[])_nuSealAssembly.Clone();

        PackageAssembly.Create(input, "Author.Package");

        input.Should().Equal(_nuSealAssembly);
    }

    [Fact]
    public void Create_ReturnsIdenticalAssemblies_GivenSamePackageId()
    {
        var result1 = PackageAssembly.Create(_nuSealAssembly, "Author.Package");
        var result2 = PackageAssembly.Create(_nuSealAssembly, "Author.Package");

        result1.Should().Equal(result2);
    }

    [Fact]
    public void Create_Throws_GivenAssemblyThatIsNotTheNuSealAssembly()
    {
        var packageAssembly = PackageAssembly.Create(_nuSealAssembly, "Author.Package");

        var action = () => PackageAssembly.Create(packageAssembly, "Author.Package");

        action.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Create_ReturnsAssemblyWithUniqueNames()
    {
        var packageId = "Author.Package";
        var token = PackageAssembly.GetToken(packageId);

        using var loaded = LoadPackageAssembly(packageId);
        var assembly = loaded.Assembly;

        assembly.GetName().Name.Should().Be($"NuSeal_{token}");
        assembly.GetName().Version.Should().Be(typeof(GenerateConsumerAssetsTask).Assembly.GetName().Version);
        assembly.ManifestModule.ScopeName.Should().Be($"{assembly.GetName().Name}.dll");
        assembly.GetType($"NuSeal.ValidateLicenseTask_{token}").Should().NotBeNull();
        assembly.GetType($"NuSeal.{nameof(ValidateLicenseTask)}").Should().BeNull();
    }

    [Fact]
    public void Create_ReturnsAssembliesWithDifferentNames_GivenDifferentPackageIds()
    {
        using var loaded1 = LoadPackageAssembly("Author1.Package");
        using var loaded2 = LoadPackageAssembly("Author2.Package");

        var taskName1 = GetValidateTaskType(loaded1.Assembly, "Author1.Package").FullName;
        var taskName2 = GetValidateTaskType(loaded2.Assembly, "Author2.Package").FullName;

        loaded1.Assembly.GetName().Name.Should().NotBe(loaded2.Assembly.GetName().Name);
        taskName1.Should().NotBe(taskName2);
    }

    // Each created assembly is a different assembly, it must not share the MVID with the NuSeal assembly or with the assembly of another package.
    [Fact]
    public void Create_ReturnsAssemblyWithItsOwnMvid()
    {
        using var loaded1 = LoadPackageAssembly("Author1.Package");
        using var loaded2 = LoadPackageAssembly("Author2.Package");

        var nuSealMvid = typeof(GenerateConsumerAssetsTask).Module.ModuleVersionId;
        var mvid1 = loaded1.Assembly.ManifestModule.ModuleVersionId;
        var mvid2 = loaded2.Assembly.ManifestModule.ModuleVersionId;

        new[] { Guid.Empty, nuSealMvid, mvid1, mvid2 }.Should().OnlyHaveUniqueItems();
    }

    // The created assembly is packed in the protected packages without any dependencies.
    // Everything it references must be provided by MSBuild on the end user's machine, in a version we don't control.
    // If we compile against a newer version than the one MSBuild provides (older SDKs and Visual Studio versions),
    // the validation task fails to load, and the license validation is skipped.
    // That happened with System.Text.Json, and with System.Memory (it's referenced once a Span or Memory based API is used).
    // So, it references only the .NET Standard library and MSBuild itself.
    // If this test fails, a new reference was introduced. Use an API that doesn't require it,
    // or if it's required only to create the package, add the types that use it to the packaging types in PackageAssembly.
    [Fact]
    public void Create_ReturnsAssemblyThatReferencesOnlyNetStandardAndMSBuild()
    {
        using var loaded = LoadPackageAssembly("Author.Package");

        var references = loaded.Assembly.GetReferencedAssemblies().Select(x => x.Name);

        references.Should().BeEquivalentTo(
        [
            "netstandard",
            "Microsoft.Build.Framework",
            "Microsoft.Build.Utilities.Core",
        ]);
    }

    [Fact]
    public void Create_ReturnsAssemblyWithoutThePackagingTypes()
    {
        var packageId = "Author.Package";

        using var loaded = LoadPackageAssembly(packageId);
        var typeNames = loaded.Assembly.GetTypes().Select(x => x.Name).ToArray();

        typeNames.Should().NotContain(
        [
            nameof(GenerateConsumerAssetsTask),
            nameof(ConsumerParameters),
            nameof(Assets),
            nameof(PackageAssembly),
        ]);
        typeNames.Should().Contain(
        [
            PackageAssembly.GetTaskName(packageId),
            nameof(LicenseValidator),
            nameof(FileUtils),
        ]);
    }

    // The types are removed from the created assembly. Nothing that remained may refer to them, or to Mono.Cecil.
    // The runtime resolves everything a method refers to once the method is compiled, so we compile all of them.
    [Fact]
    public void Create_ReturnsAssemblyWhereAllMethodsCanBeCompiled()
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        using var loaded = LoadPackageAssembly("Author.Package");

        var methods = loaded.Assembly.GetTypes()
            .SelectMany(x => x.GetMethods(Flags).Cast<MethodBase>().Concat(x.GetConstructors(Flags)))
            .Where(x => !x.IsAbstract && !x.ContainsGenericParameters)
            .ToArray();

        methods.Should().NotBeEmpty();
        foreach (var method in methods)
        {
            var action = () => RuntimeHelpers.PrepareMethod(method.MethodHandle);
            action.Should().NotThrow($"the method {method.DeclaringType!.FullName}.{method.Name} must be valid");
        }
    }

    // The attributes refer to the types by name (e.g. an iterator method to its state machine, a nested type of the renamed validation task).
    // The runtime resolves them once the attributes are read.
    [Fact]
    public void Create_ReturnsAssemblyWhereAllAttributesCanBeRead()
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var packageId = "Author.Package";

        using var loaded = LoadPackageAssembly(packageId);

        var members = loaded.Assembly.GetTypes()
            .SelectMany(x => x.GetMembers(Flags).Append(x))
            .ToArray();

        var attributes = new List<object>();
        var action = () =>
        {
            attributes.AddRange(loaded.Assembly.GetCustomAttributes(inherit: false));
            attributes.AddRange(members.SelectMany(x => x.GetCustomAttributes(inherit: false)));
        };

        action.Should().NotThrow();
        var stateMachineTypes = attributes.OfType<StateMachineAttribute>().Select(x => x.StateMachineType).ToArray();
        stateMachineTypes.Should().Contain(x => x.DeclaringType == GetValidateTaskType(loaded.Assembly, packageId));
    }

    // The created assembly must be fully functional. We run the validation task from it, with and without a license.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Create_ReturnsAssemblyWithWorkingValidationTask(bool hasLicense)
    {
        var packageId = "Author.Package";
        var productName = "TestProduct";
        var rsaPemPair = RsaKeyGenerator.GeneratePem();
        var buildEngine = new TestBuildEngine();

        var projectDirectory = Path.Combine(_testDirectory, "project");
        Directory.CreateDirectory(projectDirectory);
        var targetAssemblyPath = Path.Combine(projectDirectory, "MainApp.dll");
        File.WriteAllText(targetAssemblyPath, "Dummy content");

        if (hasLicense)
        {
            var license = License.Create(new LicenseParameters
            {
                ProductName = productName,
                PrivateKeyPem = rsaPemPair.PrivateKey,
            });
            File.WriteAllText(Path.Combine(projectDirectory, $"{productName}.lic"), license);
        }

        var pem = new TaskItem(rsaPemPair.PublicKey);
        pem.SetMetadata("ProductName", productName);

        using var loaded = LoadPackageAssembly(packageId);
        var task = (ITask)Activator.CreateInstance(GetValidateTaskType(loaded.Assembly, packageId))!;
        task.BuildEngine = buildEngine;
        SetProperty(task, "TargetAssemblyPath", targetAssemblyPath);
        SetProperty(task, "ProjectDirectory", projectDirectory);
        SetProperty(task, "ProtectedPackageId", packageId);
        SetProperty(task, "Pems", new ITaskItem[] { pem });
        SetProperty(task, "ValidationMode", "Error");
        SetProperty(task, "ValidationScope", "Direct");

        var result = task.Execute();

        result.Should().Be(hasLicense);
        buildEngine.Warnings.Should().BeEmpty();
        if (hasLicense)
        {
            buildEngine.Errors.Should().BeEmpty();
        }
        else
        {
            var error = buildEngine.Errors.Should().ContainSingle().Subject;
            error.Code.Should().Be(NuSealCodes.LicenseNotFound);
            error.Message.Should().Contain(packageId);
        }
    }

    private static void SetProperty(object instance, string name, object value)
        => instance.GetType().GetProperty(name)!.SetValue(instance, value);

    private static Type GetValidateTaskType(Assembly assembly, string packageId)
        => assembly.GetType($"NuSeal.{PackageAssembly.GetTaskName(packageId)}", throwOnError: true)!;

    private LoadedAssembly LoadPackageAssembly(string packageId)
    {
        var file = Path.Combine(_testDirectory, $"{PackageAssembly.GetAssemblyName(packageId)}.dll");
        File.WriteAllBytes(file, PackageAssembly.Create(_nuSealAssembly, packageId));
        return new LoadedAssembly(file);
    }

    // The assembly is loaded in a collectible context, so the file is not locked once the test completes.
    // Its dependencies (e.g. the MSBuild assemblies) are resolved from the default context.
    private sealed class LoadedAssembly : IDisposable
    {
        private readonly AssemblyLoadContext _context;

        public LoadedAssembly(string file)
        {
            _context = new AssemblyLoadContext(Path.GetFileNameWithoutExtension(file), isCollectible: true);
            using var stream = File.OpenRead(file);
            Assembly = _context.LoadFromStream(stream);
        }

        public Assembly Assembly { get; }

        public void Dispose() => _context.Unload();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_testDirectory, true);
        }
        catch
        {
        }
    }
}
