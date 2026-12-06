using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Xml;

namespace NuSeal;

// Reads the top-level properties of a JSON object. That's all we need to read the claims of a license.
//
// We don't use System.Text.Json (or any other library) on purpose.
// Our assembly is packed in the protected packages without any dependencies, and anything it references must be provided
// by MSBuild on the end user's machine, in a version we don't control. If that version is older than the one we compile against
// (older SDKs and Visual Studio versions), the task fails to load and the license validation is skipped.
// The reader used here is part of .NET Standard 2.0 itself, so it's available in all MSBuild hosts (.NET Framework and .NET).
//
// The reader exposes the JSON as XML. A property is an element named after the property, with the JSON type in the "type" attribute.
// If the name of the property is not a valid XML name, the element is named "a:item" and the name is in the "item" attribute.
//
// Note: The reader is more lenient than System.Text.Json (e.g. it accepts a trailing comma).
// That's not a concern for us. The payload of a license is read only after its signature is verified,
// and the header is read only to refuse the licenses that are not signed with the algorithm we support.
internal sealed class JsonObject
{
    private const string StringType = "string";
    private const string NumberType = "number";
    private const string BooleanType = "boolean";
    private const string NullType = "null";
    private const string ObjectType = "object";
    private const string ItemName = "item";

    private readonly Dictionary<string, Property> _properties;

    private JsonObject(Dictionary<string, Property> properties)
    {
        _properties = properties;
    }

    // Throws if the content is not a JSON object.
    public static JsonObject Parse(byte[] utf8Json)
    {
        var properties = new Dictionary<string, Property>(StringComparer.Ordinal);

        using var reader = JsonReaderWriterFactory.CreateJsonReader(utf8Json, XmlDictionaryReaderQuotas.Max);

        if (reader.MoveToContent() != XmlNodeType.Element || reader.GetAttribute("type") != ObjectType)
            throw new FormatException("The content is not a JSON object.");

        reader.ReadStartElement();

        while (reader.MoveToContent() == XmlNodeType.Element)
        {
            var name = reader.LocalName == ItemName && reader.NamespaceURI == ItemName
                ? reader.GetAttribute(ItemName)
                : reader.LocalName;
            var type = reader.GetAttribute("type");

            string? value = null;
            if (type is StringType or NumberType or BooleanType or NullType)
            {
                value = reader.ReadElementContentAsString();
            }
            else
            {
                // Objects and arrays. We don't need them.
                reader.Skip();
            }

            // If a property is defined more than once, the last one wins.
            if (name is not null && type is not null)
            {
                properties[name] = new Property(type, value);
            }
        }

        reader.ReadEndElement();

        if (reader.MoveToContent() != XmlNodeType.None)
            throw new FormatException("Unexpected content after the JSON object.");

        return new JsonObject(properties);
    }

    // Returns null if the property doesn't exist, or if its value is null.
    // Throws if the value is not a string.
    public string? GetString(string name)
    {
        if (!_properties.TryGetValue(name, out var property) || property.Type == NullType)
            return null;

        if (property.Type != StringType)
            throw new FormatException($"The value of '{name}' is not a string.");

        return property.Value;
    }

    // Returns null if the property doesn't exist.
    // Throws if the value is not an integer number (e.g. 1.0 and 1e3 are refused), or if it's out of range.
    public long? GetInt64(string name)
    {
        if (!_properties.TryGetValue(name, out var property))
            return null;

        if (property.Type != NumberType)
            throw new FormatException($"The value of '{name}' is not a number.");

        return long.Parse(property.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    // Returns null if the property doesn't exist.
    // Throws if the value is not an integer number, or if it's out of range.
    public int? GetInt32(string name)
    {
        var value = GetInt64(name);
        return value is null ? null : checked((int)value.Value);
    }

    private readonly struct Property
    {
        public Property(string type, string? value)
        {
            Type = type;
            Value = value;
        }

        public string Type { get; }
        public string? Value { get; }
    }
}
