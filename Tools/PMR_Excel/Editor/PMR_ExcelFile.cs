using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using DrawingColor = System.Drawing.Color;
using DrawingImage = System.Drawing.Image;

namespace PMR.Editor
{
    /// <summary>Dependency-free reader/writer for the tabular subset of the .xlsx format.</summary>
    public static class PMR_ExcelFile
    {
        private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelationshipNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const int DefaultPictureWidth = 96;
        private const int DefaultPictureHeight = 96;

        public static void Write(string filePath, PMR_ExcelWorkbook workbook)
        {
            if (workbook == null) throw new ArgumentNullException(nameof(workbook));
            if (workbook.Sheets.Count == 0) workbook.AddSheet("Sheet1");
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Output path is required.", nameof(filePath));

            string fullPath = Path.GetFullPath(filePath);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            try
            {
                using (var package = new ExcelPackage())
                {
                    foreach (var sheet in workbook.Sheets)
                    {
                        var worksheet = package.Workbook.Worksheets.Add(sheet.Name);
                        WriteSheet(worksheet, sheet);
                    }
                    package.SaveAs(new FileInfo(fullPath));
                }
            }
            catch (IOException exception)
            {
                throw new IOException($"无法写入 Excel 文件，可能正在被 Excel 打开：{fullPath}", exception);
            }
        }

        private static void WriteSheet(ExcelWorksheet worksheet, PMR_ExcelSheet sheet)
        {
            int styleIndex = 0;
            for (int row = 0; row < sheet.RowCount; row++)
            {
                var values = sheet.Rows[row];
                styleIndex = GetStyleIndex(values, styleIndex);
                for (int column = 0; column < values.Count; column++)
                {
                    var cell = worksheet.Cells[row + 1, column + 1];
                    cell.Value = values[column] ?? string.Empty;
                    ApplyCellStyle(cell, styleIndex);
                }
            }

            for (int row = 0; row < sheet.RowCount; row++)
            for (int column = 0; column < sheet.Rows[row].Count; column++)
            {
                string value = sheet.Rows[row][column] ?? string.Empty;
                if (value.StartsWith("texture64:", StringComparison.OrdinalIgnoreCase))
                {
                    int separator = value.IndexOf(':', "texture64:".Length);
                    if (separator < 0) continue;
                    try
                    {
                        byte[] bytes = Convert.FromBase64String(value.Substring(separator + 1));
                        using (var imageStream = new MemoryStream(bytes))
                        using (var image = DrawingImage.FromStream(imageStream))
                        {
                            AddCellAnchoredPicture(worksheet, row, column, image);
                        }
                    }
                    catch { }
                    continue;
                }

                if (!value.StartsWith("texturepath:", StringComparison.OrdinalIgnoreCase)) continue;
                string sourcePath = value.Substring("texturepath:".Length);
                if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) continue;
                byte[] fileBytes = File.ReadAllBytes(sourcePath);
                using (var imageStream = new MemoryStream(fileBytes))
                using (var image = DrawingImage.FromStream(imageStream))
                    AddCellAnchoredPicture(worksheet, row, column, image);
            }
        }

        private static void AddCellAnchoredPicture(ExcelWorksheet worksheet, int row, int column, DrawingImage image)
        {
            EnsurePictureCellSize(worksheet, row, column);
            var picture = worksheet.Drawings.AddPicture("Texture_" + (row + 1) + "_" + (column + 1), image);
            // Anchor the picture to the worksheet cells so it moves and resizes with them.
            picture.EditAs = OfficeOpenXml.Drawing.eEditAs.TwoCell;
            picture.SetPosition(row, 0, column, 0);
            picture.SetSize(DefaultPictureWidth, DefaultPictureHeight);
        }

        private static void EnsurePictureCellSize(ExcelWorksheet worksheet, int row, int column)
        {
            var excelRow = worksheet.Row(row + 1);
            excelRow.Height = Math.Max(excelRow.Height, DefaultPictureHeight * 0.75d);

            var excelColumn = worksheet.Column(column + 1);
            excelColumn.Width = Math.Max(excelColumn.Width, DefaultPictureWidth / 7d);
        }

        private static int GetStyleIndex(IReadOnlyList<string> row, int currentStyleIndex)
        {
            string marker = row.Count > 0 ? row[0] ?? string.Empty : string.Empty;
            int depth = (marker.Length - marker.TrimStart().Length) / 2;
            if (!marker.TrimStart().StartsWith("$", StringComparison.Ordinal) || depth <= 0 || depth > 2)
                return currentStyleIndex;
            return (currentStyleIndex % 6) + 1;
        }

