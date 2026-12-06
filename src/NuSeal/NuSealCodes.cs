namespace NuSeal;

// The codes of the errors and warnings that NuSeal emits.
// Every error and warning has a code, so the users can identify and filter them (e.g. NoWarn, WarningsAsErrors).
//
// NUSEAL0xx: For package authors. Emitted while the assets are generated (build and pack of the protected package).
// NUSEAL1xx: For end users. Emitted while the license is validated.
//
// Never change or reuse a code. The users may refer to them in their projects, and they are documented in the README.
internal static class NuSealCodes
{
    // The NuSeal package reference is not marked with PrivateAssets="all".
    // This one is emitted from build/NuSeal.targets, which is a static file (guarded by tests).
    public const string PrivateAssetsNotSet = "NUSEAL001";

    public const string OutputPathNotSet = "NUSEAL002";
    public const string PackageIdNotSet = "NUSEAL003";
    public const string PemNotDefined = "NUSEAL004";
    public const string PemFileNotFound = "NUSEAL005";
    public const string PemProductNameNotSet = "NUSEAL006";
    public const string PemNotPublicKey = "NUSEAL007";
    public const string AssetsGenerationFailed = "NUSEAL008";

    // The following four are errors or warnings, depending on the validation mode defined by the author.
    // The exception is LicenseExpiredWithinGracePeriod, which is always a warning.
    public const string LicenseNotFound = "NUSEAL101";
    public const string LicenseNotValid = "NUSEAL102";
    public const string LicenseExpired = "NUSEAL103";
    public const string LicenseExpiredWithinGracePeriod = "NUSEAL104";

    // The validation didn't run. These are always warnings, we don't break the end users' builds for our own failures.
    public const string ValidationFailed = "NUSEAL105";
    public const string ValidationArgumentsNotValid = "NUSEAL106";
}
