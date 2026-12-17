namespace CatToolBox.App.Terminals;

/// <summary>
/// The keys <see cref="KeyEncoder"/> knows, independent of the UI framework; each shell maps its own key codes to these.
/// A–Z and D0–D9 must stay contiguous: the encoder computes with them.
/// </summary>
public enum TerminalKey
{
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Up, Down, Left, Right, Home, End, PageUp, PageDown, Insert, Delete,
    Enter, Back, Tab, Escape, Space,
    /// <summary>[ and {</summary>
    OemOpenBrackets,
    /// <summary>] and }</summary>
    OemCloseBrackets,
    /// <summary>\ and | (US layout)</summary>
    OemPipe,
    /// <summary>The extra \ key of 102-key layouts.</summary>
    OemBackslash,
}

[Flags]
public enum TerminalModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    /// <summary>The Windows key / the Command key: always left to the system and the page.</summary>
    System = 8,
}
