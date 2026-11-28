using System.Numerics;

namespace MicaKoma.Views;

// Fenwick tree of page heights including the gap below each page, in 100% coordinates.
internal sealed class PageOffsets
{
    private readonly List<double> tree = [0];
    public int Count => tree.Count;
    public double this[int index]
    {
        get
        {
            double sum = 0;
            for (; index > 0; index -= index & -index) sum += tree[index];
            return sum;
        }
    }
    public void Clear() { tree.Clear(); tree.Add(0); }
    public void Append(double span)
    {
        int i = Count;
        tree.Add(span + (this[i - 1] - this[i - (i & -i)]));
    }
    public void Adjust(int page, double delta)
    {
        for (int i = page + 1; i < Count; i += i & -i) tree[i] += delta;
    }
    public int PageAt(double offset)
    {
        int index = 0;
        for (int step = 1 << BitOperations.Log2((uint)(Count - 1)); step > 0; step >>= 1)
        {
            int next = index + step;
            if (next >= Count || tree[next] > offset) continue;
            index = next;
            offset -= tree[next];
        }
        return Math.Min(index, Count - 2);
    }
}
