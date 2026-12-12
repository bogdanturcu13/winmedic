namespace WinMedic.Core.Storage;

public readonly record struct TreemapRect(double X, double Y, double Width, double Height);

/// <summary>
/// Squarified treemap layout (Bruls, Huizing and van Wijk, 2000): rectangles with areas proportional to the sizes,
/// kept as close to squares as possible so they are easy to compare and click.
/// </summary>
public static class Treemap
{
    /// <summary>
    /// Lays out <paramref name="sizes"/> (any order) in the given area. Returns one rectangle per size, in the same
    /// order. Zero or negative sizes get an empty rectangle.
    /// </summary>
    public static IReadOnlyList<TreemapRect> Layout(IReadOnlyList<long> sizes, double width, double height)
    {
        var result = new TreemapRect[sizes.Count];
        var total = sizes.Where(s => s > 0).Sum(s => (double)s);
        if (total <= 0 || width <= 0 || height <= 0)
        {
            return result;
        }

        // Areas in the order of decreasing size, which the algorithm needs.
        var scale = width * height / total;
        var order = Enumerable.Range(0, sizes.Count).Where(i => sizes[i] > 0).OrderByDescending(i => sizes[i]).ToList();
        var x = 0d;
        var y = 0d;
        var w = width;
        var h = height;
        var row = new List<int>();
        var rowArea = 0d;
        var k = 0;
        while (k < order.Count)
        {
            var area = sizes[order[k]] * scale;
            var side = Math.Min(w, h);
            if (row.Count == 0 || Worst(row, rowArea, side, sizes, scale) >= Worst(row, rowArea + area, side, sizes, scale, area))
            {
                row.Add(order[k]);
                rowArea += area;
                k++;
                continue;
            }

            Place(row, rowArea, ref x, ref y, ref w, ref h, sizes, scale, result);
            row.Clear();
            rowArea = 0;
        }

        if (row.Count > 0)
        {
            Place(row, rowArea, ref x, ref y, ref w, ref h, sizes, scale, result);
        }

        return result;
    }

    /// <summary>The worst aspect ratio of a row if laid along a side of length <paramref name="side"/>.</summary>
    private static double Worst(List<int> row, double rowArea, double side, IReadOnlyList<long> sizes, double scale, double extra = -1)
    {
        var max = extra;
        var min = extra < 0 ? double.MaxValue : extra;
        foreach (var i in row)
        {
            var a = sizes[i] * scale;
            max = Math.Max(max, a);
            min = Math.Min(min, a);
        }

        var s2 = side * side;
        var r2 = rowArea * rowArea;
        return Math.Max(s2 * max / r2, r2 / (s2 * min));
    }

    private static void Place(List<int> row, double rowArea, ref double x, ref double y, ref double w, ref double h,
        IReadOnlyList<long> sizes, double scale, TreemapRect[] result)
    {
        if (w >= h)
        {
            // A column on the left side.
            var colWidth = rowArea / h;
            var cy = y;
            foreach (var i in row)
            {
                var rh = sizes[i] * scale / colWidth;
                result[i] = new TreemapRect(x, cy, colWidth, rh);
                cy += rh;
            }

            x += colWidth;
            w -= colWidth;
        }
        else
        {
            // A row along the top.
            var rowHeight = rowArea / w;
            var cx = x;
            foreach (var i in row)
            {
                var rw = sizes[i] * scale / rowHeight;
                result[i] = new TreemapRect(cx, y, rw, rowHeight);
                cx += rw;
            }

            y += rowHeight;
            h -= rowHeight;
        }

        w = Math.Max(w, 0);
        h = Math.Max(h, 0);
    }
}