        private static void ApplyCellStyle(ExcelRange cell, int styleIndex)
        {
            if (styleIndex == 0) return;
            cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
            DrawingColor[] colors =
            {
                DrawingColor.FromArgb(234, 244, 255), DrawingColor.FromArgb(234, 251, 234),
                DrawingColor.FromArgb(255, 245, 214), DrawingColor.FromArgb(255, 232, 232),
                DrawingColor.FromArgb(240, 232, 255), DrawingColor.FromArgb(229, 247, 247)
            };
            cell.Style.Fill.BackgroundColor.SetColor(colors[(styleIndex - 1) % colors.Length]);
        }

        public static PMR_ExcelWorkbook Read(string filePath)
        {
            if (!File.Exists(filePath)) throw new FileNotFoundException("Excel file was not found.", filePath);
            using (var archive = ZipFile.OpenRead(filePath))
            {
                var sharedStrings = ReadSharedStrings(archive);
                var relationships = ReadWorkbookRelationships(archive);
                var workbookEntry = archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("Missing xl/workbook.xml.");
                var workbookDoc = LoadXml(workbookEntry);
                var ns = Namespaces(workbookDoc);
                var result = new PMR_ExcelWorkbook();
                var nodes = workbookDoc.SelectNodes("//s:sheets/s:sheet", ns);
                foreach (XmlNode node in nodes)
                {
                    string name = node.Attributes?["name"]?.Value ?? "Sheet";
                    string relationId = node.Attributes?["id", RelationshipNs]?.Value;
                    if (string.IsNullOrEmpty(relationId) || !relationships.TryGetValue(relationId, out string target))
                        continue;
                    string entryPath = NormalizeEntryPath("xl", target);
                    var entry = archive.GetEntry(entryPath);
                    if (entry == null) continue;
                    ReadSheet(entry, sharedStrings, result.AddSheet(name));
                }
                return result;
            }
        }

        private static void ReadSheet(ZipArchiveEntry entry, IReadOnlyList<string> sharedStrings, PMR_ExcelSheet target)
        {
            var doc = LoadXml(entry);
            var ns = Namespaces(doc);
            foreach (XmlNode rowNode in doc.SelectNodes("//s:sheetData/s:row", ns))
            {
                var row = new List<string>();
                foreach (XmlNode cell in rowNode.SelectNodes("s:c", ns))
                {
                    int column = ParseColumnIndex(cell.Attributes?["r"]?.Value);
                    while (row.Count < column) row.Add(string.Empty);
                    string type = cell.Attributes?["t"]?.Value;
                    string value;
                    if (type == "inlineStr")
                        value = string.Concat(cell.SelectNodes("s:is//s:t", ns).Cast<XmlNode>().Select(item => item.InnerText));
                    else
                    {
                        value = cell.SelectSingleNode("s:v", ns)?.InnerText ?? string.Empty;
                        if (type == "s" && int.TryParse(value, out int index) && index >= 0 && index < sharedStrings.Count)
                            value = sharedStrings[index];
                    }
                    row.Add(value);
                }
                target.AddRow(row);
            }
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            var entry = archive.GetEntry("xl/sharedStrings.xml");
            if (entry == null) return new List<string>();
            var doc = LoadXml(entry);
            var ns = Namespaces(doc);
            return doc.SelectNodes("//s:si", ns).Cast<XmlNode>()
                .Select(node => string.Concat(node.SelectNodes(".//s:t", ns).Cast<XmlNode>().Select(text => text.InnerText))).ToList();
        }

