namespace CatToolBox.App.Terminals;

public enum RowDirection { Rx, Tx, Info }

/// <summary>
/// One line on a terminal page. <see cref="Raw"/> holds the bytes it came from; for an Info row, <see cref="Text"/> is the
/// <c>Terminal.Error.*</c> key (the page turns it into text in the current language).
/// <see cref="Partial"/> marks an Rx line shown before its line ending arrived (a prompt such as "$ ").
/// </summary>
public sealed record TerminalRow(DateTime Time, RowDirection Direction, string Text, byte[] Raw, bool Partial = false);
