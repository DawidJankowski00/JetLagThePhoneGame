using TransitGames.Core.Sync;
using TransitGames.Server.Lobbies;
using TransitGames.Server.Storage;

namespace TransitGames.Server.Media;

/// <summary>
/// Photos and sounds the players attach to their messages. A file belongs to one game: only its devices can read it,
/// and it is deleted together with the game. Files are never changed; the client removes the metadata of photos
/// before sending them, and the server refuses a photo that still has some.
/// </summary>
public sealed class MediaService(ServerStore store, TimeProvider time)
{
    /// <summary>Enough for days of play; stops a broken client from filling the disk.</summary>
    public const int MaxFilesPerGame = 500;

    public async Task<MediaRef> SaveAsync(DeviceIdentity device, string? contentType, Stream body, CancellationToken cancellationToken)
    {
        if (!OnlineMedia.ContentTypes.Contains(contentType ?? string.Empty))
        {
            throw Refuse(StatusCodes.Status415UnsupportedMediaType, "Only JPEG photos and MP4/WAV sounds are accepted.");
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > OnlineMedia.MaxBytes)
            {
                throw Refuse(StatusCodes.Status413PayloadTooLarge, $"A file may have at most {OnlineMedia.MaxBytes} bytes.");
            }

            buffer.Write(chunk, 0, read);
        }

        var data = buffer.ToArray();
        if (data.Length == 0 || contentType == OnlineMedia.Jpeg && !JpegMetadata.IsClean(data))
        {
            throw Refuse(StatusCodes.Status400BadRequest, "The file is empty, is not a JPEG photo or still carries metadata.");
        }

        var db = await store.GetAsync();
        if (await db.Table<MediaRow>().Where(m => m.SessionId == device.SessionId).CountAsync() >= MaxFilesPerGame)
        {
            throw Refuse(StatusCodes.Status409Conflict, "This game has too many files.");
        }

        var row = new MediaRow
        {
            Id = Guid.NewGuid(),
            SessionId = device.SessionId,
            DeviceId = device.DeviceId,
            ContentType = contentType!,
            Data = data,
            CreatedAtTicks = time.GetUtcNow().UtcTicks,
        };
        await db.InsertAsync(row);
        return new MediaRef(row.Id, row.ContentType);
    }

    /// <summary>The file, or null when it does not exist or belongs to another game (the caller cannot tell which).</summary>
    public async Task<(byte[] Data, string ContentType)?> FindAsync(DeviceIdentity device, Guid id)
    {
        var db = await store.GetAsync();
        var row = await db.FindAsync<MediaRow>(id);
        return row is null || row.SessionId != device.SessionId ? null : (row.Data, row.ContentType);
    }

    private static LobbyException Refuse(int status, string message) => new(status, OnlineErrorCodes.InvalidRequest, message);
}
