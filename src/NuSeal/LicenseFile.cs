namespace NuSeal;

internal class LicenseFile
{
    public LicenseFile(string path, string content)
    {
        Path = path;
        Content = content;
    }

    public string Path { get; }
    public string Content { get; }
}
