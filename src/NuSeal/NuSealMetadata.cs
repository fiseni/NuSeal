namespace NuSeal;

internal static partial class NuSealMetadata
{
    /*
     The following constants are not defined here. They're generated during the build
     from the properties in NuSeal.csproj (see the GenerateNuSealMetadata target).
    
     Version:
            The NuSeal version. The token of a package depends on it.
            That's what keeps the assemblies created by different NuSeal versions apart.
    
     PackageTokenPlaceholder:
            This assembly is a template. Each protected package gets its own copy of it (see PackageAssembly),
            where all occurrences of this placeholder are replaced with the token of that package.
            The placeholder is part of the assembly name and the name of the validation task.
    
     AssemblyName:
            The name of this assembly. It ends with the placeholder.

     PackageToolsFolder:
            The folder in the protected package, where the assembly created for that package is packed.
            The generated assets load the validation task from there.
    */


    public const string ValidateTaskName = nameof(ValidateLicenseTask_PackageToken0000);
}
