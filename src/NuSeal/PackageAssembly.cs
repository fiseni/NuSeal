using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NuSeal;

// The end users may consume protected packages of several authors, and each package brings its own copy of our assembly.
// MSBuild identifies the tasks solely by name, and the .NET Framework MSBuild (Visual Studio) loads only one assembly per name,
// regardless of its path. If all copies had the same names, one package would run the validation task shipped in another package.
//
// So, each protected package gets an assembly of its own; a copy of this assembly, where the placeholder
// in the assembly name and in the name of the validation task is replaced with the token of the package.
//
// The token has the same length as the placeholder, and both contain only ASCII characters.
// The names are replaced in place, the size and the layout of the assembly remain the same. We need no metadata rewriter for that.
internal static class PackageAssembly
{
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

        var token = string.Concat(hash.Select(x => x.ToString("x2"))).Substring(0, NuSealMetadata.PackageTokenPlaceholder.Length);
        return token;
    }

    public static string GetAssemblyName(string packageId)
        => NuSealMetadata.AssemblyName.Replace(NuSealMetadata.PackageTokenPlaceholder, GetToken(packageId));

    public static string GetTaskName(string packageId)
        => NuSealMetadata.ValidateTaskName.Replace(NuSealMetadata.PackageTokenPlaceholder, GetToken(packageId));

    public static byte[] Create(byte[] nuSealAssembly, string packageId)
    {
        var placeholder = NuSealMetadata.PackageTokenPlaceholder;
        var token = GetToken(packageId);

        var output = (byte[])nuSealAssembly.Clone();

        // The names in the metadata are stored as UTF-8.
        var replacements = Replace(output, Encoding.UTF8.GetBytes(placeholder), Encoding.UTF8.GetBytes(token));

        if (replacements == 0)
            throw new InvalidOperationException($"The NuSeal assembly does not contain the placeholder '{placeholder}'.");

        // The string literals and the version resource are stored as UTF-16.
        Replace(output, Encoding.Unicode.GetBytes(placeholder), Encoding.Unicode.GetBytes(token));

        return output;
    }

    private static int Replace(byte[] content, byte[] oldValue, byte[] newValue)
    {
        if (oldValue.Length != newValue.Length)
            throw new ArgumentException("The values must have the same length.");

        var replacements = 0;
        var index = 0;

        while (index <= content.Length - oldValue.Length)
        {
            if (IsMatch(content, index, oldValue))
            {
                Buffer.BlockCopy(newValue, 0, content, index, newValue.Length);
                index += oldValue.Length;
                replacements++;
            }
            else
            {
                index++;
            }
        }

        return replacements;
    }

    private static bool IsMatch(byte[] content, int index, byte[] value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (content[index + i] != value[i])
                return false;
        }
        return true;
    }
}
