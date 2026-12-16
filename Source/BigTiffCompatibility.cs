using System.Buffers.Binary;
using BitMiracle.LibTiff.Classic;

namespace BioLib;

internal static class BigTiffCompatibility
{
    private const int HeaderSize = 16;
    private const int OffsetSize = 8;
    private const int EntrySize = 20;

    // Bio-Formats uses LONG8 for scalar dimensions and SubIFD offsets. Rewrite those
    // entries while the export is staged, keeping pixel data and all file offsets in place.
    internal static void NormalizeDirectoryTags(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Span<byte> header = stackalloc byte[HeaderSize];
        if (stream.ReadAtLeast(header[..4], 4, throwOnEndOfStream: false) < 4)
            return;

        ushort byteOrder = BinaryPrimitives.ReadUInt16LittleEndian(header);
        bool littleEndian = byteOrder == 0x4949;
        if ((!littleEndian && byteOrder != 0x4D4D) || ReadUInt16(header[2..]) != 43)
            return;

        stream.ReadExactly(header[4..]);
        if (ReadUInt16(header[4..]) != OffsetSize || ReadUInt16(header[6..]) != 0)
            throw new InvalidDataException("The saved BigTIFF has an invalid offset size.");

        ulong length = (ulong)stream.Length;
        var pending = new Stack<ulong>();
        var visited = new HashSet<ulong>();
        pending.Push(ReadUInt64(header[8..]));
        Span<byte> entry = stackalloc byte[EntrySize];
        Span<byte> offsetBytes = stackalloc byte[OffsetSize];

        while (pending.TryPop(out ulong directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (directory == 0 || !visited.Add(directory))
                continue;
            if (directory < HeaderSize || directory > length - 2 * OffsetSize)
                throw new InvalidDataException("The saved BigTIFF contains an out-of-range image directory.");

            stream.Position = (long)directory;
            stream.ReadExactly(offsetBytes);
            ulong entryCount = ReadUInt64(offsetBytes);
            if (entryCount > (length - directory - 2 * OffsetSize) / EntrySize)
                throw new InvalidDataException("The saved BigTIFF contains a truncated image directory.");

            ulong position = directory + OffsetSize;
            for (ulong field = 0; field < entryCount; field++, position += EntrySize)
            {
                stream.Position = (long)position;
                stream.ReadExactly(entry);
                var tag = (TiffTag)ReadUInt16(entry);
                var type = (TiffType)ReadUInt16(entry[2..]);
                ulong count = ReadUInt64(entry[4..]);
                Span<byte> value = entry[12..];

                if (tag == TiffTag.SUBIFD)
                {
                    ReadSubIfds(type, count, value);
                    if (type != TiffType.LONG8)
                        continue;

                    WriteUInt16(entry[2..], (ushort)TiffType.IFD8);
                }
                else if (type == TiffType.LONG8 && tag is TiffTag.IMAGEWIDTH or TiffTag.IMAGELENGTH or
                    TiffTag.ROWSPERSTRIP or TiffTag.TILEWIDTH or TiffTag.TILELENGTH)
                {
                    ulong dimension = ReadUInt64(value);
                    if (count != 1 || dimension > uint.MaxValue)
                        throw new InvalidDataException($"The saved BigTIFF contains an invalid scalar {tag} tag.");

                    WriteUInt16(entry[2..], (ushort)TiffType.LONG);
                    value.Clear();
                    if (littleEndian)
                        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)dimension);
                    else
                        BinaryPrimitives.WriteUInt32BigEndian(value, (uint)dimension);
                }
                else
                {
                    continue;
                }

                stream.Position = (long)position;
                stream.Write(entry);
            }

            stream.Position = (long)position;
            stream.ReadExactly(offsetBytes);
            pending.Push(ReadUInt64(offsetBytes));
        }

        void ReadSubIfds(TiffType type, ulong count, ReadOnlySpan<byte> value)
        {
            int size = type switch
            {
                TiffType.LONG or TiffType.IFD => 4,
                TiffType.LONG8 or TiffType.IFD8 => OffsetSize,
                _ => throw new InvalidDataException("The saved BigTIFF has an unsupported SubIFD offset type.")
            };

            if (count <= (ulong)(OffsetSize / size))
            {
                for (int i = 0; i < (int)count; i++)
                    pending.Push(ReadOffset(value[(i * size)..], size));
                return;
            }

            ulong offset = ReadUInt64(value);
            if (offset < HeaderSize || offset > length || count > (length - offset) / (ulong)size)
                throw new InvalidDataException("The saved BigTIFF has a truncated SubIFD offset table.");

            stream.Position = (long)offset;
            Span<byte> bytes = stackalloc byte[OffsetSize];
            for (ulong i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                stream.ReadExactly(bytes[..size]);
                pending.Push(ReadOffset(bytes, size));
            }
        }

        ulong ReadOffset(ReadOnlySpan<byte> bytes, int size) =>
            size == OffsetSize ? ReadUInt64(bytes) : littleEndian
                ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);

        ushort ReadUInt16(ReadOnlySpan<byte> bytes) =>
            littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);

        ulong ReadUInt64(ReadOnlySpan<byte> bytes) =>
            littleEndian ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : BinaryPrimitives.ReadUInt64BigEndian(bytes);

        void WriteUInt16(Span<byte> bytes, ushort value)
        {
            if (littleEndian)
                BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
            else
                BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        }
    }
}