        private static Dictionary<string, string> ReadWorkbookRelationships(ZipArchive archive)
        {
            var result = new Dictionary<string, string>();
            var entry = archive.GetEntry("xl/_rels/workbook.xml.rels");
            if (entry == null) return result;
            var doc = LoadXml(entry);
            foreach (XmlNode node in doc.DocumentElement?.ChildNodes ?? throw new InvalidDataException("Invalid workbook relationships."))
            {
                string id = node.Attributes?["Id"]?.Value;
                string target = node.Attributes?["Target"]?.Value;
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target)) result[id] = target;
            }
            return result;
        }

        private static string BuildSheet(PMR_ExcelSheet sheet)
        {
            var sb = XmlHeader();
            sb.Append("<worksheet xmlns=\"").Append(SpreadsheetNs).Append("\"><sheetData>");
            int domainStyle = 0;
            for (int rowIndex = 0; rowIndex < sheet.RowCount; rowIndex++)
            {
                sb.Append("<row r=\"").Append(rowIndex + 1).Append("\">");
                var row = sheet.Rows[rowIndex];
                string marker = row.Count > 0 ? row[0] ?? string.Empty : string.Empty;
                int depth = (marker.Length - marker.TrimStart().Length) / 2;
                if (marker.TrimStart().StartsWith("$", StringComparison.Ordinal) && depth <= 2 && depth > 0)
                    domainStyle = (domainStyle + 1) % 6;
                int style = domainStyle + 1;
                for (int columnIndex = 0; columnIndex < row.Count; columnIndex++)
                {
                    string value = row[columnIndex] ?? string.Empty;
                    sb.Append("<c r=\"").Append(ColumnName(columnIndex)).Append(rowIndex + 1)
                        .Append("\" s=\"").Append(style).Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                        .Append(EscapeXml(value)).Append("</t></is></c>");
                }
                sb.Append("</row>");
            }
            return sb.Append("</sheetData></worksheet>").ToString();
        }

        private static string BuildWorkbook(PMR_ExcelWorkbook workbook)
        {
            var sb = XmlHeader();
            sb.Append("<workbook xmlns=\"").Append(SpreadsheetNs).Append("\" xmlns:r=\"").Append(RelationshipNs).Append("\"><sheets>");
            for (int i = 0; i < workbook.Sheets.Count; i++)
                sb.Append("<sheet name=\"").Append(EscapeXml(workbook.Sheets[i].Name)).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            return sb.Append("</sheets></workbook>").ToString();
        }

        private static string BuildWorkbookRelationships(int count)
        {
            var sb = XmlHeader().Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < count; i++)
                sb.Append("<Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"").Append(RelationshipNs).Append("/worksheet\" Target=\"worksheets/sheet").Append(i + 1).Append(".xml\"/>");
            sb.Append("<Relationship Id=\"rId").Append(count + 1).Append("\" Type=\"").Append(RelationshipNs).Append("/styles\" Target=\"styles.xml\"/>");
            return sb.Append("</Relationships>").ToString();
        }

        private static string BuildContentTypes(int count)
        {
            var sb = XmlHeader().Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 0; i < count; i++)
                sb.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            return sb.Append("</Types>").ToString();
        }

        private static string RootRelationships() => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>";
        private static string Styles() => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"7\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFEAF4FF\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFEAFBEA\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFF5D6\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFE8E8\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF0E8FF\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE5F7F7\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"7\"><xf xfId=\"0\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"1\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"2\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"3\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"4\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"5\"/><xf xfId=\"0\" applyFill=\"1\" fillId=\"6\"/></cellXfs></styleSheet>";

        private static void WriteEntry(ZipArchive archive, string path, string content)
        {
            var entry = archive.CreateEntry(path, System.IO.Compression.CompressionLevel.Optimal);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false))) writer.Write(content);
        }

        private static XmlDocument LoadXml(ZipArchiveEntry entry) { var doc = new XmlDocument(); using (var stream = entry.Open()) doc.Load(stream); return doc; }
        private static XmlNamespaceManager Namespaces(XmlDocument doc) { var ns = new XmlNamespaceManager(doc.NameTable); ns.AddNamespace("s", SpreadsheetNs); return ns; }
        private static StringBuilder XmlHeader() => new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        private static string EscapeXml(string value) => System.Security.SecurityElement.Escape(value) ?? string.Empty;
        private static string NormalizeEntryPath(string root, string target)
        {
            string path = target.Replace('\\', '/');
            if (path.StartsWith("/")) return path.TrimStart('/');
            var parts = (root + "/" + path).Split('/');
            var stack = new List<string>();
            foreach (string part in parts) { if (part == "..") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); } else if (part != "." && part.Length > 0) stack.Add(part); }
            return string.Join("/", stack);
        }
        private static int ParseColumnIndex(string reference)
        {
            int result = 0; int letters = 0;
            foreach (char character in reference ?? string.Empty) { if (!char.IsLetter(character)) break; result = result * 26 + char.ToUpperInvariant(character) - 'A' + 1; letters++; }
            return letters == 0 ? 0 : result - 1;
        }
        private static string ColumnName(int index)
        {
            var result = new StringBuilder();
            for (int value = index + 1; value > 0; value = (value - 1) / 26) result.Insert(0, (char)('A' + (value - 1) % 26));
            return result.ToString();
        }
    }
}
