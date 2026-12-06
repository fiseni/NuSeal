using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace NuSeal;

internal class FileUtils
{
    internal static bool TryGetLicense(string targetAssemblyPath, string productName, [NotNullWhen(true)] out LicenseFile? licenseFile)
    {
        if (string.IsNullOrWhiteSpace(targetAssemblyPath))
        {
            licenseFile = null;
            return false;
        }

        string? directory;
        try
        {
            directory = Path.GetDirectoryName(targetAssemblyPath);
        }
        catch
        {
            directory = null;
        }

        return TryGetLicenseFromDirectory(directory, productName, out licenseFile);
    }

    internal static bool TryGetLicenseFromDirectory(string? directory, string productName, [NotNullWhen(true)] out LicenseFile? licenseFile)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(productName))
        {
            licenseFile = null;
            return false;
        }

        var licenseFileName = $"{productName}.lic";

        try
        {
            var dir = new DirectoryInfo(directory!);
            while (dir is not null)
            {
                var file = Path.Combine(dir.FullName, licenseFileName);
                if (File.Exists(file))
                {
                    licenseFile = new LicenseFile(file, File.ReadAllText(file).Trim());
                    return true;
                }
                dir = dir.Parent;
            }
        }
        catch
        {
        }

        licenseFile = null;
        return false;
    }
}
