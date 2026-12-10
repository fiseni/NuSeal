using System;
using System.Diagnostics.CodeAnalysis;

namespace NuSeal;

internal class EnvironmentUtils
{
    internal static bool TryGetLicense(string variableName, [NotNullWhen(true)] out LicenseSource? license)
    {
        license = null;

        if (string.IsNullOrWhiteSpace(variableName))
            return false;

        string? value;
        try
        {
            value = Environment.GetEnvironmentVariable(variableName)?.Trim();
        }
        catch
        {
            value = null;
        }

        // A variable that is defined but empty is the same as no variable (e.g. a secret that is not available to the workflow).
        if (string.IsNullOrEmpty(value))
            return false;

        license = LicenseSource.FromEnvironmentVariable(variableName, value!);
        return true;
    }
}
