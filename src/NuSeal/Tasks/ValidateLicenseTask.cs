using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NuSeal;

// The token of the package is appended to the name of this class in the assembly created for each protected package (see PackageAssembly).
// So, the name of the task is unique per package, and the packages of different authors never run each other's task.
public partial class ValidateLicenseTask : Task
{
    public string TargetAssemblyPath { get; set; } = "";
    public string ProjectDirectory { get; set; } = "";
    public string ProtectedPackageId { get; set; } = "";
    public ITaskItem[] Pems { get; set; } = Array.Empty<ITaskItem>();
    public string ValidationMode { get; set; } = "";
    public string ValidationScope { get; set; } = "";
    public string BannerOnInvalidLicense { get; set; } = "";

    public override bool Execute()
    {
        if (string.IsNullOrWhiteSpace(TargetAssemblyPath)
            || string.IsNullOrWhiteSpace(ProtectedPackageId)
            || Pems is null
            || Pems.Length == 0
            || string.IsNullOrWhiteSpace(ValidationMode))
        {
            // This should never happen as we always pass all arguments while preparing assets for authors.
            // If that's the case, something went really wrong, and we won't break end users' builds.
            // It's a message, not a warning. The end users may treat warnings as errors, and a warning would break their builds.
            Log.LogCodedMessage(NuSealCodes.ValidationArgumentsNotValid,
                "The license validation was skipped. The arguments of the validation task are not valid. NuGet package: '{0}'.",
                ProtectedPackageId ?? "");
            return true;
        }

        var options = new NuSealOptions(ValidationMode, ValidationScope);

        try
        {
            var pems = Pems.Select(x =>
            {
                var publicKeyPem = x.ItemSpec.Trim();
                var productName = x.GetMetadata("ProductName");
                return new PemData(productName, publicKeyPem);
            }).ToArray();

            // The license file that we report, if none of them is valid. That's the one that is closest to a valid license.
            LicenseFile? bestLicenseFile = null;
            var bestValidationResult = LicenseValidationResult.Invalid;

            foreach (var pem in pems)
            {
                foreach (var licenseFile in GetLicenseFiles(pem.ProductName))
                {
                    var validationResult = LicenseValidator.Validate(pem, licenseFile.Content);
                    if (validationResult == LicenseValidationResult.Valid)
                    {
                        return true;
                    }

                    if (bestLicenseFile is null || validationResult < bestValidationResult)
                    {
                        bestLicenseFile = licenseFile;
                        bestValidationResult = validationResult;
                    }
                }
            }

            if (bestLicenseFile is null)
            {
                var licenseFileNames = string.Join(" or ", pems.Select(x => $"'{x.ProductName}.lic'").Distinct());

                return Report(options, NuSealCodes.LicenseNotFound,
                    "No license file found for the NuGet package '{0}'. Place the license file {1} in the project directory, or in any of its parent directories.",
                    ProtectedPackageId, licenseFileNames);
            }

            if (bestValidationResult == LicenseValidationResult.ExpiredWithinGracePeriod)
            {
                // It's a warning regardless of the validation mode.
                Log.LogCodedWarning(NuSealCodes.LicenseExpiredWithinGracePeriod,
                    "The license for the NuGet package '{0}' has expired, but it is within the grace period. Please renew your license soon. License file: '{1}'.",
                    ProtectedPackageId, bestLicenseFile.Path);
                return true;
            }

            if (bestValidationResult == LicenseValidationResult.ExpiredOutsideGracePeriod)
            {
                return Report(options, NuSealCodes.LicenseExpired,
                    "The license for the NuGet package '{0}' has expired. Please renew your license. License file: '{1}'.",
                    ProtectedPackageId, bestLicenseFile.Path);
            }

            return Report(options, NuSealCodes.LicenseNotValid,
                "The license for the NuGet package '{0}' is not valid. License file: '{1}'.",
                ProtectedPackageId, bestLicenseFile.Path);
        }
        catch (Exception ex)
        {
            // We won't break end users' builds for our own failures.
            // It's a message, not a warning. The end users may treat warnings as errors, and a warning would break their builds.
            Log.LogCodedMessage(NuSealCodes.ValidationFailed,
                "The license validation was skipped. Failed to process the license validation for the NuGet package '{0}'. Error: {1}",
                ProtectedPackageId, ex.Message);
        }

        return true;
    }

    private bool Report(NuSealOptions options, string code, string message, params object[] messageArgs)
    {
        var banner = BannerOnInvalidLicense?.Trim();
        if (!string.IsNullOrEmpty(banner))
        {
            message = $"{message}{{{messageArgs.Length}}}";
            messageArgs = messageArgs.Concat(new object[] { $"{Environment.NewLine}{banner}" }).ToArray();
        }

        if (options.ValidationMode == NuSealValidationMode.Warning)
        {
            Log.LogCodedWarning(code, message, messageArgs);
            return true;
        }

        Log.LogCodedError(code, message, messageArgs);
        return false;
    }

    // The output directory tree is searched first, then the project directory tree.
    // They usually overlap, but the output may be redirected outside of the project tree (e.g. `dotnet build -o <path>`).
    private IEnumerable<LicenseFile> GetLicenseFiles(string productName)
    {
        if (FileUtils.TryGetLicense(TargetAssemblyPath, productName, out var outputTreeLicenseFile))
        {
            yield return outputTreeLicenseFile;
        }

        if (FileUtils.TryGetLicenseFromDirectory(ProjectDirectory, productName, out var projectTreeLicenseFile)
            && !string.Equals(projectTreeLicenseFile.Path, outputTreeLicenseFile?.Path, StringComparison.Ordinal))
        {
            yield return projectTreeLicenseFile;
        }
    }
}
