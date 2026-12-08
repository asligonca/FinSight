using System.Text;

namespace FinSight.SharedKernel.Migrations;

// Flyway SQL migration checksum'ı (flyway-core ChecksumCalculator): dosya UTF-8 okunur, java.io.BufferedReader.readLine ile
// satırlara bölünür (\n, \r, \r\n), ilk satırın başındaki BOM atılır, her satırın UTF-8 baytı (satır sonu HARİÇ) CRC32'ye
// beslenir; sonuç işaretli 32 bit tam sayıdır. Böylece Java uygulamasının flyway_schema_history kayıtları ile uyumlu kalırız:
// satır sonu (CRLF/LF) farkı checksum'ı değiştirmez, içerik farkı değiştirir.
public static class FlywayChecksum
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }

    public static int Compute(ReadOnlySpan<byte> fileContent)
    {
        // Java InputStreamReader(UTF-8): geçersiz bayt U+FFFD olur; .NET UTF8 çözücüsü de aynı davranır.
        var text = new UTF8Encoding(false, false).GetString(fileContent);
        return Compute(text);
    }

    public static int Compute(string text)
    {
        var crc = 0xFFFFFFFFu;
        var first = true;
        var i = 0;
        while (i <= text.Length)
        {
            // BufferedReader.readLine: satır sonuna kadar oku
            var start = i;
            while (i < text.Length && text[i] != '\n' && text[i] != '\r')
            {
                i++;
            }

            // Son satır sonu sonrası boş kalan kuyruk satır sayılmaz (readLine null döner)
            if (i == text.Length && start == text.Length)
            {
                break;
            }

            var line = text.AsSpan(start, i - start);
            if (first)
            {
                // Flyway BomStripper: yalnızca ilk satırın başı
                if (line.Length > 0 && line[0] == '﻿')
                {
                    line = line[1..];
                }
                first = false;
            }

            var bytes = Encoding.UTF8.GetBytes(line.ToString());
            foreach (var b in bytes)
            {
                crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }

            if (i == text.Length)
            {
                break;
            }
            // \r\n tek satır sonu
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }
            i++;
        }
        return unchecked((int)(crc ^ 0xFFFFFFFFu));
    }
}
