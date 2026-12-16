namespace CatToolBox.Core.Terminals;

/// <summary>A packet the user sends often. <see cref="Data"/> is text, or hex bytes (<c>AA 55 01</c>) when <see cref="Hex"/> is on.</summary>
public sealed record PredefinedCommand(string Name, string Data, bool Hex);

/// <summary>The serial monitor's predefined commands, shared by every page and window. Changes are saved at once.</summary>
public interface IPredefinedCommandStore
{

    event EventHandler? Changed;

    PredefinedCommand? Get(int index);

    /// <summary>Puts a command in a slot, or empties the slot when <paramref name="command"/> is null.</summary>
    void Set(int index, PredefinedCommand? command);

}
