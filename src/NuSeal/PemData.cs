using System.Text.RegularExpressions;

namespace NuSeal;

internal class PemData
{
    public PemData(string productName, string publicKeyPem)
    {
        ProductName = productName;
        PublicKeyPem = publicKeyPem;
        LicenseVariableName = GetLicenseVariableName(ProductName);
    }

    public string ProductName { get; }
    public string PublicKeyPem { get; }
    public string LicenseVariableName { get; }
    public string[] AllowedLicenses { get; set; } = [];

    // The name of the license variable of the product. The end users use it in two ways:
    // - As an MSBuild property, to declare one of the allowed licenses.
    // - As an environment variable, to provide the content of the license.
    //
    // MSBuild property names may contain only letters, digits, underscores and hyphens, and can't start with a digit or a hyphen.
    // Anything else (e.g. the dot in "Acme.Toolkit") is replaced with an underscore; otherwise the generated condition can't be evaluated.
    internal static string GetLicenseVariableName(string productName)
    {
        var name = Regex.Replace(productName ?? "", "[^A-Za-z0-9_-]", "_");
        if (name.Length > 0 && (char.IsDigit(name[0]) || name[0] == '-'))
        {
            name = $"_{name}";
        }
        return $"{name}License";
    }
}
