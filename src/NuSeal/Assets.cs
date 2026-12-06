using System;
using System.IO;
using System.Linq;

namespace NuSeal;

internal class Assets
{
    /*
     The validation task is loaded from the assembly packed in the protected package itself (see PackageAssembly).
    
     The assets of all protected packages are imported into the same project of the end user.
     Everything we define here (properties, items, the task, the target) is named with the token of the package,
     so the assets of different packages never collide. The package ID is not suitable for that;
     it's not a valid MSBuild name, and once the dots are removed the IDs like "A.BC" and "AB.C" are the same.
    */
    public static string GenerateProps(ConsumerParameters parameters)
    {
        var pemItems = string.Join(Environment.NewLine, parameters.Pems.Select(x =>
        {
            var item = $"""
            <Pem_{parameters.PackageToken} Include="
            {x.PublicKeyPem}
            " ProductName="{x.ProductName}" />
            """;
            return item;
        }));

        var bannerProperty = $"""
                <NuSealBanner_{parameters.PackageToken}>
            {parameters.BannerOnInvalidLicense}
                </NuSealBanner_{parameters.PackageToken}>
            """;

        var output = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <PropertyGroup>
                <NuSealAssembly_{parameters.PackageToken}>$([MSBuild]::NormalizePath('$(MSBuildThisFileDirectory)', '..', '{NuSealMetadata.PackageToolsFolder}', '{parameters.PackageAssemblyName}.dll'))</NuSealAssembly_{parameters.PackageToken}>
            {bannerProperty}
              </PropertyGroup>

              <ItemGroup>
            {pemItems}
              </ItemGroup>

              <UsingTask
                TaskName="NuSeal.{parameters.PackageTaskName}"
                AssemblyFile="$(NuSealAssembly_{parameters.PackageToken})"
                TaskFactory="TaskHostFactory" />

            </Project>
            """;
        return output;
    }

    public static string GenerateTargets(ConsumerParameters parameters)
    {
        var output = $"""
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">

              <Target Name="NuSealValidateLicense_{parameters.PackageToken}"
                      AfterTargets="AfterBuild"
                      {parameters.TargetCondition}>

                <NuSeal.{parameters.PackageTaskName}
                  TargetAssemblyPath="$(TargetPath)"
                  ProjectDirectory="$(MSBuildProjectDirectory)"
                  ProtectedPackageId="{parameters.PackageId}"
                  Pems="@(Pem_{parameters.PackageToken})"
                  ValidationMode="{parameters.ValidationMode}"
                  ValidationScope="{parameters.ValidationScope}"
                  BannerOnInvalidLicense="$(NuSealBanner_{parameters.PackageToken})"
                  />

              </Target>

            </Project>
            """;
        return output;
    }

    public static string AppendConsumerAsset(string nuSealAssetContent, string? consumerAssetFile)
    {
        if (consumerAssetFile is not null && File.Exists(consumerAssetFile))
        {
            var content = File.ReadAllText(consumerAssetFile);
            content = RemoveProjectTags(content, consumerAssetFile);
            if (!string.IsNullOrWhiteSpace(content))
            {
                var linedEnding = DetectLineEnding(content);
                nuSealAssetContent = nuSealAssetContent.Replace("</Project>", $"{content}{linedEnding}</Project>");
            }
        }
        return nuSealAssetContent;
    }

    // Very rudimentary, but it's not worth parsing the XML properly for this.
    // We return only what's between the <Project> tags. Anything outside of them
    // (e.g. the XML declaration) would end up in the middle of the merged file and make it invalid.
    public static string RemoveProjectTags(string content, string fileName)
    {
        var startIndex = content.IndexOf("<Project");
        if (startIndex == -1)
            throw new ArgumentException($"The provided content does not contain a <Project> tag. File {fileName}");

        var endIndex = content.IndexOf(">", startIndex);
        if (endIndex == -1)
            throw new ArgumentException($"The provided content has invalid xml content. File {fileName}");

        var closingTagIndex = content.LastIndexOf("</Project>");
        if (closingTagIndex < endIndex)
            throw new ArgumentException($"The provided content does not contain a closing </Project> tag. File {fileName}");

        return content.Substring(endIndex + 1, closingTagIndex - endIndex - 1);
    }

    public static string DetectLineEnding(string content)
    {
        var index = content.IndexOf('\n');
        if (index > 0 && content[index - 1] == '\r')
            return "\r\n";
        return "\n";
    }
}
