namespace CatToolBox.UI.Theming;

public sealed record AccentColor(string Key, string Hex);

/// <summary>The 24 accent colours, in the order of a 24-pencil tin.</summary>
public static class AccentPalette
{
    public const string DefaultKey = "blue";

    public static IReadOnlyList<AccentColor> All { get; } =
    [
        new("golden-brown", "#B8905A"), new("dark-brown", "#5A3A28"), new("black", "#222222"), new("brown", "#8B5A2B"),
        new("dark-green", "#0B6B3A"), new("green", "#1FA34A"), new("yellow-green", "#8CC63F"), new("ultramarine", "#1F3F99"),
        new("blue", "#0D6EFD"), new("sky-blue", "#1E9BD7"), new("aqua", "#7FD0E6"), new("grey", "#9AA0A6"),
        new("white", "#F4F4F4"), new("pink", "#F28AB2"), new("peach", "#F7C9A0"), new("yellow", "#FFD51E"),
        new("marigold", "#F9AE1B"), new("orange", "#F57C1F"), new("vermilion", "#E8491D"), new("red", "#D7182A"),
        new("magenta", "#C4186C"), new("purple", "#7B2D8E"), new("violet", "#4B3A9B"), new("indigo", "#1B2A5B"),
    ];

    /// <summary>The colour with this key; the default one for a key that is unknown or missing.</summary>
    public static AccentColor Find(string? key) =>
        All.FirstOrDefault(a => a.Key == key) ?? All.First(a => a.Key == DefaultKey);
}
