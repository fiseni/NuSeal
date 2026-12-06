namespace NuSeal;

internal static partial class NuSealMetadata
{
    /*
     The following constants are not defined here. They're generated during the build
     from the properties in NuSeal.csproj (see the GenerateNuSealMetadata target).
    
     Version:
            The NuSeal version. The token of a package depends on it.
            That's what keeps the assemblies created by different NuSeal versions apart.
    
     AssemblyName:
            The name of this assembly. Each protected package gets an assembly created from it (see PackageAssembly),
            and the token of that package is appended to the name.

     PackageToolsFolder:
            The folder in the protected package, where the assembly created for that package is packed.
            The generated assets load the validation task from there.
    */


    public const string ValidateTaskName = nameof(ValidateLicenseTask);
}
