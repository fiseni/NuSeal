using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Tests;

public sealed class LicenseValidatorTests
{
    private const string _productName = "TestProduct";
    private readonly RsaKeyPair _keyPair;

    public LicenseValidatorTests()
    {
        _keyPair = GenerateRsaKeyPair();
    }

    [Fact]
    public void ReturnsValid_GivenValidLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var validLicense = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, validLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsValid_GivenValidLicenseWithDifferentProductCase()
    {
        var pemData = new PemData(_productName.ToUpper(), _keyPair.PublicKeyPem);
        var validLicense = GenerateLicense(productName: _productName.ToLower());

        var result = LicenseValidator.Validate(pemData, validLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsValid_GivenExpiredLicenseWithinClockSkew()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var expiredLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddDays(-10),
            expirationDate: DateTimeOffset.UtcNow.AddMinutes(-1));

        var result = LicenseValidator.Validate(pemData, expiredLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsValid_GivenFutureLicenseWithinClockSkew()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var futureLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddMinutes(1),
            expirationDate: DateTimeOffset.UtcNow.AddDays(20));

        var result = LicenseValidator.Validate(pemData, futureLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsInvalid_GivenFutureLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var futureLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddDays(10),
            expirationDate: DateTimeOffset.UtcNow.AddDays(20));

        var result = LicenseValidator.Validate(pemData, futureLicense);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsExpiredOutsideGracePeriod_GivenExpiredLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var expiredLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddDays(-10),
            expirationDate: DateTimeOffset.UtcNow.AddDays(-1));

        var result = LicenseValidator.Validate(pemData, expiredLicense);

