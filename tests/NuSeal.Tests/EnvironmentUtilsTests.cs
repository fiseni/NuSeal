namespace Tests;

public sealed class EnvironmentUtilsTests : IDisposable
{
    // The environment variables are shared by all tests in the process, and the tests run in parallel.
    // So, each test has a variable of its own.
    private readonly string _variableName = $"NuSealTests_{Guid.NewGuid():N}License";

    [Fact]
    public void ReturnsTrue_GivenVariableWithLicense()
    {
        Environment.SetEnvironmentVariable(_variableName, "license-content");

        var result = EnvironmentUtils.TryGetLicense(_variableName, out var license);

        result.Should().BeTrue();
        license!.Content.Should().Be("license-content");
        license.Location.Should().Be(_variableName);
        license.Description.Should().Be($"Environment variable: '{_variableName}'");
    }

    [Fact]
    public void ReturnsTrimmedContent_GivenVariableSurroundedByWhitespace()
    {
        Environment.SetEnvironmentVariable(_variableName, "  license-content \r\n");

        var result = EnvironmentUtils.TryGetLicense(_variableName, out var license);

        result.Should().BeTrue();
        license!.Content.Should().Be("license-content");
    }

    [Fact]
    public void ReturnsFalse_GivenVariableThatIsNotDefined()
    {
        var result = EnvironmentUtils.TryGetLicense(_variableName, out var license);

        result.Should().BeFalse();
        license.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    public void ReturnsFalse_GivenVariableWithoutContent(string value)
    {
        Environment.SetEnvironmentVariable(_variableName, value);

        var result = EnvironmentUtils.TryGetLicense(_variableName, out var license);

        result.Should().BeFalse();
        license.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ReturnsFalse_GivenNoVariableName(string? variableName)
    {
        var result = EnvironmentUtils.TryGetLicense(variableName!, out var license);

        result.Should().BeFalse();
        license.Should().BeNull();
    }

    // The name is not valid as the name of an environment variable.
    [Theory]
    [InlineData("Name=Value")]
    [InlineData("Name\0")]
    public void ReturnsFalse_GivenVariableNameThatIsNotValid(string variableName)
    {
        var result = EnvironmentUtils.TryGetLicense(variableName, out var license);

        result.Should().BeFalse();
        license.Should().BeNull();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(_variableName, null);
    }
}
