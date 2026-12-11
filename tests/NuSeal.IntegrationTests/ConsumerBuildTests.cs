namespace IntegrationTests;

// What an end user experiences: referencing a protected package and building a project.
[Collection(IntegrationCollection.Name)]
public sealed class ConsumerBuildTests(TestWorkspace workspace)
{
    private const string LicenseFileName = $"{TestWorkspace.ProductName}.lic";
    private const string TransitiveScope = "<NuSealValidationScope>Transitive</NuSealValidationScope>";
    private const string WarningMode = "<NuSealValidationMode>Warning</NuSealValidationMode>";

    public static TheoryData<BuildHost> Hosts => BuildHosts.Available;

    // The license is validated before anything is compiled.
    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Fails_AndCompilesNothing_GivenNoLicense(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL101");
        consumer.GetOutputAssemblies().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Succeeds_GivenValidLicenseFile(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);
        File.WriteAllText(Path.Combine(consumer.Directory, LicenseFileName), workspace.CreateLicense());

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings();
        consumer.GetOutputAssemblies().Should().NotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Succeeds_GivenValidLicenseInEnvironmentVariable(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);
        var environment = new Dictionary<string, string> { [TestWorkspace.LicenseVariableName] = workspace.CreateLicense() };

        var result = workspace.Build(host, consumer.ProjectFile, environment);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings();
        consumer.GetOutputAssemblies().Should().NotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Fails_GivenLicenseSignedWithAnotherKey(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);
        var otherKeys = NuSeal.RsaKeyGenerator.GeneratePem();
        File.WriteAllText(Path.Combine(consumer.Directory, LicenseFileName), workspace.CreateLicense(privateKeyPem: otherKeys.PrivateKey));

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL102");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Fails_GivenExpiredLicense(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);
        var license = workspace.CreateLicense(startDate: DateTimeOffset.UtcNow.AddDays(-60), expirationDate: DateTimeOffset.UtcNow.AddDays(-30));
        File.WriteAllText(Path.Combine(consumer.Directory, LicenseFileName), license);

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL103");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Succeeds_WithWarning_GivenExpiredLicenseWithinGracePeriod(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId);
        var license = workspace.CreateLicense(startDate: DateTimeOffset.UtcNow.AddDays(-60), expirationDate: DateTimeOffset.UtcNow.AddDays(-1), gracePeriodInDays: 30);
        File.WriteAllText(Path.Combine(consumer.Directory, LicenseFileName), license);

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings("NUSEAL104");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void Build_Succeeds_WithWarning_GivenWarningModeAndNoLicense(BuildHost host)
    {
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage(WarningMode).PackageId);

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings("NUSEAL101");
        consumer.GetOutputAssemblies().Should().NotBeEmpty();
    }

    // The assets of the protected package are imported into the inner builds, one per target framework.
    [Fact]
    public void Build_Fails_AndCompilesNothing_GivenMultiTargetedProjectAndNoLicense()
    {
        var host = BuildHost.Dotnet;
        var targetFrameworks = $"netstandard2.0;{TestWorkspace.GetConsumerTargetFramework(host)}";
        var consumer = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage().PackageId, targetFrameworks, outputType: "Library");

        var result = workspace.Build(host, consumer.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL101");
        consumer.GetOutputAssemblies().Should().BeEmpty();
    }

    // With the transitive scope, the application is validated even though it references the package only through a library.
    // The library itself is not validated; by default only the executables are.
    [Fact]
    public void Build_FailsForTheApplication_GivenTransitiveScopeAndNoLicense()
    {
        var host = BuildHost.Dotnet;
        var library = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage(TransitiveScope).PackageId, outputType: "Library");
        var application = workspace.CreateConsumerProject(host, packageId: null, projectReference: library.ProjectFile);

        var libraryResult = workspace.Build(host, library.ProjectFile);
        var applicationResult = workspace.Build(host, application.ProjectFile);

        libraryResult.ShouldSucceed();
        applicationResult.ShouldFail();
        applicationResult.ShouldHaveNuSealErrors("NUSEAL101");
        application.GetOutputAssemblies().Should().BeEmpty();
    }

    [Fact]
    public void Build_Succeeds_GivenTransitiveScopeAndValidLicense()
    {
        var host = BuildHost.Dotnet;
        var library = workspace.CreateConsumerProject(host, workspace.GetAuthorPackage(TransitiveScope).PackageId, outputType: "Library");
        var application = workspace.CreateConsumerProject(host, packageId: null, projectReference: library.ProjectFile);
        File.WriteAllText(Path.Combine(application.Directory, LicenseFileName), workspace.CreateLicense());

        var result = workspace.Build(host, application.ProjectFile);

        result.ShouldSucceed();
        application.GetOutputAssemblies().Should().NotBeEmpty();
    }
}
