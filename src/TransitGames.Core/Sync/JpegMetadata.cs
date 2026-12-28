namespace TransitGames.Core.Sync;

/// <summary>
/// Removes everything from a JPEG that is not needed to show it: EXIF (with the GPS position of the camera), XMP,
/// IPTC, comments, thumbnails and data after the end of the picture. The pixels are not touched.
/// </summary>
public static class JpegMetadata
{
    private const byte Marker = 0xFF;
    private const byte StartOfImage = 0xD8;
    private const byte EndOfImage = 0xD9;
    private const byte StartOfScan = 0xDA;
    private const byte Comment = 0xFE;
    private const byte App0 = 0xE0;

    /// <summary>Colour transform hint of Adobe encoders; without it some photos show wrong colours.</summary>
    private const byte App14 = 0xEE;
    private const byte App15 = 0xEF;

    public static bool IsJpeg(ReadOnlySpan<byte> data) => data.Length > 4 && data[0] == Marker && data[1] == StartOfImage;

    /// <summary>A complete picture from which <see cref="Strip"/> would remove nothing.</summary>
    public static bool IsClean(byte[] data)
    {
        try
        {
            return Strip(data).Length == data.Length;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <exception cref="InvalidDataException">The data is not a complete JPEG picture.</exception>
    public static byte[] Strip(ReadOnlySpan<byte> data)
    {
        if (!IsJpeg(data))
        {
            throw new InvalidDataException("Not a JPEG picture.");
        }

        using var result = new MemoryStream(data.Length);
        result.Write(data[..2]);
        var position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != Marker)
            {
                throw new InvalidDataException("Broken JPEG: a marker was expected.");
            }

            var marker = data[position + 1];
            if (marker == Marker)
            {
                position++; // fill byte
                continue;
            }

            if (marker == EndOfImage)
            {
                break;
            }

            var end = position + 2 + (data[position + 2] << 8 | data[position + 3]);
            if (end > data.Length || end < position + 4)
            {
                throw new InvalidDataException("Broken JPEG: a segment is too long.");
            }

            if (marker == StartOfScan)
            {
                // Compressed picture data follows, up to the next real marker (progressive pictures have several scans).
                end = EndOfScan(data, end);
            }

            if (marker != Comment && !(marker is > App0 and <= App15 && marker != App14))
            {
                result.Write(data[position..end]);
            }

            position = end;
        }

        if (position + 2 > data.Length || data[position] != Marker || data[position + 1] != EndOfImage)
        {
            throw new InvalidDataException("Broken JPEG: the end is missing.");
        }

        result.Write([Marker, EndOfImage]);
        return result.ToArray();
    }

    private static int EndOfScan(ReadOnlySpan<byte> data, int position)
    {
        while (position + 1 < data.Length)
        {
            // FF 00 is an escaped byte, FF D0–D7 are restart markers inside the scan.
            if (data[position] == Marker && data[position + 1] is not 0x00 and not (>= 0xD0 and <= 0xD7) and not Marker)
            {
                return position;
            }

            position++;
        }

        throw new InvalidDataException("Broken JPEG: the picture data does not end.");
    }
}
