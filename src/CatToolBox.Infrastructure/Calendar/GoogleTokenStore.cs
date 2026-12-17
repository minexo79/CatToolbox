using Google.Apis.Json;
using Google.Apis.Util.Store;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>Google's token store on top of <see cref="ISecretStore"/>, instead of the plain-text FileDataStore.</summary>
internal sealed class GoogleTokenStore(ISecretStore secrets) : IDataStore
{
    private const string Name = "google-token";

    public Task StoreAsync<T>(string key, T value)
    {
        secrets.Set(Name, NewtonsoftJsonSerializer.Instance.Serialize(value));
        return Task.CompletedTask;
    }

    public Task<T> GetAsync<T>(string key)
    {
        var json = secrets.Get(Name);
        return Task.FromResult(json.Length == 0 ? default! : NewtonsoftJsonSerializer.Instance.Deserialize<T>(json));
    }

    public Task DeleteAsync<T>(string key) => ClearAsync();

    public Task ClearAsync()
    {
        secrets.Set(Name, "");
        return Task.CompletedTask;
    }
}
