namespace FinSight.SharedKernel.Text;

public static class JavaHashMapOrder
{
    public static int StringHashCode(string value)
    {
        var hash = 0;
        foreach (var c in value)
        {
            hash = unchecked((31 * hash) + c);
        }
        return hash;
    }

    public static List<string> Order(IEnumerable<string> keysInInsertionOrder)
    {
        var keys = keysInInsertionOrder.ToList();
        var capacity = 16;
        for (var size = 1; size <= keys.Count; size++)
        {
            if (size > capacity * 3 / 4)
            {
                capacity *= 2;
            }
        }
        return [.. keys
            .Select((key, index) => (key, index, bucket: Spread(StringHashCode(key)) & (capacity - 1)))
            .OrderBy(x => x.bucket)
            .ThenBy(x => x.index)
            .Select(x => x.key)];
    }

    private static int Spread(int hash) => hash ^ (int)((uint)hash >> 16);
}
