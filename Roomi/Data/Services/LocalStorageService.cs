using Roomi.Core.Services;

namespace Roomi.Data.Services;

public class LocalStorageService : ILocalStorageService
{
    public void Set<T>(string key, T value)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(value);
        Preferences.Set(key, json);
    }

    public T? Get<T>(string key)
    {
        var json = Preferences.Get(key, null);
        if (json == null) return default;
        try { return System.Text.Json.JsonSerializer.Deserialize<T>(json); }
        catch { return default; }
    }

    public void Remove(string key) => Preferences.Remove(key);

    public bool Contains(string key) => Preferences.ContainsKey(key);

    public void Clear() => Preferences.Clear();

    public void SetSecure(string key, string value) =>
        SecureStorage.SetAsync(key, value).GetAwaiter().GetResult();

    public string? GetSecure(string key) =>
        SecureStorage.GetAsync(key).GetAwaiter().GetResult();

    public void RemoveSecure(string key) =>
        SecureStorage.Remove(key);
}
