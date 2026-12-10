using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace NuSeal;

internal class FileUtils
{
    internal static bool TryGetLicense(string targetAssemblyPath, string productName, [NotNullWhen(true)] out LicenseSource? license)
    {
        if (string.IsNullOrWhiteSpace(targetAssemblyPath))
        {
            license = null;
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

        return TryGetLicenseFromDirectory(directory, productName, out license);
    }

    internal static bool TryGetLicenseFromDirectory(string? directory, string productName, [NotNullWhen(true)] out LicenseSource? license)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(productName))
        {
            license = null;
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
                    license = LicenseSource.FromFile(file, File.ReadAllText(file).Trim());
                    return true;
                }
                dir = dir.Parent;
            }
        }
        catch
        {
        }

        license = null;
        return false;
    }
}
