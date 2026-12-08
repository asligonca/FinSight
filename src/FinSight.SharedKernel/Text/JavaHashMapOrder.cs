namespace FinSight.SharedKernel.Text;

// Java HashMap yineleme sırası taklidi. Java'da @Valid hataları Collectors.groupingBy ile HashMap'e toplanır; JSON'daki
// "errors" alanı bu haritanın SIRASIYLA yazılır (alan adlarının hash'ine bağlı, bildirim sırası DEĞİL). Çıktı birebir olsun diye
// aynı sıra üretilir: String.hashCode, HashMap.hash (h ^ h>>>16), 16 kovalı tablo, 0.75 doluluk eşiğinde ikiye katlanma,
// kova içinde ekleme sırası (bölünmede göreli sıra korunur). Ağaçlaşma (kovada >= 8 öğe) bu boyutta gerçekçi değil.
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

    // Anahtarlar HashMap'e verilen sırayla (tekrarsız) gelir; HashMap'in yineleme sırasıyla döner
    public static List<string> Order(IEnumerable<string> keysInInsertionOrder)
    {
        var keys = keysInInsertionOrder.ToList();
        var capacity = 16;
        // put sırasında size > threshold olunca tablo ikiye katlanır (threshold = capacity * 0.75)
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
