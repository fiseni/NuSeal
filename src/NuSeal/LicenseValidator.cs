using System;
using System.Security.Cryptography;
using System.Text;

namespace NuSeal;

// I was using Microsoft.IdentityModel.JsonWebTokens to parse tokens.
// But, that package has ungodly amount of dependencies.
// We have to pack all dlls in the tasks folder, so having that dependency is not acceptable.
// We'll parse and validate the token manually.
// For the same reason we don't use System.Text.Json either (see JsonObject).
internal class LicenseValidator
{
    internal static LicenseValidationResult Validate(PemData pem, string license)
    {
        if (string.IsNullOrWhiteSpace(pem.PublicKeyPem)
            || string.IsNullOrWhiteSpace(pem.ProductName)
            || string.IsNullOrWhiteSpace(license))
        {
            return LicenseValidationResult.Invalid;
        }

        try
        {
            var parts = license.Split('.');
            if (parts.Length != 3)
                return LicenseValidationResult.Invalid;

            if (VerifyHeader(parts) is false)
                return LicenseValidationResult.Invalid;

            if (VerifySignature(pem, parts) is false)
                return LicenseValidationResult.Invalid;

            var payload = JsonObject.Parse(Base64UrlDecode(parts[1]));

            if (VerifyProductName(payload, pem.ProductName) is false)
                return LicenseValidationResult.Invalid;

            return VerifyLifetime(payload);
        }
        catch
        {
            return LicenseValidationResult.Invalid;
        }
    }

    private static bool VerifyHeader(string[] parts)
    {
        var header = JsonObject.Parse(Base64UrlDecode(parts[0]));

        return string.Equals(header.GetString("alg"), "RS256", StringComparison.OrdinalIgnoreCase);
    }

    // RS256 is RSASSA-PKCS1-v1_5 using SHA-256.
    // Note: RSA ImportFromPem is available in .NET 5.0 and later. We read the PEM manually for netstandard2.0.
    private static bool VerifySignature(PemData pem, string[] parts)
    {
        var signatureBytes = Base64UrlDecode(parts[2]);
        var data = Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}");

        using var rsa = RSA.Create();
        rsa.ImportParameters(RsaPublicKeyReader.Read(pem.PublicKeyPem));

        return rsa.VerifyData(data, signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private static bool VerifyProductName(JsonObject payload, string productName)
    {
        return string.Equals(payload.GetString("product"), productName, StringComparison.OrdinalIgnoreCase);
    }

    private static LicenseValidationResult VerifyLifetime(JsonObject payload)
    {
        var clockSkewInMinutes = 5;
        var now = DateTimeOffset.UtcNow;

        if (payload.GetInt64("nbf") is not long nbf
            || payload.GetInt64("exp") is not long exp)
        {
            return LicenseValidationResult.Invalid;
        }

        var nbfUtc = DateTimeOffset.FromUnixTimeSeconds(nbf).UtcDateTime.AddMinutes(-1 * clockSkewInMinutes);
        if (now < nbfUtc)
        {
            return LicenseValidationResult.Invalid;
        }

        var expUtc = DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime.AddMinutes(clockSkewInMinutes);
        if (now > expUtc)
        {
            if (payload.GetInt32("grace_period_days") is int gracePeriodDays)
            {
                if (gracePeriodDays > 0 && now <= expUtc.AddDays(gracePeriodDays))
                    return LicenseValidationResult.ExpiredWithinGracePeriod;
            }

            return LicenseValidationResult.ExpiredOutsideGracePeriod;
        }

        return LicenseValidationResult.Valid;
    }

    private static byte[] Base64UrlDecode(string input)
    {
        string padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
