using System.Buffers.Binary;
using System.Text;

namespace Converzion.Core;

/// <summary>
/// Определяет WEBP и HEIC/HEIF по сигнатурам контейнеров, а не по расширению файла.
/// </summary>
public static class ImageFormatDetector
{
    public const int MaxHeaderBytes = 4096;

    private static readonly HashSet<string> HeicBrands = new(StringComparer.Ordinal)
    {
        "heic", "heix", "hevc", "hevx", "heim", "heis", "hevm", "hevs"
    };

    /// <summary>
    /// Возвращает формат по первым байтам файла или null, если это не WEBP и не HEIC.
    /// </summary>
    public static SourceImageFormat? Detect(ReadOnlySpan<byte> header)
    {
        // RIFF-контейнер с типом WEBP: "RIFF" + размер + "WEBP".
        if (header.Length >= 12 &&
            header[..4].SequenceEqual("RIFF"u8) &&
            header.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return SourceImageFormat.WebP;
        }

        // ISO BMFF (HEIF): ищем ftyp и проверяем major/compatible brands.
        // HEIC-файлы часто имеют major brand "mif1", а "heic"/"hevc" — только
        // среди compatible brands, поэтому одного поля major недостаточно.
        if (TryReadFtypBrands(header, out var brands) &&
            brands.Any(HeicBrands.Contains))
        {
            return SourceImageFormat.Heic;
        }

        return null;
    }

    public static SourceImageFormat? DetectFile(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: MaxHeaderBytes,
            FileOptions.SequentialScan);

        Span<byte> buffer = stackalloc byte[MaxHeaderBytes];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = stream.Read(buffer[total..]);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return Detect(buffer[..total]);
    }

    private static bool TryReadFtypBrands(ReadOnlySpan<byte> header, out List<string> brands)
    {
        brands = new List<string>(5);
        var offset = 0;

        while (offset + 8 <= header.Length)
        {
            var size32 = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(offset, 4));
            var type = ReadFourCc(header.Slice(offset + 4, 4));
            var boxSize = GetBoxSize(header, offset, size32);

            if (type == "ftyp")
            {
                if (boxSize < 16 || boxSize > int.MaxValue)
                {
                    return false;
                }

                var boxEnd = offset + (int)Math.Min(boxSize, header.Length - offset);
                var largeSize = size32 == 1;
                var majorOffset = offset + (largeSize ? 16 : 8);
                var compatibleOffset = offset + (largeSize ? 24 : 16);

                if (majorOffset + 4 > header.Length)
                {
                    return false;
                }

                brands.Add(ReadFourCc(header.Slice(majorOffset, 4)));
                for (var position = compatibleOffset; position + 4 <= boxEnd; position += 4)
                {
                    brands.Add(ReadFourCc(header.Slice(position, 4)));
                }

                return true;
            }

            if (boxSize < 8 || boxSize > header.Length - offset)
            {
                return false;
            }

            offset += (int)boxSize;
        }

        return false;
    }

    private static long GetBoxSize(ReadOnlySpan<byte> header, int offset, uint size32)
    {
        if (size32 == 0)
        {
            return header.Length - offset;
        }

        if (size32 != 1)
        {
            return size32;
        }

        if (offset + 16 > header.Length)
        {
            return -1;
        }

        var largeSize = BinaryPrimitives.ReadUInt64BigEndian(header.Slice(offset + 8, 8));
        return largeSize > long.MaxValue ? -1 : (long)largeSize;
    }

    private static string ReadFourCc(ReadOnlySpan<byte> value) =>
        Encoding.ASCII.GetString(value);
}
