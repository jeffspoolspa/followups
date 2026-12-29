namespace Presentation;

internal static class Settings
{
    /// <summary>A missing setting stops the app when it starts, by name.</summary>
    public static string Needed(this IConfiguration settings, string name) =>
        settings[name] is { Length: > 0 } value ? value : throw new InvalidOperationException($"Set {name.Replace(":", "__")}.");
}
