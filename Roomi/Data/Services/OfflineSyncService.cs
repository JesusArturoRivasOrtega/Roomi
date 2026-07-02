using Roomi.Core.Services;
using Roomi.Data.Models;

namespace Roomi.Data.Services;

/// <summary>
/// Guarda partidas offline localmente y las sincroniza cuando hay conexión.
/// </summary>
public class OfflineSyncService
{
    private const string PendingKey = "pending_matches";
    private readonly ILocalStorageService _storage;
    private readonly FirestoreMatchService _matchService;
    private readonly IConnectivityService _connectivity;

    public OfflineSyncService(ILocalStorageService storage,
        FirestoreMatchService matchService, IConnectivityService connectivity)
    {
        _storage = storage;
        _matchService = matchService;
        _connectivity = connectivity;
        _connectivity.ConnectivityChanged += async (_, connected) =>
        {
            if (connected) await SyncPendingMatchesAsync();
        };
    }

    public void SavePendingMatch(MatchModel match)
    {
        var list = GetPendingMatches();
        list.Add(match);
        _storage.Set(PendingKey, list);
    }

    public List<MatchModel> GetPendingMatches() =>
        _storage.Get<List<MatchModel>>(PendingKey) ?? new();

    public async Task SyncPendingMatchesAsync()
    {
        if (!_connectivity.IsConnected) return;
        var pending = GetPendingMatches();
        if (pending.Count == 0) return;

        var failed = new List<MatchModel>();
        foreach (var match in pending)
        {
            bool saved = await _matchService.SaveMatchAsync(match);
            if (!saved) failed.Add(match);
        }
        _storage.Set(PendingKey, failed);
    }

    public void ClearSyncedMatches() => _storage.Remove(PendingKey);

    public int PendingCount => GetPendingMatches().Count;
}
