using System;
using System.Collections.Generic;
using System.Linq;

namespace PMR.Editor
{
    public sealed class PMR_ExcelWorkbook
    {
        private readonly List<PMR_ExcelSheet> sheets = new List<PMR_ExcelSheet>();

        public IReadOnlyList<PMR_ExcelSheet> Sheets => sheets;

        public PMR_ExcelSheet AddSheet(string name)
        {
            string validName = PMR_ExcelSheet.NormalizeName(name);
            string uniqueName = validName;
            int suffix = 2;
            while (sheets.Any(sheet => string.Equals(sheet.Name, uniqueName, StringComparison.OrdinalIgnoreCase)))
                uniqueName = PMR_ExcelSheet.NormalizeName(validName + "_" + suffix++);

            var result = new PMR_ExcelSheet(uniqueName);
            sheets.Add(result);
            return result;
        }

        public PMR_ExcelSheet GetSheet(string name)
        {
            return sheets.FirstOrDefault(sheet => string.Equals(sheet.Name, name, StringComparison.OrdinalIgnoreCase));
        }
    }

    public sealed class PMR_ExcelSheet
    {
        private readonly List<List<string>> rows = new List<List<string>>();

        internal PMR_ExcelSheet(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public IReadOnlyList<IReadOnlyList<string>> Rows => rows;
        public int RowCount => rows.Count;
        public int ColumnCount => rows.Count == 0 ? 0 : rows.Max(row => row.Count);

        public PMR_ExcelSheet AddRow(params object[] values)
        {
            rows.Add((values ?? Array.Empty<object>()).Select(value => value?.ToString() ?? string.Empty).ToList());
            return this;
        }

        public PMR_ExcelSheet AddRow(IEnumerable<string> values)
        {
            rows.Add(values == null ? new List<string>() : values.Select(value => value ?? string.Empty).ToList());
            return this;
        }

        public string GetCell(int row, int column)
        {
            if (row < 0 || row >= rows.Count || column < 0 || column >= rows[row].Count)
                return string.Empty;
            return rows[row][column];
        }

        internal static string NormalizeName(string name)
        {
            string result = string.IsNullOrWhiteSpace(name) ? "Sheet" : name.Trim();
            foreach (char invalid in new[] { ':', '\\', '/', '?', '*', '[', ']' })
                result = result.Replace(invalid, '_');
            return result.Length <= 31 ? result : result.Substring(0, 31);
        }
    }
}
