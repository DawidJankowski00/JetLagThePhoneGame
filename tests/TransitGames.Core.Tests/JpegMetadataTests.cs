using TransitGames.Core.Sync;

namespace TransitGames.Core.Tests;

public class JpegMetadataTests
{
    private static readonly byte[] App0 = Segment(0xE0, 1, 2, 3);
    private static readonly byte[] Table = Segment(0xDB, 4, 5);
    private static readonly byte[] Scan = [.. Segment(0xDA, 6), 10, 0xFF, 0x00, 11, 0xFF, 0xD0, 12];
    private static readonly byte[] End = [0xFF, 0xD9];

    private static byte[] Segment(byte marker, params byte[] data) => [0xFF, marker, 0, (byte)(data.Length + 2), .. data];

    private static byte[] Photo(params byte[][] parts) => [0xFF, 0xD8, .. parts.SelectMany(p => p), .. End];

    [Fact]
    public void Position_comments_and_hidden_data_are_removed_the_picture_stays()
    {
        var exif = Segment(0xE1, [.. "Exif\0\0GPS"u8]);
        byte[] photo = [.. Photo(App0, exif, Segment(0xE2, 9), Segment(0xEE, 7), Segment(0xFE, 8), Table, Scan), .. exif, 1, 2, 3];

        var clean = JpegMetadata.Strip(photo);

        Assert.Equal(Photo(App0, Segment(0xEE, 7), Table, Scan), clean);
        Assert.False(JpegMetadata.IsClean(photo));
        Assert.True(JpegMetadata.IsClean(clean));
    }

    [Fact]
    public void Metadata_between_the_scans_of_a_progressive_photo_is_found()
    {
        var photo = Photo(Table, Scan, Segment(0xE1, 1), Scan);
        Assert.Equal(Photo(Table, Scan, Scan), JpegMetadata.Strip(photo));
    }

    [Fact]
    public void Broken_and_other_files_are_refused()
    {
        var photo = Photo(App0, Table, Scan);
        Assert.Throws<InvalidDataException>(() => JpegMetadata.Strip([0x89, 0x50, 0x4E, 0x47, 0, 0]));
        for (var length = 0; length < photo.Length; length++)
        {
            Assert.False(JpegMetadata.IsClean(photo[..length]), $"cut to {length}");
        }
    }
}
