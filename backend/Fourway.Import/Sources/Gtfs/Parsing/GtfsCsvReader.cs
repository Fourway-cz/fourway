using System.Text;

namespace Fourway.Import.Sources.Gtfs.Parsing;

/// <summary>
/// Čtečka standardního CSV formátu GTFS (oddělovač čárka, UTF-8,
/// uvozovky s escapováním <c>""</c>). Na rozdíl od JDF readeru
/// neočekává středníky ani jiné kódování.
/// </summary>
public static class GtfsCsvReader
{
    public static IEnumerable<IReadOnlyList<string>> ReadRecords(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);

        string? line;
        var record = new List<string>(16);
        var field = new StringBuilder(64);
        var inQuotes = false;
        var hasContent = false;

        while ((line = reader.ReadLine()) is not null)
        {
            hasContent = true;
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];

                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(ch);
                    }

                    continue;
                }

                if (ch == '"' && field.Length == 0)
                {
                    inQuotes = true;
                    continue;
                }

                if (ch == ',')
                {
                    record.Add(field.ToString());
                    field.Clear();
                    continue;
                }

                field.Append(ch);
            }

            if (inQuotes)
            {
                // Pole s uvozovkami může přesahovat řádek — pokračujeme.
                field.Append('\n');
                continue;
            }

            record.Add(field.ToString());
            field.Clear();
            yield return record.ToArray();
            record.Clear();
        }

        if (hasContent && (record.Count > 0 || field.Length > 0))
        {
            record.Add(field.ToString());
            yield return record.ToArray();
        }
    }

    /// <summary>
    /// Přečte CSV soubor s hlavičkou a vrátí řádky jako mapování
    /// název sloupce -> hodnota. Prázdné buňky chybí v mapování.
    /// </summary>
    public static IEnumerable<Dictionary<string, string>> ReadRows(Stream stream)
    {
        var enumerator = ReadRecords(stream).GetEnumerator();
        if (!enumerator.MoveNext())
        {
            yield break;
        }

        var header = enumerator.Current;
        while (enumerator.MoveNext())
        {
            var fields = enumerator.Current;
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Count && i < fields.Count; i++)
            {
                var value = fields[i];
                if (!string.IsNullOrWhiteSpace(value))
                {
                    row[header[i]] = value;
                }
            }

            yield return row;
        }
    }
}
