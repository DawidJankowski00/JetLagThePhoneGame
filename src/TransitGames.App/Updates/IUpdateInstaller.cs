namespace TransitGames.App.Updates;

/// <summary>Hands a downloaded package to the system.</summary>
public interface IUpdateInstaller
{
    /// <summary>False where apps cannot update themselves (iOS).</summary>
    bool IsSupported { get; }

    /// <summary>The user has allowed this app to install packages.</summary>
    bool IsAllowed { get; }

    /// <summary>Opens the system setting for <see cref="IsAllowed"/>.</summary>
    void OpenPermissionSettings();

    /// <summary>
    /// Starts the installation; when it succeeds the system closes the app. Depending on the Android version the user
    /// has to confirm it in a system dialog.
    /// </summary>
    /// <returns>Null when the app is being replaced (or the user said no), otherwise what the system objected to.</returns>
    Task<string?> InstallAsync(string packagePath);
}

public sealed class NoUpdateInstaller : IUpdateInstaller
{
    public bool IsSupported => false;

    public bool IsAllowed => false;

    public void OpenPermissionSettings()
    {
    }

    public Task<string?> InstallAsync(string packagePath) => throw new NotSupportedException();
}
