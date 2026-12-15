using System.Globalization;
using System.Reflection;

namespace PhotoWallpaper.Core;

/// <summary>
/// The version and build date of an app, for its About page. The version comes from <c>Directory.Build.props</c>
/// (the informational version, which the SDK ends with "+commit"); the build date from the <c>BuildDate</c>
/// assembly metadata that the same file stamps into every assembly.
/// </summary>
/// <param name="Version">"0.8.0".</param>
/// <param name="Commit">The short git commit it was built from, when known.</param>
/// <param name="Built">When it was built, in UTC, when known.</param>
public sealed record BuildInfo(string Version, string? Commit, DateTime? Built)
{
    /// <summary>The build info of the running app (its entry assembly, or Core when there is none).</summary>
    public static BuildInfo Current { get; } = From(Assembly.GetEntryAssembly() ?? typeof(BuildInfo).Assembly);

    public static BuildInfo From(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var built = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "BuildDate")?.Value;
        return Parse(informational ?? assembly.GetName().Version?.ToString(3) ?? "unknown", built);
    }

    /// <summary>Reads "0.8.0+0cf5462cd14..." and a round-trip UTC date such as "2026-12-15T19:05:00.0000000Z".</summary>
    public static BuildInfo Parse(string informationalVersion, string? buildDate)
    {
        var plus = informationalVersion.IndexOf('+');
        var version = plus >= 0 ? informationalVersion[..plus] : informationalVersion;
        var commit = plus >= 0 ? informationalVersion[(plus + 1)..] : null;
        if (commit is { Length: > 7 }) commit = commit[..7];
        if (string.IsNullOrWhiteSpace(commit)) commit = null;

        DateTime? built = DateTime.TryParse(buildDate, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
        return new BuildInfo(version, commit, built);
    }

    /// <summary>"December 15, 2026, 1:05 PM" in this PC's time zone, or "unknown".</summary>
    public string BuiltText(TimeZoneInfo? zone = null, CultureInfo? culture = null)
    {
        if (Built is not { } built) return "unknown";
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(built, DateTimeKind.Utc), zone ?? TimeZoneInfo.Local);
        return local.ToString("MMMM d, yyyy, h:mm tt", culture ?? CultureInfo.CurrentCulture);
    }
}
