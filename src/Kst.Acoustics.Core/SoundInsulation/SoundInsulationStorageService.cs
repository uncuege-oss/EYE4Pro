using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.SoundInsulation;

/// <summary>Stores wall assemblies as JSON and exchanges material data as semicolon-separated CSV.</summary>
public static class SoundInsulationStorageService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    // Preserve the first eight columns from the original material CSV format.
    private static readonly int[] CsvFieldOrder =
        [0, 1, 2, 3, 4, 5, 7, 8, 6, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19];

    public static string SerializeAssemblies(List<WallAssembly> assemblies) =>
        JsonSerializer.Serialize(assemblies, Options);

    public static List<WallAssembly>? DeserializeAssemblies(string json) =>
        JsonSerializer.Deserialize<List<WallAssembly>>(json, Options);

    public static void SaveToFile(List<WallAssembly> assemblies, string filePath) =>
        GuvenliDosyaYazmaServisi.Yaz(filePath, SerializeAssemblies(assemblies));

    public static List<WallAssembly> LoadFromFile(string filePath) =>
        File.Exists(filePath) ? DeserializeAssemblies(File.ReadAllText(filePath)) ?? [] : [];

    public static void ExportMaterialsToCsv(List<SoundInsulationMaterial> materials, string filePath)
    {
        using var writer = new StreamWriter(filePath);
        writer.WriteLine(string.Join(";", CsvFieldOrder.Select(field => SoundInsulationMaterialExchange.FieldNames[field])));

        foreach (var material in materials)
        {
            var values = SoundInsulationMaterialExchange.Values(material);
            writer.WriteLine(string.Join(";", CsvFieldOrder.Select(field => EscapeCsv(
                Convert.ToString(values[field], CultureInfo.InvariantCulture) ?? ""))));
        }
    }

    public static List<SoundInsulationMaterial> ImportMaterialsFromCsv(string filePath) =>
        File.Exists(filePath) ? ImportMaterialsFromCsvDetailed(filePath).Rows.Select(row => row.Material).ToList() : [];

    public static SoundInsulationMaterialImportResult ImportMaterialsFromCsvDetailed(string filePath)
    {
        var records = SplitCsvRecords(File.ReadAllText(filePath));
        var rows = new List<SoundInsulationMaterialImportRow>();
        var warnings = new List<string>();
        var header = records.FindIndex(record => record.Cells.Any(cell => !string.IsNullOrWhiteSpace(cell)));
        if (header < 0) return new(rows, ["Malzeme başlıkları bulunamadı."]);
        int[] columns;
        string summary;
        try { (columns, summary) = SoundInsulationMaterialExchange.MapHeaders(records[header].Cells); }
        catch (InvalidDataException ex) { return new(rows, [ex.Message]); }
        foreach (var (rowNumber, cells) in records.Skip(header + 1))
        {
            if (cells.All(string.IsNullOrWhiteSpace))
                continue;

            if (cells.Length != records[header].Cells.Length)
            {
                warnings.Add($"Satır {rowNumber} · Sütun sayısı başlıklarla uyuşmuyor.");
                continue;
            }

            try
            {
                var material = SoundInsulationMaterialExchange.Parse(field => columns[field] >= 0 ? cells[columns[field]] : "", "Literature");
                rows.Add(new SoundInsulationMaterialImportRow(rowNumber, material));
            }
            catch (InvalidDataException ex)
            {
                warnings.Add($"Satır {rowNumber} · {ex.Message}");
            }
        }

        return new SoundInsulationMaterialImportResult(rows, warnings) { ColumnSummary = summary };
    }

    private static string EscapeCsv(string value)
    {
        if (!value.Contains(';') && !value.Contains('"') && !value.Contains('\n') && !value.Contains('\r'))
            return value;

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static List<(int RowNumber, string[] Cells)> SplitCsvRecords(string content)
    {
        var records = new List<(int RowNumber, string[] Cells)>();
        var values = new List<string>();
        var current = new StringBuilder();
        int rowStart = 1;
        int lineNumber = 1;
        bool inQuotes = false;

        for (int i = 0; i < content.Length; i++)
        {
            char ch = content[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < content.Length && content[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == ';' && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else if (ch is '\r' or '\n')
            {
                bool crlf = ch == '\r' && i + 1 < content.Length && content[i + 1] == '\n';
                lineNumber++;
                if (inQuotes)
                {
                    current.Append(ch);
                    if (crlf)
                        current.Append(content[i + 1]);
                }
                else
                {
                    values.Add(current.ToString());
                    records.Add((rowStart, values.ToArray()));
                    values.Clear();
                    current.Clear();
                    rowStart = lineNumber;
                }

                if (crlf)
                    i++;
            }
            else
            {
                current.Append(ch);
            }
        }

        if (inQuotes)
            throw new InvalidDataException($"CSV satırı {rowStart} içinde kapatılmamış tırnak bulunuyor.");

        if (current.Length > 0 || values.Count > 0)
        {
            values.Add(current.ToString());
            records.Add((rowStart, values.ToArray()));
        }

        return records;
    }
}
