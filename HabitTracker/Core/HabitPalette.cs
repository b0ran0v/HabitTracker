namespace HabitTracker.Core;

// The single source of truth for habit colors. The add/edit dialog builds its
// swatches from this list, so extending the palette is a one-line change.
public static class HabitPalette
{
    public const string Default = "#5C6BC0";

    public static readonly IReadOnlyList<string> Colors =
    [
        "#5C6BC0", // indigo
        "#66BB6A", // green
        "#FFA726", // orange
        "#FF5252", // red
        "#26C6DA", // cyan
        "#AB47BC", // purple
        "#EC407A", // pink
        "#8D6E63", // brown
        "#78909C", // blue grey
        "#1E88E5", // blue
        "#00897B", // teal
        "#FDD835"  // yellow
    ];

    // Colors saved by older builds (or edited exports) stay selectable
    public static IReadOnlyList<string> WithCurrent(string? currentHex)
    {
        if (string.IsNullOrWhiteSpace(currentHex) ||
            Colors.Any(c => string.Equals(c, currentHex, StringComparison.OrdinalIgnoreCase)))
            return Colors;
        return [.. Colors, currentHex];
    }
}
