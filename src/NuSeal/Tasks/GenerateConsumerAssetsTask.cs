using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using System;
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

    [Output]
    public string NuSealPackageAssembly { get; set; } = "";

    public override bool Execute()
    {
        if (string.IsNullOrEmpty(ConsumerOutputPath))
        {
            Log.LogCodedError(NuSealCodes.OutputPathNotSet, "The value of $(OutputPath) is empty.");
            return false;
        }

        if (string.IsNullOrEmpty(ConsumerPackageId))
        {
            Log.LogCodedError(NuSealCodes.PackageIdNotSet, "The PackageId property must be defined.");
            return false;
        }

        if (ConsumerPems is null || ConsumerPems.Length == 0)
        {
            Log.LogCodedError(NuSealCodes.PemNotDefined, "No public key PEM files are defined. Add a `NuSealPem` item with the path to the PEM file, and the `ProductName` metadata.");
            return false;
        }

        var pemFiles = ConsumerPems.Select(x => x.GetMetadata("FullPath")).ToArray();

        var missingPemFile = pemFiles.FirstOrDefault(x => !File.Exists(x));
        if (missingPemFile is not null)
        {
            Log.LogCodedError(NuSealCodes.PemFileNotFound, "The PEM file '{0}' defined in `NuSealPem` does not exist.", missingPemFile);
            return false;
        }

        var pems = ConsumerPems.Select((x, i) =>
        {
            var publicKeyPem = File.ReadAllText(pemFiles[i]);
            var productName = x.GetMetadata("ProductName");
            var allowedLicenses = x.GetMetadata("AllowedLicenses").Split([';'], StringSplitOptions.RemoveEmptyEntries);
            var pemData = new PemData(productName, publicKeyPem)
            {
                AllowedLicenses = allowedLicenses
            };
            return pemData;
        }).ToArray();

        if (pems.Any(x => string.IsNullOrEmpty(x.ProductName)))
        {
            Log.LogCodedError(NuSealCodes.PemProductNameNotSet, "The `NuSealPem` items must contain `ProductName` metadata.");
            return false;
        }

        // The content of the PEM file is shipped with the protected package.
        // We refuse anything that is not solely a public key, so a private key is never packed by mistake.
        for (var i = 0; i < pems.Length; i++)
        {
            if (!RsaPublicKeyReader.IsRsaPublicKey(pems[i].PublicKeyPem))
            {
                Log.LogCodedError(NuSealCodes.PemNotPublicKey, "The PEM file '{0}' must contain an RSA public key, and nothing else. Never provide the private key, the file content is packed in the NuGet package.", pemFiles[i]);
                return false;
            }
        }

        try
        {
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

            // The output directory may not exist yet (e.g. the outer build of a multi-targeted project).
            Directory.CreateDirectory(parameters.OutputPath);

            File.WriteAllText(propsOutputFile, props);
            File.WriteAllText(targetsOutputFile, targets);
            File.WriteAllBytes(packageAssemblyOutputFile, packageAssembly);

            NuSealPackageAssembly = Path.GetFullPath(packageAssemblyOutputFile);
            return true;
        }
        catch (Exception ex)
        {
            Log.LogCodedError(NuSealCodes.AssetsGenerationFailed, "Failed to generate the NuSeal assets for the package '{0}'. {1}", ConsumerPackageId, ex);
            return false;
        }
    }
}
