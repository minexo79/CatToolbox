namespace CatToolBox.Core.Services;

/// <summary>
/// User input broke a business rule (blank title, duplicate category...).
/// <see cref="Key"/> + <see cref="Args"/> are what the UI translates into the user's language;
/// <see cref="Exception.Message"/> is an English fallback for logs and for a missing translation.
/// </summary>
public sealed class CatToolBoxValidationException(string key, string message, params object[] args) : Exception(message)
{
    public string Key { get; } = key;
    public object[] Args { get; } = args;
}

/// <summary>The thing the user acted on no longer exists. Same key/args convention as the validation exception.</summary>
public sealed class CatToolBoxNotFoundException(string key, string message, params object[] args) : Exception(message)
{
    public string Key { get; } = key;
    public object[] Args { get; } = args;
}
