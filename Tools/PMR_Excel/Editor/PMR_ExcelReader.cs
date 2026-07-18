using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;

namespace PMR.Editor
{
    /// <summary>Excel读取器 (纯C#实现, 解析xlsx)</summary>
    public static class PMR_ExcelReader
    {
        /// <summary>获取xlsx中所有Sheet名称</summary>
        public static string[] GetSheetNames(string filePath)
        {
            using (var archive = ZipFile.OpenRead(filePath))
            {
                var workbookEntry = archive.GetEntry("xl/workbook.xml");
                if (workbookEntry == null)
                    throw new Exception("无效的xlsx文件: 缺少xl/workbook.xml");

                using (var stream = workbookEntry.Open())
                {
                    var doc = new XmlDocument();
                    doc.Load(stream);
                    var ns = new XmlNamespaceManager(doc.NameTable);
                    ns.AddNamespace("ns", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                    ns.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");

                    var sheetNodes = doc.SelectNodes("//ns:sheets/ns:sheet", ns);
                    var names = new List<string>();
                    foreach (XmlNode node in sheetNodes)
                        names.Add(node.Attributes["name"].Value);
                    return names.ToArray();
                }
            }
        }

        /// <summary>读取指定Sheet的所有行数据</summary>
        public static List<List<string>> ReadSheet(string filePath, string sheetName)
        {
            using (var archive = ZipFile.OpenRead(filePath))
            {
                // 1. 读取sharedStrings (共享字符串表)
                var sharedStrings = ReadSharedStrings(archive);

                // 2. 找到目标Sheet的索引
                int sheetIndex = GetSheetIndex(archive, sheetName);
                if (sheetIndex < 0)
                    throw new Exception($"Sheet '{sheetName}' 不存在");

                // 3. 读取sheet数据
                string sheetPath = $"xl/worksheets/sheet{sheetIndex + 1}.xml";
                var sheetEntry = archive.GetEntry(sheetPath);
                if (sheetEntry == null)
                    throw new Exception($"Sheet文件不存在: {sheetPath}");

                return ParseSheetData(sheetEntry, sharedStrings);
            }
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            var entry = archive.GetEntry("xl/sharedStrings.xml");
            if (entry == null) return new List<string>();

            using (var stream = entry.Open())
            {
                var doc = new XmlDocument();
                doc.Load(stream);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("ns", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                var strings = new List<string>();
                var nodes = doc.SelectNodes("//ns:si/ns:t", ns);
                foreach (XmlNode node in nodes)
                    strings.Add(node.InnerText);
                return strings;
            }
        }

        private static int GetSheetIndex(ZipArchive archive, string sheetName)
        {
            var workbookEntry = archive.GetEntry("xl/workbook.xml");
            if (workbookEntry == null) return -1;

            using (var stream = workbookEntry.Open())
            {
                var doc = new XmlDocument();
                doc.Load(stream);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("ns", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                var sheetNodes = doc.SelectNodes("//ns:sheets/ns:sheet", ns);
                for (int i = 0; i < sheetNodes.Count; i++)
                {
                    if (sheetNodes[i].Attributes["name"].Value == sheetName)
                        return i;
                }
                return -1;
            }
        }

        private static List<List<string>> ParseSheetData(ZipArchiveEntry entry, List<string> sharedStrings)
        {
            var rows = new List<List<string>>();

            using (var stream = entry.Open())
            {
                var doc = new XmlDocument();
                doc.Load(stream);
                var ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("ns", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                var rowNodes = doc.SelectNodes("//ns:sheetData/ns:row", ns);
                foreach (XmlNode rowNode in rowNodes)
                {
                    var row = new List<string>();
                    var cellNodes = rowNode.SelectNodes("ns:c", ns);

                    // 记录当前已填充到的列索引
                    int lastColIdx = 0;

                    foreach (XmlNode cellNode in cellNodes)
                    {
                        // 解析列引用(A1 -> col A=0, B1 -> col B=1 ...)
                        string cellRef = cellNode.Attributes["r"]?.Value ?? "";
                        int colIdx = ParseColumnIndex(cellRef);

                        // 填充中间空列
                        while (lastColIdx < colIdx)
                        {
                            row.Add("");
                            lastColIdx++;
                        }

                        string cellValue = "";
                        string cellType = cellNode.Attributes["t"]?.Value;

                        var vNode = cellNode.SelectSingleNode("ns:v", ns);
                        if (vNode != null)
                        {
                            if (cellType == "s")
                            {
                                int idx = int.Parse(vNode.InnerText);
                                cellValue = idx < sharedStrings.Count ? sharedStrings[idx] : "";
                            }
                            else if (cellType == "str")
                            {
                                cellValue = vNode.InnerText;
                            }
                            else
                            {
                                cellValue = vNode.InnerText;
                            }
                        }

                        row.Add(cellValue);
                        lastColIdx = colIdx + 1;
                    }

                    if (row.Any(c => !string.IsNullOrEmpty(c)))
                        rows.Add(row);
                }
            }

            return rows;
        }

        /// <summary>将列引用(如"A1")转为0-based列索引</summary>
        private static int ParseColumnIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return 0;
            int col = 0;
            for (int i = 0; i < cellRef.Length && char.IsLetter(cellRef[i]); i++)
                col = col * 26 + (cellRef[i] - 'A' + 1);
            return col - 1;
        }
    }
}
