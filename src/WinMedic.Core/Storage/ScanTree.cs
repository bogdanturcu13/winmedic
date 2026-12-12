namespace WinMedic.Core.Storage;

/// <summary>
/// Flat, allocation-light representation of a scanned folder tree, shared by every scan engine
/// (parallel walker and NTFS MFT reader). Directories are stored in breadth-first order, so a
/// parent always has a smaller index than its children: totals can then be summed bottom-up in
/// a single backwards pass, without dictionaries or path strings.
/// </summary>
internal sealed class ScanTree
{
    private readonly List<int> _parent = [];
    private readonly List<string> _name = [];
    private readonly List<long> _own = [];

    public ScanTree(string root)
    {
        Root = Path.GetFullPath(root);
        RootTrimmed = Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        Add(-1, string.Empty);
    }

    public string Root { get; }

    /// <summary>The root without trailing separators: folder paths are built as RootTrimmed + sep + names.</summary>
    public string RootTrimmed { get; }

    public int Count => _parent.Count;

    public List<LargeFile> LargeFiles { get; } = [];

    public long Files { get; set; }

    public long DeniedDirectories { get; set; }

    public long CloudOnlyBytes { get; set; }

    /// <summary>Adds a directory; <paramref name="parent"/> must already exist. Returns its index.</summary>
    public int Add(int parent, string name)
    {
        _parent.Add(parent);
        _name.Add(name);
        _own.Add(0);
        return _parent.Count - 1;
    }

    public void SetOwnBytes(int index, long bytes) => _own[index] = bytes;

    public void AddOwnBytes(int index, long bytes) => _own[index] += bytes;

    public int ParentOf(int index) => _parent[index];

    /// <summary>
    /// Path of a directory, built on demand, used as a prefix for file paths (the root returns
    /// <see cref="RootTrimmed"/>, so "C:" + "\" + name gives "C:\name").
    /// </summary>
    public string PathOf(int index)
    {
        if (index == 0)
        {
            return RootTrimmed;
        }

        var parts = new Stack<string>();
        for (var i = index; i > 0; i = _parent[i])
        {
            parts.Push(_name[i]);
        }

        return RootTrimmed + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, parts);
    }

    /// <summary>
    /// Computes subtree totals and returns folders between depth 1 and <paramref name="maxDepth"/>
    /// whose total is above zero: exactly what the original dictionary-based scanner reported.
    /// </summary>
    public ScanResult ToResult(int maxDepth, TimeSpan elapsed, string engine)
    {
        var n = _parent.Count;
        var total = new long[n];
        var depth = new int[n];
        long sum = 0;
        for (var i = 0; i < n; i++)
        {
            total[i] = _own[i];
            sum += _own[i];
            depth[i] = i == 0 ? 0 : depth[_parent[i]] + 1;
        }

        // Children always come after their parent: one backwards pass accumulates every subtree.
        for (var i = n - 1; i > 0; i--)
        {
            total[_parent[i]] += total[i];
        }

        var folders = new List<FolderSize>();
        if (maxDepth > 0)
        {
            var paths = new string?[n];
            paths[0] = RootTrimmed;
            for (var i = 1; i < n; i++)
            {
                if (depth[i] > maxDepth)
                {
                    continue;
                }

                paths[i] = paths[_parent[i]] + Path.DirectorySeparatorChar + _name[i];
                if (total[i] > 0)
                {
                    folders.Add(new FolderSize(paths[i]!, depth[i], total[i]));
                }
            }
        }

        LargeFiles.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        return new ScanResult(Root, folders, LargeFiles, sum, Files, n, DeniedDirectories, CloudOnlyBytes, elapsed) { Engine = engine };
    }
}
