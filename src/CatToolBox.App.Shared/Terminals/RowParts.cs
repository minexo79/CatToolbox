namespace CatToolBox.App.Terminals;

/// <summary>One serial monitor row split into what is coloured differently: the direction, the time and the data.</summary>
public sealed record RowParts(RowDirection Direction, string Label, string Time, string Body);
