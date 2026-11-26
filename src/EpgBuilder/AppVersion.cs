using System.Reflection;

namespace EpgBuilder;

/// <summary>The tool's version: &lt;Version&gt; from the csproj, plus the git commit when the build passed one.</summary>
public static class AppVersion
{
    /// <summary>For example "1.1.0+9d1a86a" (Docker build via pack.ps1) or "1.1.0".</summary>
    public static string Full { get; } =
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>For example "v1.1.0 · 9d1a86a".</summary>
    public static string Display { get; } = Format(Full);

    internal static string Format(string informational)
    {
        var plus = informational.IndexOf('+');
        if (plus < 0) return "v" + informational;
        var commit = informational[(plus + 1)..];
        var dirty = commit.EndsWith("-dirty");
        if (dirty) commit = commit[..^6];
        if (commit.Length > 7) commit = commit[..7]; // a local `dotnet build` adds the full 40-char hash
        return $"v{informational[..plus]} · {commit}{(dirty ? " (modified)" : "")}";
    }
}
