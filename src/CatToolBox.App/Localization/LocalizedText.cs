namespace CatToolBox.App.Localization;

/// <summary>A text remembered by key, so it follows a language change.</summary>
public sealed record LocalizedText(string Key, params object[] Args)
{
    public string Text => Translator.Instance.Get(Key, Args);
}
