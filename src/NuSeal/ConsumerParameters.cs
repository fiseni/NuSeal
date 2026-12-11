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

        var conditionExpression = ParseCondition(condition);
        CustomCondition = conditionExpression;
        if (conditionExpression is null && Options.ValidationScope == NuSealValidationScope.Transitive)
        {
            conditionExpression = TransitiveScopeCondition;
        }

        var licenseConditions = pems
            .SelectMany(pem => pem.AllowedLicenses.Select(license => $"'$({pem.LicenseVariableName})' != '{license}'"))
            .ToArray();

        var conditions = new List<string>();
        if (conditionExpression is not null)
        {
            conditions.Add(licenseConditions.Length > 0 ? $"({conditionExpression})" : conditionExpression);
        }
        conditions.AddRange(licenseConditions);

        TargetCondition = conditions.Count > 0
            ? $"Condition=\"{EscapeXmlAttribute(string.Join(" And ", conditions))}\""
            : "";
    }

    // The condition of the validation for the transitive scope, unless the author defines one.
    // The assets flow to all projects that consume the package, directly or transitively, so only the executables are validated.
    // That holds for the projects that use PackageReference. With packages.config nothing flows; the assets are imported only
    // into the projects where the package is installed, and those are validated whatever their output type is.
    // Otherwise a package installed only in a class library would never be validated.
    internal const string TransitiveScopeCondition = "'$(OutputType)' == 'Exe' Or '$(OutputType)' == 'WinExe' Or '$(NuGetProjectStyle)' != 'PackageReference'";

    public string OutputPath { get; }
    public string PackageId { get; }
    public PemData[] Pems { get; }
    public string? CustomCondition { get; }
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

    internal static string EscapeXmlAttribute(string value)
    {
        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace("\"", "&quot;");
    }

    internal static string? ParseCondition(string? condition)
    {
        if (string.IsNullOrWhiteSpace(condition))
            return null;

        var parsedCondition = condition!.Replace("##", "@").Replace("#", "$");

        return parsedCondition.Length >= 2 && parsedCondition[0] == '"' && parsedCondition[parsedCondition.Length - 1] == '"'
            ? parsedCondition.Substring(1, parsedCondition.Length - 2)
            : parsedCondition;
    }

    // The rule of NuGet for package IDs. NuGet refuses anything else when the package is created;
    // we refuse it earlier, since the ID is written to the generated assets too.
    internal const int PackageIdMaxLength = 100;

    internal static bool IsValidPackageId(string packageId)
        => packageId.Length <= PackageIdMaxLength
        && Regex.IsMatch(packageId, @"^\w+([.-]\w+)*\z", RegexOptions.CultureInvariant);

    internal static bool IsValidOption<TEnum>(string? value) where TEnum : struct, Enum
        => string.IsNullOrWhiteSpace(value)
        || Enum.GetNames(typeof(TEnum)).Contains(value, StringComparer.OrdinalIgnoreCase);

    // The product names and the allowed licenses are written to the generated assets as they are.
    // The assets are imported into the projects of all end users, and a value that breaks them (the XML, or the MSBuild expressions)
    // breaks their builds. So, the characters that can't be written safely are refused while the assets are generated.
    //
    // - Product name: It's the value of an XML attribute and of MSBuild item metadata, and the name of the license file.
    // - Allowed license: It's a string literal (in single quotes) of the MSBuild condition of the validation target.
    internal const string ProductNameInvalidCharacters = "&<>\"$@%\\/:*?|";
    internal const string AllowedLicenseInvalidCharacters = "&<>\"'$@%";

    internal static char? GetInvalidProductNameCharacter(string productName)
        => GetInvalidCharacter(productName, ProductNameInvalidCharacters, refuseControlCharacters: true);

    internal static char? GetInvalidAllowedLicenseCharacter(string allowedLicense)
        => GetInvalidCharacter(allowedLicense, AllowedLicenseInvalidCharacters, refuseControlCharacters: true);

    internal static char? GetInvalidConditionCharacter(string? condition)
    {
        foreach (var character in ParseCondition(condition) ?? "")
        {
            if (char.IsControl(character) && character != '\t' && character != '\r' && character != '\n')
                return character;
        }

        return null;
    }

    private static char? GetInvalidCharacter(string? value, string invalidCharacters, bool refuseControlCharacters)
    {
        if (value is null)
            return null;

        foreach (var character in value)
        {
            if (invalidCharacters.IndexOf(character) >= 0 || (refuseControlCharacters && char.IsControl(character)))
                return character;
        }

        return null;
    }
}
