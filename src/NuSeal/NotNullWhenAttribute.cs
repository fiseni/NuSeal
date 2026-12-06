namespace System.Diagnostics.CodeAnalysis;

// The attribute is not available in .NET Standard 2.0. The compiler recognizes it by name.
[AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
internal sealed class NotNullWhenAttribute : Attribute
{
    public NotNullWhenAttribute(bool returnValue)
    {
        ReturnValue = returnValue;
    }

    public bool ReturnValue { get; }
}
