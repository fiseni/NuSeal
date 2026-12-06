using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace NuSeal;

internal static class TaskLoggingHelperExtensions
{
    // The simple LogError, LogWarning and LogMessage methods of MSBuild don't accept a code.
    // We use the overloads that exist in all MSBuild versions (the newer versions offer overloads with a help link too).
    // Without a file, MSBuild reports the location of the task in the project file, as the simple methods do.

    public static void LogCodedError(this TaskLoggingHelper log, string code, string message, params object[] messageArgs)
        => log.LogError(null, code, null, null, 0, 0, 0, 0, message, messageArgs);

    public static void LogCodedWarning(this TaskLoggingHelper log, string code, string message, params object[] messageArgs)
        => log.LogWarning(null, code, null, null, 0, 0, 0, 0, message, messageArgs);

    public static void LogCodedMessage(this TaskLoggingHelper log, string code, string message, params object[] messageArgs)
        => log.LogMessage(null, code, null, null, 0, 0, 0, 0, MessageImportance.High, message, messageArgs);
}
