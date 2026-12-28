using TransitGames.Core.Sync;
using TransitGames.Sync;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.Media;

/// <summary>Photos and sounds of the game: sent through the game server, kept in the cache of the phone.</summary>
public sealed class GameMedia(OnlineServerClient server, OnlineSessionCoordinator online)
{
    private static string Folder => Path.Combine(FileSystem.CacheDirectory, "game-media");

    /// <exception cref="OnlineException">The server cannot be reached or refused the file.</exception>
    public async Task<MediaRef> SendAsync(byte[] data, string contentType)
    {
        var media = await server.UploadAsync(Link(), data, contentType);
        await StoreAsync(media, data);
        return media;
    }

    /// <summary>The file on this phone, downloaded the first time.</summary>
    /// <exception cref="OnlineException">It is not here and the server cannot be reached.</exception>
    public async Task<string> GetFileAsync(MediaRef media)
    {
        var path = PathOf(media);
        if (!File.Exists(path))
        {
            await StoreAsync(media, await server.DownloadAsync(Link(), media.Id));
        }

        return path;
    }

    private OnlineLink Link() => online.Link ?? throw new OnlineException(OnlineException.NetworkError, "Not connected to a game.");

    private static string PathOf(MediaRef media) =>
        Path.Combine(Folder, media.Id.ToString("N") + (media.ContentType == OnlineMedia.Jpeg ? ".jpg" : media.ContentType == OnlineMedia.WavAudio ? ".wav" : ".m4a"));

    private static async Task StoreAsync(MediaRef media, byte[] data)
    {
        // Moved into place when complete: an interrupted download must not look like the file.
        Directory.CreateDirectory(Folder);
        var part = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".part");
        await File.WriteAllBytesAsync(part, data);
        File.Move(part, PathOf(media), overwrite: true);
    }
}
