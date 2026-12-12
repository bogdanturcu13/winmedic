using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WinMedic.Core.Storage.Ntfs;

/// <summary>Sector-aligned random reads from a volume (a raw \\.\C: handle or a disk image file).</summary>
internal sealed class VolumeReader(SafeFileHandle handle) : IDisposable
{
    public const int Alignment = 4096;

    /// <summary>Reads <paramref name="length"/> bytes at any offset, expanding the request to aligned boundaries.</summary>
    public byte[] ReadExact(long offset, int length)
    {
        var start = offset & ~(long)(Alignment - 1);
        var end = (offset + length + Alignment - 1) & ~(long)(Alignment - 1);
        var buffer = new byte[end - start];
        ReadAligned(start, buffer);
        var result = new byte[length];
        Buffer.BlockCopy(buffer, (int)(offset - start), result, 0, length);
        return result;
    }

    /// <summary><paramref name="offset"/> and the buffer length must be multiples of <see cref="Alignment"/>.</summary>
    public void ReadAligned(long offset, Span<byte> buffer)
    {
        var done = 0;
        while (done < buffer.Length)
        {
            var read = RandomAccess.Read(handle, buffer[done..], offset + done);
            if (read <= 0)
            {
                throw new EndOfStreamException($"Volume read past the end at {offset + done}");
            }

            done += read;
        }
    }

    public void Dispose() => handle.Dispose();
}

/// <summary>
/// Scan engine that reads the NTFS master file table (MFT) directly: one sequential read of the
/// volume index instead of millions of directory-listing calls. Produces the same folder totals as
/// <see cref="ParallelWalker"/>: same files counted (every hard link, unnamed data stream only),
/// reparse-point folders skipped, cloud-only files reported apart, NTFS metadata files excluded.
/// </summary>
internal static class MftScanner
{
    private const uint AttrStandardInformation = 0x10;
    private const uint AttrAttributeList = 0x20;
    private const uint AttrFileName = 0x30;
    private const uint AttrData = 0x80;
    private const uint AttrReparsePoint = 0xC0;
    private const uint AttrEnd = 0xFFFFFFFF;
    private const int RootRecord = 5;
    private const int FirstUserRecord = 16;
    private const long RefMask = 0x0000FFFFFFFFFFFF;

    private const byte FlagInUse = 1;
    private const byte FlagDirectory = 2;
    private const byte FlagAttributeList = 4;

