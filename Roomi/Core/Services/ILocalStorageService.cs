namespace Roomi.Core.Services;

public interface ILocalStorageService
{
    void Set<T>(string key, T value);
    T? Get<T>(string key);
    void Remove(string key);
    bool Contains(string key);
    void Clear();
    void SetSecure(string key, string value);
    string? GetSecure(string key);
    void RemoveSecure(string key);
}
