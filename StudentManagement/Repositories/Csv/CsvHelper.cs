using System.Text;

namespace StudentManagement.Repositories.Csv;

/// <summary>
/// [SRP] Tiện ích đọc/ghi định dạng CSV chuẩn RFC 4180 (hỗ trợ dấu phẩy, ngoặc kép và tiếng Việt UTF-8 BOM cho Excel).
/// </summary>
public static class CsvHelper
{
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }

    public static string ToCsvLine(params string?[] fields) =>
        string.Join(",", fields.Select(Escape));

    public static List<string[]> ReadAllRows(string filePath)
    {
        var rows = new List<string[]>();
        if (!File.Exists(filePath)) return rows;

        var content = File.ReadAllText(filePath, Utf8WithBom);
        if (string.IsNullOrWhiteSpace(content)) return rows;

        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    currentRow.Add(currentField.ToString());
                    currentField.Clear();
                }
                else if (c == '\r')
                {
                    if (i + 1 < content.Length && content[i + 1] == '\n') i++;
                    currentRow.Add(currentField.ToString());
                    currentField.Clear();
                    rows.Add(currentRow.ToArray());
                    currentRow.Clear();
                }
                else if (c == '\n')
                {
                    currentRow.Add(currentField.ToString());
                    currentField.Clear();
                    rows.Add(currentRow.ToArray());
                    currentRow.Clear();
                }
                else
                {
                    currentField.Append(c);
                }
            }
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString());
            rows.Add(currentRow.ToArray());
        }

        // Bỏ dòng tiêu đề (Header) nếu có
        if (rows.Count > 0)
        {
            rows.RemoveAt(0);
        }

        return rows;
    }

    public static void WriteAllRows(string filePath, string[] headers, IEnumerable<string[]> rows)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var sb = new StringBuilder();
        sb.AppendLine(ToCsvLine(headers));
        foreach (var row in rows)
        {
            sb.AppendLine(ToCsvLine(row));
        }

        File.WriteAllText(filePath, sb.ToString(), Utf8WithBom);
    }
}
