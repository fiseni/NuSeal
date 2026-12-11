using System.Text.RegularExpressions;

namespace IntegrationTests;

// The result of a build; the exit code and everything the build has written.
public sealed class BuildResult(string command, int exitCode, string output)
{
    public string Command { get; } = command;
    public int ExitCode { get; } = exitCode;
    public string Output { get; } = output;

    public bool Succeeded => ExitCode == 0;

    // The codes of all errors and warnings, e.g. NUSEAL101, MSB4092. Each code is listed once.
    public string[] Errors => GetCodes("error");
    public string[] Warnings => GetCodes("warning");

    // The codes of NuSeal only. The builds may emit warnings of their own (e.g. for a target framework that is out of support).
    public string[] NuSealErrors => Errors.Where(x => x.StartsWith("NUSEAL", StringComparison.Ordinal)).ToArray();
    public string[] NuSealWarnings => Warnings.Where(x => x.StartsWith("NUSEAL", StringComparison.Ordinal)).ToArray();

    public void ShouldSucceed()
    {
        Assert.True(Succeeded, $"The build was expected to succeed, but it failed.{Environment.NewLine}{this}");
    }

    public void ShouldFail()
    {
        Assert.False(Succeeded, $"The build was expected to fail, but it succeeded.{Environment.NewLine}{this}");
    }

    public void ShouldHaveNuSealErrors(params string[] codes)
    {
        Assert.True(NuSealErrors.SequenceEqual(codes.Order(StringComparer.Ordinal)),
            $"Expected the NuSeal errors [{string.Join(", ", codes)}], but found [{string.Join(", ", NuSealErrors)}].{Environment.NewLine}{this}");
    }

    public void ShouldHaveNuSealWarnings(params string[] codes)
    {
        Assert.True(NuSealWarnings.SequenceEqual(codes.Order(StringComparer.Ordinal)),
            $"Expected the NuSeal warnings [{string.Join(", ", codes)}], but found [{string.Join(", ", NuSealWarnings)}].{Environment.NewLine}{this}");
    }

    public override string ToString()
        => $"Command: {Command}{Environment.NewLine}Exit code: {ExitCode}{Environment.NewLine}Output:{Environment.NewLine}{Output}";

    private string[] GetCodes(string severity)
        => Regex.Matches(Output, $@"\b{severity} ([A-Z]+[0-9]+)\b")
            .Select(x => x.Groups[1].Value)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
}
