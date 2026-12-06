using System.Security.Cryptography;

namespace Tests;

public sealed class RsaPublicKeyReaderTests
{
    [Theory]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(3072)]
    [InlineData(4096)]
    public void Read_ReturnsKeyParameters_GivenSubjectPublicKeyInfoPem(int keySize)
    {
        using var rsa = RSA.Create(keySize);
        var expected = rsa.ExportParameters(false);

        var result = RsaPublicKeyReader.Read(rsa.ExportSubjectPublicKeyInfoPem());

        result.Modulus.Should().Equal(expected.Modulus);
        result.Exponent.Should().Equal(expected.Exponent);
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(3072)]
    [InlineData(4096)]
    public void Read_ReturnsKeyParameters_GivenRsaPublicKeyPem(int keySize)
    {
        using var rsa = RSA.Create(keySize);
        var expected = rsa.ExportParameters(false);

        var result = RsaPublicKeyReader.Read(rsa.ExportRSAPublicKeyPem());

        result.Modulus.Should().Equal(expected.Modulus);
        result.Exponent.Should().Equal(expected.Exponent);
    }

    [Fact]
    public void Read_ReturnsKeyParameters_GivenKeyGeneratedByNuSealGenerator()
    {
        var keys = RsaKeyGenerator.GeneratePem();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(keys.PublicKey);
        var expected = rsa.ExportParameters(false);

        var result = RsaPublicKeyReader.Read(keys.PublicKey);

        result.Modulus.Should().Equal(expected.Modulus);
        result.Exponent.Should().Equal(expected.Exponent);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData(" ")]
    [InlineData("")]
    public void Read_ReturnsKeyParameters_RegardlessOfLineSeparator(string separator)
    {
        using var rsa = RSA.Create(2048);
        var expected = rsa.ExportParameters(false);
        var pem = rsa.ExportSubjectPublicKeyInfoPem().Replace("\r", "").Replace("\n", separator);

        var result = RsaPublicKeyReader.Read(pem);

        result.Modulus.Should().Equal(expected.Modulus);
        result.Exponent.Should().Equal(expected.Exponent);
    }

    [Fact]
    public void Read_ReturnsKeyUsableForSignatureVerification()
    {
        using var rsa = RSA.Create(2048);
        var data = "some data"u8.ToArray();
        var signature = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        using var publicRsa = RSA.Create();
        publicRsa.ImportParameters(RsaPublicKeyReader.Read(rsa.ExportSubjectPublicKeyInfoPem()));

        publicRsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).Should().BeTrue();
    }

    [Fact]
    public void Read_Throws_GivenPrivateKey()
    {
        using var rsa = RSA.Create(2048);

        var pkcs8 = () => RsaPublicKeyReader.Read(rsa.ExportPkcs8PrivateKeyPem());
        var pkcs1 = () => RsaPublicKeyReader.Read(rsa.ExportRSAPrivateKeyPem());

        pkcs8.Should().Throw<FormatException>();
        pkcs1.Should().Throw<FormatException>();
    }

    [Fact]
    public void Read_Throws_GivenNonRsaPublicKey()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var action = () => RsaPublicKeyReader.Read(ecdsa.ExportSubjectPublicKeyInfoPem());

        action.Should().Throw<FormatException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a pem")]
    [InlineData("-----BEGIN PUBLIC KEY-----\n-----END PUBLIC KEY-----")]
    [InlineData("-----BEGIN PUBLIC KEY-----\nAAAA\n-----END PUBLIC KEY-----")]
    [InlineData("-----BEGIN PUBLIC KEY-----\nMIIB\n-----END RSA PUBLIC KEY-----")]
    [InlineData("-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----")]
    public void Read_Throws_GivenInvalidContent(string pem)
    {
        var action = () => RsaPublicKeyReader.Read(pem);

        action.Should().Throw<FormatException>();
    }

    [Fact]
    public void Read_Throws_GivenTruncatedOrCorruptedKey()
    {
        using var rsa = RSA.Create(2048);
        var der = rsa.ExportSubjectPublicKeyInfo();

        // Every truncation of the key must be rejected, never read out of bounds.
        for (var length = 0; length < der.Length; length++)
        {
            var pem = ToPem(der.AsSpan(0, length).ToArray());
            var action = () => RsaPublicKeyReader.Read(pem);
            action.Should().Throw<FormatException>($"the key is truncated to {length} bytes");
        }

        // Trailing data is rejected too.
        var withTrailingData = ToPem([.. der, 0x00]);
        var trailingAction = () => RsaPublicKeyReader.Read(withTrailingData);
        trailingAction.Should().Throw<FormatException>();
    }

    [Fact]
    public void IsRsaPublicKey_ReturnsTrue_GivenPublicKey()
    {
        using var rsa = RSA.Create(2048);

        RsaPublicKeyReader.IsRsaPublicKey(rsa.ExportSubjectPublicKeyInfoPem()).Should().BeTrue();
        RsaPublicKeyReader.IsRsaPublicKey(rsa.ExportRSAPublicKeyPem()).Should().BeTrue();
        RsaPublicKeyReader.IsRsaPublicKey($"\r\n  {rsa.ExportSubjectPublicKeyInfoPem()}\r\n").Should().BeTrue();
    }

    [Fact]
    public void IsRsaPublicKey_ReturnsFalse_GivenAnythingElse()
    {
        using var rsa = RSA.Create(2048);
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();

        RsaPublicKeyReader.IsRsaPublicKey(null).Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey("").Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey("not a pem").Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey(rsa.ExportPkcs8PrivateKeyPem()).Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey(rsa.ExportRSAPrivateKeyPem()).Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey(ecdsa.ExportSubjectPublicKeyInfoPem()).Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey($"{publicKey}\n{rsa.ExportPkcs8PrivateKeyPem()}").Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey($"{publicKey}\n{publicKey}").Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey($"Some text\n{publicKey}").Should().BeFalse();
        RsaPublicKeyReader.IsRsaPublicKey($"{publicKey}\n\" /><Injected />").Should().BeFalse();
    }

    private static string ToPem(byte[] der)
        => $"-----BEGIN PUBLIC KEY-----\n{Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks)}\n-----END PUBLIC KEY-----";
}