        result.Should().Be(LicenseValidationResult.ExpiredOutsideGracePeriod);
    }

    [Fact]
    public void ReturnsExpiredOutsideGracePeriod_GivenExpiredLicenseOutsideGracePeriod()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var expiredLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddDays(-20),
            expirationDate: DateTimeOffset.UtcNow.AddDays(-10),
            gracePeriodDays: 7);

        var result = LicenseValidator.Validate(pemData, expiredLicense);

        result.Should().Be(LicenseValidationResult.ExpiredOutsideGracePeriod);
    }

    [Fact]
    public void ReturnsExpiredWithinGracePeriod_GivenExpiredLicenseWithinGracePeriod()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var expiredLicense = GenerateLicense(
            startDate: DateTimeOffset.UtcNow.AddDays(-10),
            expirationDate: DateTimeOffset.UtcNow.AddDays(-2),
            gracePeriodDays: 7);

        var result = LicenseValidator.Validate(pemData, expiredLicense);

        result.Should().Be(LicenseValidationResult.ExpiredWithinGracePeriod);
    }

    [Fact]
    public void ReturnsInvalid_GivenNoStartDate()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var license = GenerateLicense(
            includeStartDate: false);

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenNoEndDate()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var license = GenerateLicense(
            includeEndDate: false);

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenLicenseWithDifferentProductName()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var licenseWithDifferentProduct = GenerateLicense(productName: "DifferentProduct");

        var result = LicenseValidator.Validate(pemData, licenseWithDifferentProduct);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenLicenseWithMissingProductClaim()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var licenseWithoutProductClaim = GenerateLicense(includeProductName: false);

        var result = LicenseValidator.Validate(pemData, licenseWithoutProductClaim);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenInvalidPem()
    {
        var invalidPublicKeyPem = "invalid-public-key-pem";
        var pemData = new PemData(_productName, invalidPublicKeyPem);
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenMissingAlgHeader()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var license = GenerateJwtWithoutAlg();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenInvalidLicenseFormat()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var invalidLicense = "not-a-valid-jwt-token";

        var result = LicenseValidator.Validate(pemData, invalidLicense);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenLicenseSignedWithDifferentKey()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var differentKeyPair = GenerateRsaKeyPair();
        var licenseSignedWithDifferentKey = GenerateLicense(differentKeyPair.PrivateKeyPem);

        var result = LicenseValidator.Validate(pemData, licenseSignedWithDifferentKey);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenTamperedPayload()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var parts = GenerateValidLicense().Split('.');
        var otherPayload = GenerateLicense(GenerateRsaKeyPair().PrivateKeyPem).Split('.')[1];
        var tamperedLicense = $"{parts[0]}.{otherPayload}.{parts[2]}";

        var result = LicenseValidator.Validate(pemData, tamperedLicense);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenTamperedSignature()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);
        var parts = GenerateValidLicense().Split('.');
        var signature = parts[2].ToCharArray();
        signature[10] = signature[10] == 'A' ? 'B' : 'A';
        var tamperedLicense = $"{parts[0]}.{parts[1]}.{new string(signature)}";

        var result = LicenseValidator.Validate(pemData, tamperedLicense);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsValid_GivenPublicKeyInPkcs1Format()
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(_keyPair.PrivateKeyPem);
        var pemData = new PemData(_productName, rsa.ExportRSAPublicKeyPem());
        var validLicense = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, validLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsValid_GivenPublicKeyWithSpacesInsteadOfNewLines()
    {
        // That's how the task receives it. The PEM is kept in an XML attribute, where new lines end up as spaces.
        var publicKeyPem = _keyPair.PublicKeyPem.Replace("\r", "").Replace("\n", " ");
        var pemData = new PemData(_productName, publicKeyPem);
        var validLicense = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, validLicense);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Fact]
    public void ReturnsInvalid_GivenPrivateKeyAsPublicKey()
    {
        var pemData = new PemData(_productName, _keyPair.PrivateKeyPem);
        var validLicense = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, validLicense);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenNullPublicKey()
    {
        var pemData = new PemData(_productName, null!);
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenEmptyPublicKey()
    {
        var pemData = new PemData(_productName, "");
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenWhitespacePublicKey()
    {
        var pemData = new PemData(_productName, "   ");
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenNullProductName()
    {
        var pemData = new PemData(null!, _keyPair.PublicKeyPem);
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenEmptyProductName()
    {
        var pemData = new PemData("", _keyPair.PublicKeyPem);
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenWhitespaceProductName()
    {
        var pemData = new PemData("   ", _keyPair.PublicKeyPem);
        var license = GenerateValidLicense();

        var result = LicenseValidator.Validate(pemData, license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenNullLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);

        var result = LicenseValidator.Validate(pemData, null!);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenEmptyLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);

        var result = LicenseValidator.Validate(pemData, "");

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Fact]
    public void ReturnsInvalid_GivenWhitespaceLicense()
    {
        var pemData = new PemData(_productName, _keyPair.PublicKeyPem);

        var result = LicenseValidator.Validate(pemData, "   ");

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    // The licenses may be created with other tools too, and they may contain claims we don't know about.
    [Fact]
    public void ReturnsValid_GivenLicenseWithAdditionalClaims()
    {
        var now = DateTimeOffset.UtcNow;
        var license = SignLicense($$"""
            {
              "aud": ["First", "Second"],
              "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": "admin",
              "features": { "product": "Nested", "exp": 1, "list": [1, 2, { "nbf": 99999999999 }] },
              "note": "naïve 😀 <tag> & \"quotes\"",
              "seats": 2.5,
              "trial": false,
              "edition": null,
              "product": "{{_productName}}",
              "nbf": {{now.AddDays(-1).ToUnixTimeSeconds()}},
              "exp": {{now.AddDays(1).ToUnixTimeSeconds()}}
            }
            """);

        var result = LicenseValidator.Validate(new PemData(_productName, _keyPair.PublicKeyPem), license);

        result.Should().Be(LicenseValidationResult.Valid);
    }

    [Theory]
    [InlineData("RS256", nameof(LicenseValidationResult.Valid))]
    [InlineData("rs256", nameof(LicenseValidationResult.Valid))]
    [InlineData("RS384", nameof(LicenseValidationResult.Invalid))]
    [InlineData("HS256", nameof(LicenseValidationResult.Invalid))]
    [InlineData("none", nameof(LicenseValidationResult.Invalid))]
    [InlineData("", nameof(LicenseValidationResult.Invalid))]
    public void ReturnsExpectedResult_GivenAlgHeader(string alg, string expected)
    {
        var license = SignLicense(ValidPayload(), header: $$"""{"alg":"{{alg}}","typ":"JWT"}""");

        var result = LicenseValidator.Validate(new PemData(_productName, _keyPair.PublicKeyPem), license);

        result.ToString().Should().Be(expected);
    }

    [Theory]
    [InlineData("""{"alg":null}""")]
    [InlineData("""{"alg":256}""")]
    [InlineData("""{"alg":["RS256"]}""")]
    [InlineData("""{"header":{"alg":"RS256"}}""")]
    [InlineData("""["RS256"]""")]
    [InlineData("\"RS256\"")]
    [InlineData("not json")]
    public void ReturnsInvalid_GivenMalformedHeader(string header)
    {
        var license = SignLicense(ValidPayload(), header);

        var result = LicenseValidator.Validate(new PemData(_productName, _keyPair.PublicKeyPem), license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    // The payloads are properly signed here. We're testing that unexpected content results in an invalid license, not in an exception.
    [Theory]
    [InlineData("""{"product":null,"nbf":{nbf},"exp":{exp}}""")]
    [InlineData("""{"product":5,"nbf":{nbf},"exp":{exp}}""")]
    [InlineData("""{"product":["TestProduct"],"nbf":{nbf},"exp":{exp}}""")]
    [InlineData("""{"claims":{"product":"TestProduct"},"nbf":{nbf},"exp":{exp}}""")]
    [InlineData("""{"product":"TestProduct","nbf":"{nbf}","exp":{exp}}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf},"exp":"{exp}"}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf}.5,"exp":{exp}}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf},"exp":{exp}.0}""")]
    [InlineData("""{"product":"TestProduct","nbf":null,"exp":{exp}}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf},"exp":null}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf},"exp":99999999999999999999}""")]
    [InlineData("""{"product":"TestProduct","nbf":{nbf},"exp":9223372036854775807}""")]
    [InlineData("""["product","TestProduct"]""")]
    [InlineData("\"TestProduct\"")]
    [InlineData("not json")]
    [InlineData("")]
    public void ReturnsInvalid_GivenSignedLicenseWithMalformedPayload(string payload)
    {
        var now = DateTimeOffset.UtcNow;
        var license = SignLicense(payload
            .Replace("{nbf}", now.AddDays(-1).ToUnixTimeSeconds().ToString())
            .Replace("{exp}", now.AddDays(1).ToUnixTimeSeconds().ToString()));

        var result = LicenseValidator.Validate(new PemData(_productName, _keyPair.PublicKeyPem), license);

        result.Should().Be(LicenseValidationResult.Invalid);
    }

    [Theory]
    [InlineData("10", nameof(LicenseValidationResult.ExpiredWithinGracePeriod))]
    [InlineData("2", nameof(LicenseValidationResult.ExpiredOutsideGracePeriod))]
    [InlineData("0", nameof(LicenseValidationResult.ExpiredOutsideGracePeriod))]
    [InlineData("-10", nameof(LicenseValidationResult.ExpiredOutsideGracePeriod))]
    [InlineData("\"10\"", nameof(LicenseValidationResult.Invalid))]
    [InlineData("10.5", nameof(LicenseValidationResult.Invalid))]
    [InlineData("null", nameof(LicenseValidationResult.Invalid))]
    [InlineData("99999999999", nameof(LicenseValidationResult.Invalid))]
    public void ReturnsExpectedResult_GivenExpiredLicenseWithGracePeriodClaim(string gracePeriodDays, string expected)
    {
        var now = DateTimeOffset.UtcNow;
        var license = SignLicense($$"""
            {
              "product": "{{_productName}}",
              "nbf": {{now.AddDays(-30).ToUnixTimeSeconds()}},
              "exp": {{now.AddDays(-5).ToUnixTimeSeconds()}},
              "grace_period_days": {{gracePeriodDays}}
            }
            """);

        var result = LicenseValidator.Validate(new PemData(_productName, _keyPair.PublicKeyPem), license);

        result.ToString().Should().Be(expected);
    }

    private string ValidPayload()
    {
        var now = DateTimeOffset.UtcNow;
        return $$"""{"product":"{{_productName}}","nbf":{{now.AddDays(-1).ToUnixTimeSeconds()}},"exp":{{now.AddDays(1).ToUnixTimeSeconds()}}}""";
    }

    // Creates a properly signed license with arbitrary content.
    private string SignLicense(string payload, string header = """{"alg":"RS256","typ":"JWT"}""")
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(_keyPair.PrivateKeyPem.AsSpan());

        var data = $"{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(header))}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload))}";
        var signature = rsa.SignData(Encoding.UTF8.GetBytes(data), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        return $"{data}.{Base64UrlEncoder.Encode(signature)}";
    }

    private string GenerateValidLicense() => GenerateLicense();

    private string GenerateLicense(
        string? privateKeyPem = null,
        string? productName = null,
        DateTimeOffset? startDate = null,
        DateTimeOffset? expirationDate = null,
        int? gracePeriodDays = null,
        bool includeProductName = true,
        bool includeStartDate = true,
        bool includeEndDate = true)
    {
        using var rsa = RSA.Create();

        privateKeyPem ??= _keyPair.PrivateKeyPem;
        rsa.ImportFromPem(privateKeyPem.AsSpan());

        var handler = new JsonWebTokenHandler();

        var credentials = new SigningCredentials(
            new RsaSecurityKey(rsa),
            SecurityAlgorithms.RsaSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
        };

        if (includeProductName is true)
        {
            claims.Add(new("product", productName ?? _productName));
        }

        if (gracePeriodDays.HasValue)
        {
            claims.Add(new("grace_period_days", gracePeriodDays.Value.ToString(), ClaimValueTypes.Integer32));
        }

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = credentials,
        };

        if (includeStartDate)
        {
            tokenDescriptor.NotBefore = startDate?.UtcDateTime ?? DateTimeOffset.UtcNow.UtcDateTime;
        }
        else
        {
            handler.SetDefaultTimesOnTokenCreation = false;
        }

        if (includeEndDate)
        {
            tokenDescriptor.Expires = expirationDate?.UtcDateTime ?? DateTimeOffset.UtcNow.AddYears(1).UtcDateTime;
        }
        else
        {
            handler.SetDefaultTimesOnTokenCreation = false;
        }

        var token = handler.CreateToken(tokenDescriptor);

        return token;
    }

    public static string GenerateJwtWithoutAlg()
    {
        var header = new Dictionary<string, object> { { "typ", "JWT" } }; // no "alg"
        var payload = new Dictionary<string, object>
        {
            { "sub", "test-sub" },
            { "iat", DateTimeOffset.UtcNow.ToUnixTimeSeconds() },
            { "exp", DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds() }
        };

        string headerJson = JsonSerializer.Serialize(header);
        string payloadJson = JsonSerializer.Serialize(payload);

        string headerPart = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
        string payloadPart = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        var signaturePart = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

        return $"{headerPart}.{payloadPart}.{signaturePart}";

        static string Base64UrlEncode(byte[] bytes)
        {
            string s = Convert.ToBase64String(bytes);
            s = s.TrimEnd('=');
            s = s.Replace('+', '-').Replace('/', '_');
            return s;
        }
    }

    private static RsaKeyPair GenerateRsaKeyPair()
    {
        using var rsa = RSA.Create(2048);
        var privateKey = rsa.ExportPkcs8PrivateKeyPem();
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        return new RsaKeyPair(privateKey, publicKey);
    }

    private record RsaKeyPair(string PrivateKeyPem, string PublicKeyPem);
}