    /// <summary>
    /// Scans a folder on a local NTFS drive through the MFT. Returns null when the drive is not
    /// NTFS; throws (e.g. UnauthorizedAccessException without administrator rights) when the
    /// volume cannot be read, so the caller can fall back to the walker.
    /// </summary>
    public static ScanTree? TryScanWindowsPath(string root, long largeFileThreshold, IProgress<long>? progress, CancellationToken ct)
    {
        var full = Path.GetFullPath(root);
        var volumeRoot = Path.GetPathRoot(full);
        if (volumeRoot is null || volumeRoot.Length != 3 || volumeRoot[1] != ':')
        {
            return null; // UNC paths and mount folders: use the walker
        }

        if (!string.Equals(new DriveInfo(volumeRoot).DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var handle = File.OpenHandle($@"\\.\{volumeRoot[..2]}", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var volume = new VolumeReader(handle);
        var components = full[volumeRoot.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return Scan(volume, full, components, largeFileThreshold, progress, ct);
    }

    /// <summary>Scans the subtree at <paramref name="components"/> (relative to the volume root).</summary>
    public static ScanTree Scan(VolumeReader volume, string displayRoot, IReadOnlyList<string> components, long largeFileThreshold,
        IProgress<long>? progress, CancellationToken ct)
    {
        var geometry = Geometry.Read(volume);
        var mftRuns = ReadMftRuns(volume, geometry, out var mftBytes);
        var records = (int)(mftBytes / geometry.RecordSize);
        var table = new RecordTable(records, largeFileThreshold);

        // One sequential pass over the MFT, in large aligned chunks.
        var recordSize = geometry.RecordSize;
        var chunkRecords = Math.Max(1, (8 * 1024 * 1024) / recordSize);
        var buffer = ArrayPool<byte>.Shared.Rent(chunkRecords * recordSize + VolumeReader.Alignment);
        try
        {
            var index = 0;
            foreach (var (lcn, clusters) in mftRuns)
            {
                var runRecords = (int)(clusters * geometry.ClusterSize / recordSize);
                if (lcn < 0)
                {
                    index += runRecords; // sparse: no records stored
                    continue;
                }

                var runStart = lcn * geometry.ClusterSize;
                for (var done = 0; done < runRecords && index < records;)
                {
                    ct.ThrowIfCancellationRequested();
                    var count = Math.Min(chunkRecords, Math.Min(runRecords - done, records - index));
                    var offset = runStart + ((long)done * recordSize);
                    var aligned = offset & ~(long)(VolumeReader.Alignment - 1);
                    var skew = (int)(offset - aligned);
                    var length = ((skew + (count * recordSize)) + VolumeReader.Alignment - 1) & ~(VolumeReader.Alignment - 1);
                    volume.ReadAligned(aligned, buffer.AsSpan(0, length));
                    for (var i = 0; i < count; i++)
                    {
                        table.Parse(buffer.AsSpan(skew + (i * recordSize), recordSize), index + i);
                    }

                    index += count;
                    done += count;
                    progress?.Report(table.Directories);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return table.BuildTree(displayRoot, components);
    }

    private readonly record struct Geometry(long ClusterSize, int RecordSize, long MftLcn)
    {
        public static Geometry Read(VolumeReader volume)
        {
            var boot = volume.ReadExact(0, 512);
            if (Encoding.ASCII.GetString(boot, 3, 8) != "NTFS    ")
            {
                throw new InvalidDataException("Not an NTFS volume");
            }

            int bytesPerSector = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(0x0B));
            int raw = boot[0x0D];
            long sectorsPerCluster = raw <= 0x80 ? raw : 1L << (256 - raw);
            var clusterSize = bytesPerSector * sectorsPerCluster;
            var mftLcn = BinaryPrimitives.ReadInt64LittleEndian(boot.AsSpan(0x30));
            var perRecord = (sbyte)boot[0x40];
            var recordSize = perRecord > 0 ? (int)(perRecord * clusterSize) : 1 << -perRecord;
            if (clusterSize <= 0 || recordSize is < 256 or > 65536 || mftLcn <= 0)
            {
                throw new InvalidDataException("Unexpected NTFS boot sector");
            }

            return new Geometry(clusterSize, recordSize, mftLcn);
        }
    }

    /// <summary>Data runs of $MFT itself, including extents stored in other records (very fragmented MFTs).</summary>
    private static List<(long Lcn, long Clusters)> ReadMftRuns(VolumeReader volume, Geometry g, out long mftBytes)
    {
        var record0 = volume.ReadExact(g.MftLcn * g.ClusterSize, g.RecordSize);
        if (!ApplyFixup(record0))
        {
            throw new InvalidDataException("$MFT record is damaged");
        }

        var extents = new List<(long StartVcn, List<(long, long)> Runs)>();
        mftBytes = 0;
        byte[]? attributeList = null;
        foreach (var a in Attributes(record0))
        {
            if (a.Type == AttrData && a.NameLength == 0 && a.NonResident)
            {
                var attr = record0.AsSpan(a.Offset, a.Length);
                var startVcn = BinaryPrimitives.ReadInt64LittleEndian(attr[0x10..]);
                if (startVcn == 0)
                {
                    mftBytes = BinaryPrimitives.ReadInt64LittleEndian(attr[0x30..]);
                }

                extents.Add((startVcn, DecodeRuns(attr, BinaryPrimitives.ReadUInt16LittleEndian(attr[0x20..]))));
            }
            else if (a.Type == AttrAttributeList)
            {
                attributeList = ReadAttributeContent(volume, g, record0.AsSpan(a.Offset, a.Length));
            }
        }

        if (attributeList is not null)
        {
            // Extents of $MFT's data that live in other MFT records.
            var known = extents.SelectMany(e => e.Runs).ToList();
            for (var p = 0; p + 0x1A <= attributeList.Length;)
            {
                var entry = attributeList.AsSpan(p);
                var type = BinaryPrimitives.ReadUInt32LittleEndian(entry);
                int length = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
                if (length == 0)
                {
                    break;
                }

                var nameLength = entry[6];
                var reference = (long)(BinaryPrimitives.ReadUInt64LittleEndian(entry[0x10..]) & RefMask);
                if (type == AttrData && nameLength == 0 && reference != 0)
                {
                    var record = volume.ReadExact(RecordOffset(known, g, reference), g.RecordSize);
                    if (ApplyFixup(record))
                    {
                        foreach (var a in Attributes(record).Where(a => a.Type == AttrData && a.NameLength == 0 && a.NonResident))
                        {
                            var attr = record.AsSpan(a.Offset, a.Length);
                            extents.Add((BinaryPrimitives.ReadInt64LittleEndian(attr[0x10..]),
                                DecodeRuns(attr, BinaryPrimitives.ReadUInt16LittleEndian(attr[0x20..]))));
                        }
                    }
                }

                p += length;
            }
        }

        if (mftBytes <= 0 || extents.Count == 0)
        {
            throw new InvalidDataException("$MFT data attribute not found");
        }

        return [.. extents.OrderBy(e => e.StartVcn).SelectMany(e => e.Runs)];
    }

    private static long RecordOffset(List<(long Lcn, long Clusters)> runs, Geometry g, long record)
    {
        var byteOffset = record * g.RecordSize;
        foreach (var (lcn, clusters) in runs)
        {
            var runBytes = clusters * g.ClusterSize;
            if (byteOffset < runBytes)
            {
                return lcn < 0 ? throw new InvalidDataException("MFT record in a sparse run") : (lcn * g.ClusterSize) + byteOffset;
            }

            byteOffset -= runBytes;
        }

        throw new InvalidDataException($"MFT record {record} is outside the known extents");
    }

    private static byte[] ReadAttributeContent(VolumeReader volume, Geometry g, ReadOnlySpan<byte> attr)
    {
        if (attr[8] == 0)
        {
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(attr[0x10..]);
            int offset = BinaryPrimitives.ReadUInt16LittleEndian(attr[0x14..]);
            return attr.Slice(offset, length).ToArray();
        }

        var size = BinaryPrimitives.ReadInt64LittleEndian(attr[0x30..]);
        var result = new byte[size];
        var written = 0L;
        foreach (var (lcn, clusters) in DecodeRuns(attr, BinaryPrimitives.ReadUInt16LittleEndian(attr[0x20..])))
        {
            var bytes = (int)Math.Min(clusters * g.ClusterSize, size - written);
            if (bytes <= 0)
            {
                break;
            }

            if (lcn >= 0)
            {
                volume.ReadExact(lcn * g.ClusterSize, bytes).CopyTo(result, written);
            }

            written += bytes;
        }

        return result;
    }

    internal static List<(long Lcn, long Clusters)> DecodeRuns(ReadOnlySpan<byte> attr, int start)
    {
        var runs = new List<(long, long)>();
        long lcn = 0;
        var p = start;
        while (p < attr.Length && attr[p] != 0)
        {
            var header = attr[p++];
            int lengthSize = header & 0x0F, offsetSize = header >> 4;
            if (lengthSize == 0 || p + lengthSize + offsetSize > attr.Length)
            {
                break;
            }

            long length = 0;
            for (var i = 0; i < lengthSize; i++)
            {
                length |= (long)attr[p + i] << (8 * i);
            }

            p += lengthSize;
            if (offsetSize == 0)
            {
                runs.Add((-1, length)); // sparse run
                continue;
            }

            long delta = 0;
            for (var i = 0; i < offsetSize; i++)
            {
                delta |= (long)attr[p + i] << (8 * i);
            }

            if ((attr[p + offsetSize - 1] & 0x80) != 0)
            {
                delta |= -1L << (8 * offsetSize); // sign-extend
            }

            p += offsetSize;
            lcn += delta;
            runs.Add((lcn, length));
        }

        return runs;
    }

    /// <summary>Applies the update sequence array (the per-sector "fixup"). False if the record is torn.</summary>
    internal static bool ApplyFixup(Span<byte> record)
    {
        if (record.Length < 48 || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0x454C4946) // "FILE"
        {
            return false;
        }

        int usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        int usaCount = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        if (usaCount < 2 || usaOffset + (usaCount * 2) > record.Length)
        {
            return false;
        }

        var stride = record.Length / (usaCount - 1);
        var usn = BinaryPrimitives.ReadUInt16LittleEndian(record[usaOffset..]);
        for (var i = 1; i < usaCount; i++)
        {
            var pos = (i * stride) - 2;
            if (BinaryPrimitives.ReadUInt16LittleEndian(record[pos..]) != usn)
            {
                return false;
            }

            record[pos] = record[usaOffset + (i * 2)];
            record[pos + 1] = record[usaOffset + (i * 2) + 1];
        }

        return true;
    }

    private readonly record struct AttributeInfo(uint Type, int Offset, int Length, bool NonResident, int NameLength);

    private static List<AttributeInfo> Attributes(byte[] record)
    {
        var list = new List<AttributeInfo>();
        var span = record.AsSpan();
        int p = BinaryPrimitives.ReadUInt16LittleEndian(span[0x14..]);
        while (p + 16 <= span.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(span[p..]);
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(span[(p + 4)..]);
            if (type == AttrEnd || length <= 0 || p + length > span.Length)
            {
                break;
            }

            list.Add(new AttributeInfo(type, p, length, span[p + 8] != 0, span[p + 9]));
            p += length;
        }

        return list;
    }

    /// <summary>Per-record facts gathered in the single MFT pass, stored in flat arrays.</summary>
    private sealed class RecordTable(int records, long largeFileThreshold)
    {
        private readonly byte[] _flags = new byte[records];
        private readonly int[] _attributes = new int[records];
        private readonly long[] _modified = new long[records];
        private readonly long[] _size = new long[records];
        private readonly int[] _parent = CreateFilled(records, -1);
        private readonly string?[] _name = new string?[records];
        private readonly Dictionary<int, List<(int Parent, string? Name)>> _extraLinks = [];
        private readonly Dictionary<int, uint> _reparseTag = [];
        private readonly List<(int Parent, string? Name)> _links = [];

        public long Directories { get; private set; }

        private static int[] CreateFilled(int n, int value)
        {
            var a = new int[n];
            Array.Fill(a, value);
            return a;
        }

        public void Parse(Span<byte> record, int index)
        {
            if (!ApplyFixup(record))
            {
                return;
            }

            var flags = BinaryPrimitives.ReadUInt16LittleEndian(record[0x16..]);
            if ((flags & 1) == 0)
            {
                return; // not in use
            }

            var baseRef = (long)(BinaryPrimitives.ReadUInt64LittleEndian(record[0x20..]) & RefMask);
            var target = baseRef != 0 && baseRef < records ? (int)baseRef : index;
            var isBase = target == index;
            if (isBase)
            {
                _flags[index] |= FlagInUse;
                if ((flags & 2) != 0)
                {
                    _flags[index] |= FlagDirectory;
                    Directories++;
                }
            }

            _links.Clear();
            int p = BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);
            while (p + 16 <= record.Length)
            {
                var type = BinaryPrimitives.ReadUInt32LittleEndian(record[p..]);
                var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[(p + 4)..]);
                if (type == AttrEnd || length < 16 || p + length > record.Length)
                {
                    break;
                }

                var attr = record.Slice(p, length);
                var nonResident = attr[8] != 0;
                var nameLength = attr[9];
                switch (type)
                {
                    case AttrStandardInformation when !nonResident && isBase:
                    {
                        var c = Content(attr);
                        if (c.Length >= 0x24)
                        {
                            _modified[index] = BinaryPrimitives.ReadInt64LittleEndian(c[0x08..]);
                            _attributes[index] = BinaryPrimitives.ReadInt32LittleEndian(c[0x20..]);
                        }

                        break;
                    }

                    case AttrAttributeList when isBase:
                        _flags[index] |= FlagAttributeList;
                        break;

                    case AttrFileName when !nonResident:
                    {
                        var c = Content(attr);
                        if (c.Length < 0x42)
                        {
                            break;
                        }

                        var nameChars = c[0x40];
                        var ns = c[0x41];
                        if (ns == 2 || c.Length < 0x42 + (nameChars * 2))
                        {
                            break; // DOS 8.3 alias: the long name is stored separately
                        }

                        var parent = (long)(BinaryPrimitives.ReadUInt64LittleEndian(c) & RefMask);
                        var name = Encoding.Unicode.GetString(c.Slice(0x42, nameChars * 2));
                        _links.Add(((int)Math.Min(parent, int.MaxValue), name));
                        break;
                    }

                    case AttrData when nameLength == 0:
                        if (!nonResident)
                        {
                            _size[target] = BinaryPrimitives.ReadUInt32LittleEndian(attr[0x10..]);
                        }
                        else if (BinaryPrimitives.ReadInt64LittleEndian(attr[0x10..]) == 0)
                        {
                            _size[target] = BinaryPrimitives.ReadInt64LittleEndian(attr[0x30..]);
                        }

                        break;

                    case AttrReparsePoint when !nonResident:
                    {
                        var c = Content(attr);
                        if (c.Length >= 4)
                        {
                            _reparseTag[target] = BinaryPrimitives.ReadUInt32LittleEndian(c);
                        }

                        break;
                    }
                }

                p += length;
            }

            if (_links.Count == 0)
            {
                return;
            }

            // Names are kept for folders, for large files and for files whose size may arrive
            // later from an extension record; other file names are never needed.
            var keepNames = (_flags[target] & (FlagDirectory | FlagAttributeList)) != 0 || _size[target] >= largeFileThreshold;
            foreach (var (parent, name) in _links)
            {
                if (_parent[target] < 0)
                {
                    _parent[target] = parent;
                    _name[target] = keepNames ? name : null;
                }
                else
                {
                    if (!_extraLinks.TryGetValue(target, out var extra))
                    {
                        _extraLinks[target] = extra = [];
                    }

                    extra.Add((parent, keepNames ? name : null));
                }
            }
        }

        private static ReadOnlySpan<byte> Content(ReadOnlySpan<byte> attr)
        {
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(attr[0x10..]);
            int offset = BinaryPrimitives.ReadUInt16LittleEndian(attr[0x14..]);
            return offset + length <= attr.Length ? attr.Slice(offset, length) : [];
        }

        private bool IsDirectory(int r) => (_flags[r] & (FlagInUse | FlagDirectory)) == (FlagInUse | FlagDirectory);

        /// <summary>
        /// Reparse-point folders (junctions, symlinks, mount points) are skipped like the walker
        /// does. Cloud-file placeholders (OneDrive) are traversed: Windows presents them to
        /// applications as normal folders.
        /// </summary>
        private bool IsSkippedReparse(int r)
        {
            if ((_attributes[r] & (int)FileAttributes.ReparsePoint) == 0)
            {
                return false;
            }

            return !_reparseTag.TryGetValue(r, out var tag) || (tag & 0xFFFF0FFF) != 0x9000001A;
        }

        public ScanTree BuildTree(string displayRoot, IReadOnlyList<string> components)
        {
            // Child lists of directories (first-child / next-sibling, ascending record order).
            var firstChild = CreateFilled(records, -1);
            var nextSibling = CreateFilled(records, -1);
            for (var r = records - 1; r >= FirstUserRecord; r--)
            {
                if (IsDirectory(r) && _parent[r] >= 0 && _parent[r] < records && _parent[r] != r)
                {
                    nextSibling[r] = firstChild[_parent[r]];
                    firstChild[_parent[r]] = r;
                }
            }

            // Resolve the scanned folder from the volume root, ignoring case like Windows does.
            var scope = RootRecord;
            foreach (var component in components)
            {
                var found = -1;
                for (var c = firstChild[scope]; c >= 0; c = nextSibling[c])
                {
                    if (string.Equals(_name[c], component, StringComparison.OrdinalIgnoreCase))
                    {
                        found = c;
                        break;
                    }
                }

                scope = found >= 0 ? found : throw new DirectoryNotFoundException(displayRoot);
            }

            // Breadth-first: parents get smaller tree indexes than their children.
            var tree = new ScanTree(displayRoot);
            var node = CreateFilled(records, -1);
            node[scope] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(scope);
            while (queue.Count > 0)
            {
                var r = queue.Dequeue();
                for (var c = firstChild[r]; c >= 0; c = nextSibling[c])
                {
                    if (IsSkippedReparse(c))
                    {
                        continue;
                    }

                    var index = tree.Add(node[r], _name[c] ?? "?");
                    if (r == RootRecord && string.Equals(_name[c], "System Volume Information", StringComparison.OrdinalIgnoreCase))
                    {
                        // Unreadable even for administrators when enumerating: counted, not entered.
                        tree.DeniedDirectories++;
                        continue;
                    }

                    node[c] = index;
                    queue.Enqueue(c);
                }
            }

            // Files: every hard link inside the scanned subtree counts, as when enumerating.
            long files = 0, cloud = 0;
            for (var r = FirstUserRecord; r < records; r++)
            {
                if ((_flags[r] & (FlagInUse | FlagDirectory)) != FlagInUse || _parent[r] < 0)
                {
                    continue;
                }

                Account(tree, node, r, _parent[r], _name[r], ref files, ref cloud);
                if (_extraLinks.TryGetValue(r, out var extra))
                {
                    foreach (var (parent, name) in extra)
                    {
                        Account(tree, node, r, parent, name, ref files, ref cloud);
                    }
                }
            }

            tree.Files = files;
            tree.CloudOnlyBytes = cloud;
            return tree;
        }

        private void Account(ScanTree tree, int[] node, int r, int parent, string? name, ref long files, ref long cloud)
        {
            if (parent < 0 || parent >= records || node[parent] < 0)
            {
                return;
            }

            files++;
            var size = _size[r];
            if ((_attributes[r] & ParallelWalker.CloudOnlyMask) != 0)
            {
                cloud += size;
                return;
            }

            tree.AddOwnBytes(node[parent], size);
            if (size >= largeFileThreshold)
            {
                var path = tree.PathOf(node[parent]) + Path.DirectorySeparatorChar + (name ?? "?");
                tree.LargeFiles.Add(new LargeFile(path, size, DateTime.FromFileTime(Math.Max(0, _modified[r]))));
            }
        }
    }
}
