using System.Text;

namespace Tests;

public sealed class JsonObjectTests
{
    [Fact]
    public void Parse_ReturnsObject_GivenJsonObject()
    {
        var json = Parse("""{"alg":"RS256","typ":"JWT","exp":1767225600}""");

        json.GetString("alg").Should().Be("RS256");
        json.GetString("typ").Should().Be("JWT");
        json.GetInt64("exp").Should().Be(1767225600);
    }

    [Fact]
    public void Parse_ReturnsObject_GivenEmptyObject()
    {
        var json = Parse("{}");

        json.GetString("alg").Should().BeNull();
        json.GetInt64("exp").Should().BeNull();
    }

    [Fact]
    public void Parse_ReturnsObject_GivenWhitespaceAroundTokens()
    {
        var json = Parse(" \r\n{ \"product\" :\t\"Product\" ,\n \"exp\" : 12 }\n ");

        json.GetString("product").Should().Be("Product");
        json.GetInt64("exp").Should().Be(12);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("[1,2]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("{'product':'Product'}")]
    [InlineData("{product:\"Product\"}")]
    [InlineData("""{"product":"Product"} garbage""")]
    [InlineData("""{"product":Product}""")]
    [InlineData("""{"exp":+1}""")]
    public void Parse_Throws_GivenContentThatIsNotJsonObject(string content)
    {
        var action = () => Parse(content);

        action.Should().Throw<Exception>();
    }

    [Fact]
    public void Parse_Throws_GivenInvalidUtf8()
    {
        byte[] content = [.. Encoding.UTF8.GetBytes("{\"product\":\""), 0xFF, 0xFE, .. Encoding.UTF8.GetBytes("\"}")];

        var action = () => JsonObject.Parse(content);

        action.Should().Throw<Exception>();
    }

    [Fact]
    public void Parse_ReturnsLastValue_GivenDuplicateProperties()
    {
        var json = Parse("""{"exp":1,"product":"A","exp":2,"product":"B"}""");

        json.GetInt64("exp").Should().Be(2);
        json.GetString("product").Should().Be("B");
    }

    [Fact]
    public void Parse_ReadsOnlyTopLevelProperties()
    {
        var json = Parse("""
            {
              "nested": { "product": "Nested", "exp": 1, "deeper": { "product": "Deeper" } },
              "list": [ { "product": "Listed" }, "product", 5 ],
              "product": "Product",
              "exp": 2
            }
            """);

        json.GetString("product").Should().Be("Product");
        json.GetInt64("exp").Should().Be(2);
    }

    // JWT claims are often named as URIs (e.g. the role claim).
    // The reader exposes JSON as XML, and such names are not valid XML names. They must not break the parsing.
    [Theory]
    [InlineData("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")]
    [InlineData("with space")]
    [InlineData("1startsWithDigit")]
    [InlineData("a:b")]
    [InlineData("<tag>")]
    [InlineData("")]
    [InlineData("item")]
    [InlineData("type")]
    [InlineData("root")]
    [InlineData("naïve😀")]
    public void Parse_ReturnsObject_GivenPropertyNamesThatAreNotSimpleIdentifiers(string name)
    {
        var json = Parse($$"""{"before":"x",{{ToJsonString(name)}}:"value","product":"Product","exp":5}""");

        json.GetString(name).Should().Be("value");
        json.GetString("before").Should().Be("x");
        json.GetString("product").Should().Be("Product");
        json.GetInt64("exp").Should().Be(5);
    }

    // The reader treats "__type" in a special way (it's a type hint for the data contract serializers).
    // We don't care about its value, but it must not affect the other properties.
    [Theory]
    [InlineData("""{"__type":"Some:#Type","product":"Product","exp":5}""")]
    [InlineData("""{"product":"Product","__type":"Some:#Type","exp":5}""")]
    [InlineData("""{"product":"Product","exp":5,"__type":7}""")]
    public void Parse_ReturnsObject_GivenTypeHintProperty(string content)
    {
        var json = Parse(content);

        json.GetString("product").Should().Be("Product");
        json.GetInt64("exp").Should().Be(5);
    }

    [Theory]
    [InlineData("Product")]
    [InlineData("")]
    [InlineData(" leading and trailing ")]
    [InlineData("quote \" backslash \\ slash / tab \t new line \n")]
    [InlineData("<Product attr=\"1\"> & </Product>")]
    [InlineData("naïve 😀 日本語")]
    public void GetString_ReturnsValue(string value)
    {
        var json = Parse($$"""{"product":{{ToJsonString(value)}}}""");

        json.GetString("product").Should().Be(value);
    }

    [Fact]
    public void GetString_ReturnsValue_GivenEscapedCharacters()
    {
        var json = Parse("""{"product":"Aé😀\/"}""");

        json.GetString("product").Should().Be("Aé😀/");
    }

    [Fact]
    public void GetString_ReturnsValue_GivenVeryLongValue()
    {
        var value = new string('x', 200_000);

        var json = Parse($$"""{"product":"{{value}}"}""");

        json.GetString("product").Should().Be(value);
    }

    [Fact]
    public void GetString_ReturnsNull_GivenMissingProperty()
    {
        var json = Parse("""{"Product":"wrong case","product2":"wrong name"}""");

        json.GetString("product").Should().BeNull();
    }

    [Fact]
    public void GetString_ReturnsNull_GivenNullValue()
    {
        var json = Parse("""{"product":null}""");

        json.GetString("product").Should().BeNull();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("""{"a":"b"}""")]
    [InlineData("""["a"]""")]
    public void GetString_Throws_GivenValueThatIsNotString(string value)
    {
        var json = Parse($$"""{"product":{{value}}}""");

        var action = () => json.GetString("product");

        action.Should().Throw<FormatException>();
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1767225600", 1767225600)]
    [InlineData("-5", -5)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void GetInt64_ReturnsValue(string value, long expected)
    {
        var json = Parse($$"""{"exp":{{value}}}""");

        json.GetInt64("exp").Should().Be(expected);
    }

    [Fact]
    public void GetInt64_ReturnsNull_GivenMissingProperty()
    {
        var json = Parse("""{"Exp":1}""");

        json.GetInt64("exp").Should().BeNull();
    }

    [Theory]
    [InlineData("\"1767225600\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1.0")]
    [InlineData("1.5")]
    [InlineData("1e3")]
    [InlineData("9223372036854775808")]
    [InlineData("[1]")]
    [InlineData("""{"a":1}""")]
    public void GetInt64_Throws_GivenValueThatIsNotInteger(string value)
    {
        var json = Parse($$"""{"exp":{{value}}}""");

        var action = () => json.GetInt64("exp");

        action.Should().Throw<Exception>();
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("30", 30)]
    [InlineData("-1", -1)]
    [InlineData("2147483647", int.MaxValue)]
    public void GetInt32_ReturnsValue(string value, int expected)
    {
        var json = Parse($$"""{"grace_period_days":{{value}}}""");

        json.GetInt32("grace_period_days").Should().Be(expected);
    }

    [Fact]
    public void GetInt32_ReturnsNull_GivenMissingProperty()
    {
        var json = Parse("""{"exp":1}""");

        json.GetInt32("grace_period_days").Should().BeNull();
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("\"30\"")]
    [InlineData("30.5")]
    [InlineData("null")]
    public void GetInt32_Throws_GivenValueThatIsNotInt32(string value)
    {
        var json = Parse($$"""{"grace_period_days":{{value}}}""");

        var action = () => json.GetInt32("grace_period_days");

        action.Should().Throw<Exception>();
    }

    private static JsonObject Parse(string content)
        => JsonObject.Parse(Encoding.UTF8.GetBytes(content));

    private static string ToJsonString(string value)
        => System.Text.Json.JsonSerializer.Serialize(value);
}
