namespace Application.Common.Files;

/// <summary>
/// Checks that a file's leading bytes match its declared content type, so a renamed file cannot pass as an image or video.
/// The stream position is restored afterwards.
/// </summary>
public static class FileSignature
{
    public static async Task<bool> MatchesAsync(
        Stream stream,
        string contentType,
        CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
            throw new InvalidOperationException(
                "File stream must support seeking.");

        var originalPosition = stream.Position;

        try
        {
            var header = new byte[12];
            var bytesRead = 0;

            while (bytesRead < header.Length)
            {
                var read = await stream.ReadAsync(
                    header.AsMemory(bytesRead),
                    cancellationToken);

                if (read == 0)
                    break;

                bytesRead += read;
            }

            return contentType switch
            {
                "image/jpeg" =>
                    bytesRead >= 3 &&
                    header[0] == 0xFF &&
                    header[1] == 0xD8 &&
                    header[2] == 0xFF,

                "image/png" =>
                    bytesRead >= 8 &&
                    header.AsSpan(0, 8).SequenceEqual(
                        new byte[]
                        {
                            0x89, 0x50, 0x4E, 0x47,
                            0x0D, 0x0A, 0x1A, 0x0A
                        }),

                "image/gif" =>
                    bytesRead >= 6 &&
                    (header.AsSpan(0, 6).SequenceEqual("GIF87a"u8) ||
                     header.AsSpan(0, 6).SequenceEqual("GIF89a"u8)),

                "image/webp" =>
                    bytesRead >= 12 &&
                    header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                    header.AsSpan(8, 4).SequenceEqual("WEBP"u8),

                "video/mp4" =>
                    bytesRead >= 8 &&
                    header.AsSpan(4, 4).SequenceEqual("ftyp"u8),

                "video/webm" =>
                    bytesRead >= 4 &&
                    header.AsSpan(0, 4).SequenceEqual(
                        new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }),

                _ => false
            };
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }
}
