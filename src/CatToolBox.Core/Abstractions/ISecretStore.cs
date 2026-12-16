namespace CatToolBox.Core.Abstractions;

/// <summary>Named secrets, encrypted for the current Windows user in secrets\.</summary>
public interface ISecretStore
{
    /// <summary>The secret, or empty when there is none or it cannot be decrypted.</summary>
    string Get(string name);
    /// <summary>Stores the secret; empty deletes it.</summary>
    void Set(string name, string value);
}
