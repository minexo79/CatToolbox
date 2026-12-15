namespace CatToolBox.Core.Services;

/// <summary>The home-page cat's face: happy (喜), blank (無), sad (哀).</summary>
public enum CatMood
{
    Happy,
    Blank,
    Sad,
}

/// <summary>The more open todos there are, the sadder the cat: 0-2 happy, 3-7 blank, 8 or more sad.</summary>
public static class CatMoodRule
{
    public const int BlankFrom = 3;
    public const int SadFrom = 8;

    public static CatMood FromOpenTodos(int openTodos) => openTodos switch
    {
        >= SadFrom => CatMood.Sad,
        >= BlankFrom => CatMood.Blank,
        _ => CatMood.Happy,
    };
}
