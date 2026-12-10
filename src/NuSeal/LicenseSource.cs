namespace NuSeal;

// A license found on the end user's machine; the content of a license file, or the value of an environment variable.
internal class LicenseSource
{
    private LicenseSource(string location, string content, string description)
    {
        Location = location;
        Content = content;
        Description = description;
    }

    // The path of the license file, or the name of the environment variable.
    public string Location { get; }

    public string Content { get; }

    // Tells where the license is read from. It's part of the messages reported to the end users.
    public string Description { get; }

    public static LicenseSource FromFile(string path, string content)
        => new(path, content, $"License file: '{path}'");

    public static LicenseSource FromEnvironmentVariable(string name, string content)
        => new(name, content, $"Environment variable: '{name}'");
}
