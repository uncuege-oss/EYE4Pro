using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Kst.Acoustics.Core.SoundInsulation;

public sealed record SoundInsulationLibraryReadResult(List<SoundInsulationMaterial> Materials, string? Warning);
public sealed record SoundInsulationMaterialImportRow(int RowNumber, SoundInsulationMaterial Material);
public sealed record SoundInsulationMaterialImportResult(
    IReadOnlyList<SoundInsulationMaterialImportRow> Rows, IReadOnlyList<string> Warnings)
{
    public string Sheet { get; init; } = "CSV";
    public string ColumnSummary { get; init; } = "";
}

internal static class SoundInsulationMaterialExchange
{
    // These positions match the original 18-column Excel template. New properties are appended.
    public static readonly string[] FieldNames =
    [
        "Id", "Name", "Category", "SubCategory", "Density", "YoungModulus", "PoissonRatio", "LossFactor",
        "FlowResistivity", "Porosity", "Tortuosity", "DynamicStiffness", "Manufacturer", "Source",
        "Reliability", "Reference", "Note", "IsFavorite", "ViscousLengthUm", "ThermalLengthUm"
    ];

    internal static readonly string[] UnitHeaders =
    [
        "Id", "Name", "Category", "SubCategory", "Density (kg/m3)", "YoungModulus (Pa)", "PoissonRatio",
        "LossFactor", "FlowResistivity (Pa·s/m²)", "Porosity", "Tortuosity", "DynamicStiffness (MN/m3, bilgi)",
        "Manufacturer", "Source", "Reliability", "Reference", "Note", "IsFavorite (TRUE/FALSE)",
        "ViscousLengthUm (µm)", "ThermalLengthUm (µm)"
    ];

    internal static (int[] Columns, string Summary) MapHeaders(IReadOnlyList<string> headers)
    {
        var columns = Enumerable.Repeat(-1, FieldNames.Length).ToArray();
        var issues = new List<string>();
        var mapped = new List<string>();
        for (int column = 0; column < headers.Count; column++)
        {
            var header = headers[column].Trim().TrimStart('\uFEFF');
            if (header.Length == 0) continue;
            int field = Array.FindIndex(FieldNames, name => name.Equals(header, StringComparison.OrdinalIgnoreCase));
            if (field < 0)
                field = Array.FindIndex(UnitHeaders, name => NormalizeHeader(name).Equals(NormalizeHeader(header), StringComparison.OrdinalIgnoreCase));
            if (field < 0) issues.Add($"Tanınmayan başlık veya birim: {header}");
            else if (columns[field] >= 0) issues.Add($"Yinelenen başlık: {header}");
            else
            {
                columns[field] = column;
                mapped.Add($"{column + 1}. {UnitHeaders[field]}");
            }
        }
        // All previous 8-column CSV and 18-column XLSX templates include these fields.
        foreach (int field in new[] { 0, 1, 2, 4, 5, 7, 8 })
            if (columns[field] < 0) issues.Add($"Eksik başlık: {FieldNames[field]}");
        if (issues.Count != 0) throw new InvalidDataException(string.Join(" · ", issues));
        return (columns, string.Join("  |  ", mapped));
    }

    private static string NormalizeHeader(string text) => text.Replace(" ", "").Replace("³", "3").Replace("²", "2")
        .Replace("μ", "µ").Replace("·", ".").Replace(",bilgi)", ")", StringComparison.OrdinalIgnoreCase);

    public static object[] Values(SoundInsulationMaterial material) =>
    [
        material.Id, material.Name, material.Category, material.SubCategory, material.Density,
        material.YoungModulus, material.PoissonRatio, material.LossFactor, material.FlowResistivity,
        material.Porosity, material.Tortuosity, material.DynamicStiffness, material.Manufacturer,
        material.Source, material.Reliability, material.Reference, material.Note, material.IsFavorite,
        material.ViscousLengthUm, material.ThermalLengthUm
    ];

    public static SoundInsulationMaterial Parse(Func<int, string> read, string defaultSource)
    {
        string id = read(0).Trim();
        string name = read(1);
        string category = read(2).Trim();
        if (id.Length == 0 || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("Malzeme kimliği ve adı girilmelidir.");

        double density = Number(4, 0, value => value >= 0);
        if (category is not ("Boşluk" or "Dolgu") && density <= 0)
            throw new InvalidDataException("Masif katmanın yoğunluğu pozitif olmalıdır.");

        return new SoundInsulationMaterial
        {
            Id = id,
            Name = name,
            Category = category,
            SubCategory = read(3),
            Density = density,
            YoungModulus = Number(5, 0, value => value >= 0),
            PoissonRatio = Number(6, 0.3, value => value is > -1 and < 0.5),
            LossFactor = Number(7, 0.01, value => value >= 0),
            FlowResistivity = Number(8, 0, value => value >= 0),
            Porosity = Number(9, 0.99, value => value is > 0 and <= 1),
            Tortuosity = Number(10, 1, value => value >= 1),
            DynamicStiffness = Number(11, 0, value => value >= 0),
            Manufacturer = read(12),
            Source = TextOrDefault(13, defaultSource),
            Reliability = TextOrDefault(14, "Orta"),
            Reference = read(15),
            Note = read(16),
            IsFavorite = Favorite(),
            ViscousLengthUm = Number(18, 0, value => value >= 0),
            ThermalLengthUm = Number(19, 0, value => value >= 0)
        };

        string TextOrDefault(int field, string fallback)
        {
            string text = read(field);
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        double Number(int field, double fallback, Func<double, bool> valid)
        {
            string text = read(field);
            if (string.IsNullOrWhiteSpace(text))
                return fallback;

            if ((!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                 !double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) ||
                !double.IsFinite(value) || !valid(value))
            {
                throw new InvalidDataException($"{FieldNames[field]} alanındaki sayı geçersiz.");
            }

            return value;
        }

        bool Favorite()
        {
            string text = read(17);
            if (string.IsNullOrWhiteSpace(text))
                return false;

            if (bool.TryParse(text, out bool value))
                return value;

            throw new InvalidDataException("IsFavorite alanında TRUE veya FALSE kullanılmalıdır.");
        }
    }
}
