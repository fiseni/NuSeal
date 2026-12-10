namespace Tests;

public class PemDataTests
{
    [Theory]
    [InlineData("Product", "ProductLicense")]
    [InlineData("Acme.Toolkit", "Acme_ToolkitLicense")]
    [InlineData("Acme Toolkit+Pro", "Acme_Toolkit_ProLicense")]
    [InlineData("Acme-Toolkit_2", "Acme-Toolkit_2License")]
    [InlineData("3DToolkit", "_3DToolkitLicense")]
    [InlineData("-Toolkit", "_-ToolkitLicense")]
    public void GetLicenseVariableName_ReturnsValidMSBuildPropertyName(string productName, string expected)
    {
        var result = PemData.GetLicenseVariableName(productName);

        result.Should().Be(expected);
    }

    [Fact]
    public void LicenseVariableName_IsTheLicenseVariableNameOfTheProduct()
    {
        var pem = new PemData("Acme.Toolkit", "public-key");

        pem.LicenseVariableName.Should().Be("Acme_ToolkitLicense");
    }
}
