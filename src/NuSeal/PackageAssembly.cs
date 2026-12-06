using Mono.Cecil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NuSeal;

// The end users may consume protected packages of several authors, and each package brings its own copy of our assembly.
// MSBuild identifies the tasks solely by name, and the .NET Framework MSBuild (Visual Studio) loads only one assembly per name,
// regardless of its path. If all copies had the same names, one package would run the validation task shipped in another package.
//
// So, each protected package gets an assembly of its own. It's created from this assembly, where:
// - The token of the package is appended to the assembly name and to the name of the validation task.
// - The types that are used only to create the package are removed, and so is the reference to Mono.Cecil.
//   The assembly is packed without any dependencies, it may reference only what MSBuild provides on the end user's machine.
// - It has its own MVID. It's a different assembly, and it must not share the identity of the module with any other.
internal static class PackageAssembly
{
    private const int TokenLength = 16;

    // The types that are used only to create the protected package. None of them is used by the validation task.
    // Everything that depends on Mono.Cecil must be listed here.
    private static readonly string[] _packagingTypes =
    [
        nameof(GenerateConsumerAssetsTask),
        nameof(ConsumerParameters),
        nameof(Assets),
        nameof(PackageAssembly),
        nameof(NuSealMetadata),
    ];

    // The token depends on the package ID and the NuSeal version.
    // The assemblies that have the same name are always identical, they're created from the same NuSeal assembly.
    //
    // The version must remain part of the token; the names contain nothing else that depends on it.
    // The end users may build projects that consume different versions of a protected package in a single build,
    // and those versions may be created with different NuSeal versions.
    public static string GetToken(string packageId)
        => GetToken(packageId, NuSealMetadata.Version);

    internal static string GetToken(string packageId, string nuSealVersion)
    {
        var input = $"{packageId.ToLowerInvariant()}|{nuSealVersion}";

        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(input));

        var token = string.Concat(hash.Select(x => x.ToString("x2"))).Substring(0, TokenLength);
        return token;
    }

    public static string GetAssemblyName(string packageId)
        => $"{NuSealMetadata.AssemblyName}_{GetToken(packageId)}";

    public static string GetTaskName(string packageId)
        => $"{NuSealMetadata.ValidateTaskName}_{GetToken(packageId)}";

    public static byte[] Create(byte[] nuSealAssembly, string packageId)
    {
        using var input = new MemoryStream(nuSealAssembly, writable: false);
        using var assembly = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = new NoAssemblyResolver() });
        var module = assembly.MainModule;

        var validateTask = module.Types.FirstOrDefault(x => x.Name == NuSealMetadata.ValidateTaskName);

        if (validateTask is null || assembly.Name.Name != NuSealMetadata.AssemblyName)
            throw new InvalidOperationException($"The assembly '{assembly.Name.Name}' is not the NuSeal assembly.");

        var assemblyName = GetAssemblyName(packageId);
        assembly.Name.Name = assemblyName;
        module.Name = $"{assemblyName}.dll";
        validateTask.Name = GetTaskName(packageId);

        foreach (var type in module.Types.Where(x => _packagingTypes.Contains(x.Name)).ToArray())
        {
            module.Types.Remove(type);
        }

        // The attributes are stored as blobs, and the names of the types they refer to are part of the blob;
        // e.g. the compiler generated attribute that binds an iterator method to its state machine, a nested type of the validation task.
        // The attributes are written as they were, unless their arguments are read. Then, the types they refer to are written with their new names.
        // The attributes that can't be read without the referenced assemblies (e.g. the ones with enum arguments) remain as they were.
        foreach (var attribute in GetAttributeProviders(assembly).SelectMany(x => x.CustomAttributes))
        {
            _ = attribute.ConstructorArguments;
        }

        foreach (var reference in module.AssemblyReferences.Where(x => x.Name.StartsWith("Mono.Cecil", StringComparison.Ordinal)).ToArray())
        {
            module.AssemblyReferences.Remove(reference);
        }

        // The MVID is computed from the content of the created assembly.
        // So, it's unique for the package, and the same input always produces the same assembly.
        // The symbols are not written; they belong to the original assembly.
        using var output = new MemoryStream();
        assembly.Write(output, new WriterParameters { DeterministicMvid = true });
        return output.ToArray();
    }

    // The referenced assemblies are never resolved. The created assembly must not depend on what is available on the author's machine.
    private sealed class NoAssemblyResolver : IAssemblyResolver
    {
        public AssemblyDefinition? Resolve(AssemblyNameReference name) => null;
        public AssemblyDefinition? Resolve(AssemblyNameReference name, ReaderParameters parameters) => null;
        public void Dispose() { }
    }

    private static IEnumerable<ICustomAttributeProvider> GetAttributeProviders(AssemblyDefinition assembly)
    {
        yield return assembly;
        yield return assembly.MainModule;

        foreach (var type in assembly.MainModule.GetTypes())
        {
            yield return type;

            foreach (var member in type.Fields) yield return member;
            foreach (var member in type.Properties) yield return member;
            foreach (var member in type.Events) yield return member;
            foreach (var member in type.Methods)
            {
                yield return member;
                yield return member.MethodReturnType;
                foreach (var parameter in member.Parameters) yield return parameter;
            }
        }
    }
}
