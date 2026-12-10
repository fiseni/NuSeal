using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NuSeal;

public partial class GenerateConsumerAssetsTask : Task
{
    public string ConsumerOutputPath { get; set; } = "";

    public string ConsumerPackageId { get; set; } = "";

    public ITaskItem[] ConsumerPems { get; set; } = Array.Empty<ITaskItem>();

    public string? ConsumerCondition { get; set; }

    public string? ConsumerPropsFile { get; set; }

    public string? ConsumerTargetsFile { get; set; }

    public string? ValidationMode { get; set; }

    public string? ValidationScope { get; set; }

    public string? BannerOnInvalidLicense { get; set; }

    public bool CheckCondition { get; set; }

    [Output]
    public string NuSealPackageAssembly { get; set; } = "";

    [Output]
    public string NuSealConditionCheckFile { get; set; } = "";

    public override bool Execute()
    {
        try
        {
            if (!TryValidate(out var pems))
                return false;

            var parameters = new ConsumerParameters(
                outputPath: ConsumerOutputPath,
                packageId: ConsumerPackageId,
                pems: pems,
                condition: ConsumerCondition,
                propsFile: ConsumerPropsFile,
                targetsFile: ConsumerTargetsFile,
                validationMode: ValidationMode,
                validationScope: ValidationScope,
                bannerOnInvalidLicense: BannerOnInvalidLicense);

            var props = Assets.GenerateProps(parameters);
            var targets = Assets.GenerateTargets(parameters);
            var packageAssembly = PackageAssembly.Create(File.ReadAllBytes(typeof(GenerateConsumerAssetsTask).Assembly.Location), parameters.PackageId);

            props = Assets.AppendConsumerAsset(props, parameters.PropsFile);
            targets = Assets.AppendConsumerAsset(targets, parameters.TargetsFile);

            var propsOutputFile = Path.Combine(parameters.OutputPath, $"{parameters.PackageId}.props");
            var targetsOutputFile = Path.Combine(parameters.OutputPath, $"{parameters.PackageId}.targets");
            var packageAssemblyOutputFile = Path.Combine(parameters.OutputPath, $"{parameters.PackageAssemblyName}.dll");

            Assets.EnsureValid(props, Path.GetFileName(propsOutputFile));
            Assets.EnsureValid(targets, Path.GetFileName(targetsOutputFile));

            // The output directory may not exist yet (e.g. the outer build of a multi-targeted project).
            Directory.CreateDirectory(parameters.OutputPath);

            File.WriteAllText(propsOutputFile, props);
            File.WriteAllText(targetsOutputFile, targets);
            File.WriteAllBytes(packageAssemblyOutputFile, packageAssembly);

            NuSealPackageAssembly = Path.GetFullPath(packageAssemblyOutputFile);

            if (CheckCondition && parameters.CustomCondition is not null)
            {
                var conditionCheck = Assets.GenerateConditionCheckTarget(parameters);
                var conditionCheckOutputFile = Path.Combine(parameters.OutputPath, Assets.GetConditionCheckFileName(parameters));
                Assets.EnsureValid(conditionCheck, Path.GetFileName(conditionCheckOutputFile));
                File.WriteAllText(conditionCheckOutputFile, conditionCheck);

                NuSealConditionCheckFile = Path.GetFullPath(conditionCheckOutputFile);
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.LogCodedError(NuSealCodes.AssetsGenerationFailed, "Failed to generate the NuSeal assets for the package '{0}'. {1}", ConsumerPackageId, ex);
            return false;
        }
    }

    private bool TryValidate(out PemData[] pems)
    {
        ValidateOutputPath();
        ValidatePackageId();
        pems = ValidatePems();
        ValidateCondition();
        ValidateOption<NuSealValidationMode>(ValidationMode, "NuSealValidationMode", NuSealCodes.ValidationModeNotValid);
        ValidateOption<NuSealValidationScope>(ValidationScope, "NuSealValidationScope", NuSealCodes.ValidationScopeNotValid);
        ValidateIncludedFile(ConsumerPropsFile, "NuSealIncludePropsFile");
        ValidateIncludedFile(ConsumerTargetsFile, "NuSealIncludeTargetsFile");

        return !Log.HasLoggedErrors;
    }

    private void ValidateOutputPath()
    {
        if (string.IsNullOrWhiteSpace(ConsumerOutputPath))
        {
            Log.LogCodedError(NuSealCodes.OutputPathNotSet, "The value of $(OutputPath) is empty.");
        }
    }

    private void ValidatePackageId()
    {
        if (string.IsNullOrWhiteSpace(ConsumerPackageId))
        {
            Log.LogCodedError(NuSealCodes.PackageIdNotSet, "The PackageId property must be defined.");
        }
        else if (!ConsumerParameters.IsValidPackageId(ConsumerPackageId))
        {
            Log.LogCodedError(NuSealCodes.PackageIdNotValid,
                "The package ID '{0}' is not valid. It may contain only letters, digits and underscores, separated by single dots or hyphens, and it can't be longer than {1} characters.",
                ConsumerPackageId, ConsumerParameters.PackageIdMaxLength);
        }
    }

    private PemData[] ValidatePems()
    {
        if (ConsumerPems is null || ConsumerPems.Length == 0)
        {
            Log.LogCodedError(NuSealCodes.PemNotDefined, "No public key PEM files are defined. Add a `NuSealPem` item with the path to the PEM file, and the `ProductName` metadata.");
            return [];
        }

        var pems = new List<PemData>();

        foreach (var item in ConsumerPems)
        {
            var pemFile = item.GetMetadata("FullPath");
            var publicKeyPem = "";

            if (!File.Exists(pemFile))
            {
                Log.LogCodedError(NuSealCodes.PemFileNotFound, "The PEM file '{0}' defined in `NuSealPem` does not exist.", pemFile);
            }
            else
            {
                publicKeyPem = File.ReadAllText(pemFile);
                if (!RsaPublicKeyReader.IsRsaPublicKey(publicKeyPem))
                {
                    Log.LogCodedError(NuSealCodes.PemNotPublicKey, "The PEM file '{0}' must contain an RSA public key, and nothing else. Never provide the private key, the file content is packed in the NuGet package.", pemFile);
                }
            }

            var productName = item.GetMetadata("ProductName").Trim();

            if (string.IsNullOrWhiteSpace(productName))
            {
                Log.LogCodedError(NuSealCodes.PemProductNameNotSet, "The `NuSealPem` items must contain `ProductName` metadata. PEM file: '{0}'.", pemFile);
            }
            else if (ConsumerParameters.GetInvalidProductNameCharacter(productName) is char productNameCharacter)
            {
                Log.LogCodedError(NuSealCodes.ProductNameNotValid,
                    "The product name '{0}' defined in `NuSealPem` contains the character {1}, which is not allowed. Don't use control characters, nor any of these characters: {2}",
                    productName, DescribeCharacter(productNameCharacter), DescribeCharacters(ConsumerParameters.ProductNameInvalidCharacters));
            }

            var allowedLicenses = item.GetMetadata("AllowedLicenses")
                .Split([';'], StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .ToArray();

            foreach (var allowedLicense in allowedLicenses)
            {
                if (ConsumerParameters.GetInvalidAllowedLicenseCharacter(allowedLicense) is char allowedLicenseCharacter)
                {
                    Log.LogCodedError(NuSealCodes.AllowedLicenseNotValid,
                        "The allowed license '{0}' defined in `NuSealPem` contains the character {1}, which is not allowed. Don't use control characters, nor any of these characters: {2}",
                        allowedLicense, DescribeCharacter(allowedLicenseCharacter), DescribeCharacters(ConsumerParameters.AllowedLicenseInvalidCharacters));
                }
            }

            pems.Add(new PemData(productName, publicKeyPem)
            {
                AllowedLicenses = allowedLicenses
            });
        }

        return pems.ToArray();
    }

    private void ValidateCondition()
    {
        if (ConsumerParameters.GetInvalidConditionCharacter(ConsumerCondition) is char conditionCharacter)
        {
            Log.LogCodedError(NuSealCodes.ConditionNotValid,
                "The condition defined in `NuSealCondition` contains the control character {0}, which is not allowed.",
                DescribeCharacter(conditionCharacter));
        }
    }

    private void ValidateOption<TEnum>(string? value, string propertyName, string code) where TEnum : struct, Enum
    {
        if (!ConsumerParameters.IsValidOption<TEnum>(value))
        {
            Log.LogCodedError(code,
                "The value '{0}' of `{1}` is not valid. The available values are: {2}.",
                value!, propertyName, string.Join(", ", Enum.GetNames(typeof(TEnum))));
        }
    }

    private void ValidateIncludedFile(string? file, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(file))
            return;

        if (!File.Exists(file))
        {
            Log.LogCodedError(NuSealCodes.IncludedFileNotFound, "The file '{0}' defined in `{1}` does not exist.", file!, propertyName);
        }
        else if (Assets.GetProjectFileError(File.ReadAllText(file)) is string error)
        {
            Log.LogCodedError(NuSealCodes.IncludedFileNotValid, "The file '{0}' defined in `{1}` is not a valid MSBuild file. {2}", file!, propertyName, error);
        }
    }

    private static string DescribeCharacter(char character)
        => char.IsControl(character) ? $"U+{(int)character:X4}" : $"'{character}'";

    private static string DescribeCharacters(string characters)
        => string.Join(" ", characters.ToCharArray());
}
