using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NuSeal;

internal class ConsumerParameters
{
    public ConsumerParameters(
        string outputPath,
        string packageId,
        PemData[] pems,
        string? condition,
        string? propsFile,
        string? targetsFile,
        string? validationMode,
        string? validationScope,
        string? bannerOnInvalidLicense)
    {
        OutputPath = outputPath;
        PackageId = packageId;
        Pems = pems;
        PropsFile = string.IsNullOrWhiteSpace(propsFile) ? null : propsFile;
        TargetsFile = string.IsNullOrWhiteSpace(targetsFile) ? null : targetsFile;

        Options = new NuSealOptions(validationMode, validationScope);
        ValidationMode = Options.ValidationMode.ToString();
        ValidationScope = Options.ValidationScope.ToString();
        BannerOnInvalidLicense = NormalizeBanner(bannerOnInvalidLicense);

        PackageToken = PackageAssembly.GetToken(packageId);
        PackageAssemblyName = PackageAssembly.GetAssemblyName(packageId);
        PackageTaskName = PackageAssembly.GetTaskName(packageId);

        string? conditionExpression;
        if (string.IsNullOrWhiteSpace(condition))
        {
            conditionExpression = Options.ValidationScope == NuSealValidationScope.Transitive
                ? "'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe'"
                : null;
        }
        else
        {
            var parsedCondition = condition!.Replace("##", "@").Replace("#", "$");
            conditionExpression = parsedCondition.Length >= 2 && parsedCondition[0] == '"' && parsedCondition[parsedCondition.Length - 1] == '"'
                ? parsedCondition.Substring(1, parsedCondition.Length - 2)
                : parsedCondition;
        }

        var licenseConditions = pems
            .SelectMany(pem => pem.AllowedLicenses.Select(license => $"'$({GetLicensePropertyName(pem.ProductName)})' != '{license}'"))
            .ToArray();

        var conditions = new List<string>();
        if (conditionExpression is not null)
        {
            conditions.Add(licenseConditions.Length > 0 ? $"({conditionExpression})" : conditionExpression);
        }
        conditions.AddRange(licenseConditions);

        TargetCondition = conditions.Count > 0
            ? $"Condition=\"{string.Join(" And ", conditions)}\""
            : "";
    }

    public string OutputPath { get; }
    public string PackageId { get; }
    public PemData[] Pems { get; }
    public string TargetCondition { get; }
    public string? PropsFile { get; }
    public string? TargetsFile { get; }
    public string ValidationMode { get; }
    public string ValidationScope { get; }
    public string BannerOnInvalidLicense { get; }
    public string PackageToken { get; }
    public string PackageAssemblyName { get; }
    public string PackageTaskName { get; }
    public NuSealOptions Options { get; }

    internal static string NormalizeBanner(string? banner)
    {
        if (string.IsNullOrWhiteSpace(banner))
            return "";

        var lines = EscapeMsBuildString(banner!)
            .Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n')
            .Select(x => x.Trim());

        return string.Join(Environment.NewLine, lines).Trim();
    }

    internal static string EscapeMsBuildString(string value)
    {
        return value
            .Replace("%", "%25")
            .Replace("$", "%24")
            .Replace("@", "%40")
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }

    // The name of the property the end users set to declare one of the allowed licenses.
    // MSBuild property names may contain only letters, digits, underscores and hyphens, and can't start with a digit or a hyphen.
    // Anything else (e.g. the dot in "Acme.Toolkit") is replaced with an underscore; otherwise the generated condition can't be evaluated.
    internal static string GetLicensePropertyName(string productName)
    {
        var name = Regex.Replace(productName, "[^A-Za-z0-9_-]", "_");
        if (name.Length > 0 && (char.IsDigit(name[0]) || name[0] == '-'))
        {
            name = $"_{name}";
        }
        return $"{name}License";
    }
}
