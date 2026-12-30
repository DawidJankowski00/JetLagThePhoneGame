namespace TransitGames.UI.Services;

/// <summary>
/// Asks for permissions one after another. A game needs several at its start, and Android refuses a request at once
/// while the dialog of another one is still open.
/// </summary>
public static class PermissionRequests
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The permission as it is, asking for it first when it is not granted.</summary>
    public static async Task<PermissionStatus> EnsureAsync<T>()
        where T : Permissions.BasePermission, new()
    {
        await Gate.WaitAsync();
        try
        {
            var status = await Permissions.CheckStatusAsync<T>();
            return status == PermissionStatus.Granted ? status : await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<T>);
        }
        finally
        {
            Gate.Release();
        }
    }
}
