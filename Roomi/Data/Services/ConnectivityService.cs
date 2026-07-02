using Roomi.Core.Services;

namespace Roomi.Data.Services;

public class ConnectivityService : IConnectivityService
{
    public bool IsConnected =>
        Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

    public event EventHandler<bool>? ConnectivityChanged;

    public ConnectivityService()
    {
        Connectivity.Current.ConnectivityChanged += (s, e) =>
            ConnectivityChanged?.Invoke(this, IsConnected);
    }
}
