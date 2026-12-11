namespace IntegrationTests;

// What an end user with an old-style .NET Framework project experiences; the protected package is installed with packages.config.
// The assets of the package are imported from the `packages` directory of the solution, and only MSBuild.exe builds these projects.
[Collection(IntegrationCollection.Name)]
public sealed class PackagesConfigTests(TestWorkspace workspace)
{
    private const string LicenseFileName = $"{TestWorkspace.ProductName}.lic";
    private const string TransitiveScope = "<NuSealValidationScope>Transitive</NuSealValidationScope>";

    [MSBuildExeFact]
    public void Build_Fails_AndCompilesNothing_GivenNoLicense()
    {
        var solution = workspace.CreatePackagesConfigSolution();
        var application = workspace.CreatePackagesConfigProject(solution, workspace.GetAuthorPackage().PackageId);

        var result = workspace.Build(BuildHost.MSBuildExe, application.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL101");
        application.GetOutputAssemblies().Should().BeEmpty();
    }

    [MSBuildExeFact]
    public void Build_Succeeds_GivenValidLicenseFile()
    {
        var solution = workspace.CreatePackagesConfigSolution();
        var application = workspace.CreatePackagesConfigProject(solution, workspace.GetAuthorPackage().PackageId);
        File.WriteAllText(Path.Combine(application.Directory, LicenseFileName), workspace.CreateLicense());

        var result = workspace.Build(BuildHost.MSBuildExe, application.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings();
        application.GetOutputAssemblies().Should().NotBeEmpty();
    }

    // With packages.config the assets don't flow to the projects that reference the library; they are imported only where the package is installed.
    // The library is the only place where the license can be validated, so it's validated even though it's not an executable.
    [MSBuildExeFact]
    public void Build_Fails_GivenTransitiveScope_AndPackageInstalledOnlyInLibrary_AndNoLicense()
    {
        var solution = workspace.CreatePackagesConfigSolution();
        var library = workspace.CreatePackagesConfigProject(solution, workspace.GetAuthorPackage(TransitiveScope).PackageId, outputType: "Library");
        var application = workspace.CreatePackagesConfigProject(solution, packageId: null, projectReference: library);

        var result = workspace.Build(BuildHost.MSBuildExe, application.ProjectFile);

        result.ShouldFail();
        result.ShouldHaveNuSealErrors("NUSEAL101");
        library.GetOutputAssemblies().Should().BeEmpty();
        application.GetOutputAssemblies().Should().BeEmpty();
    }

    [MSBuildExeFact]
    public void Build_Succeeds_GivenTransitiveScope_AndPackageInstalledOnlyInLibrary_AndValidLicense()
    {
        var solution = workspace.CreatePackagesConfigSolution();
        var library = workspace.CreatePackagesConfigProject(solution, workspace.GetAuthorPackage(TransitiveScope).PackageId, outputType: "Library");
        var application = workspace.CreatePackagesConfigProject(solution, packageId: null, projectReference: library);
        File.WriteAllText(Path.Combine(solution, LicenseFileName), workspace.CreateLicense());

        var result = workspace.Build(BuildHost.MSBuildExe, application.ProjectFile);

        result.ShouldSucceed();
        result.ShouldHaveNuSealWarnings();
        application.GetOutputAssemblies().Should().NotBeEmpty();
    }
}
