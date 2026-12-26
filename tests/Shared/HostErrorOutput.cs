using Arcanum.Session;

namespace Arcanum.Tests.Shared;

/// <summary>Prints each host error the session catches (<see cref="SessionHostErrors"/>) into the output of the test it happened in; `./arcanum smoke data-checks` lists them from the result files.</summary>
internal static class HostErrorOutput
{
    /// <summary>For the project's AssemblyInitialize.</summary>
    internal static void Start() => SessionHostErrors.Report = static error => Console.WriteLine(error.LogLine);
}
