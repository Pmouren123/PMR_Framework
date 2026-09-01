using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public sealed class PMR_SOExcelScanOptions
    {
        public bool IncludeHiddenFields { get; set; }
        public bool IncludeScriptReference { get; set; }
        public bool UseDisplayNames { get; set; }
    }

    public sealed class PMR_SOExcelImportResult
    {
        internal PMR_SOExcelImportResult(int assignedCells, IReadOnlyList<string> warnings)
        {
            AssignedCells = assignedCells;
            Warnings = warnings;
        }

        public int AssignedCells { get; }
        public IReadOnlyList<string> Warnings { get; }
        public bool Success => Warnings.Count == 0;
    }

    public sealed class PMR_SOExcelExportResult
    {
        internal PMR_SOExcelExportResult(string outputPath, int exportedAssets, IReadOnlyList<string> warnings)
        {
            OutputPath = outputPath;
            ExportedAssets = exportedAssets;
            Warnings = warnings;
        }

        public string OutputPath { get; }
        public int ExportedAssets { get; }
        public IReadOnlyList<string> Warnings { get; }
        public bool Success => ExportedAssets > 0 && Warnings.Count == 0;
    }

    /// <summary>Maps Unity-serialized ScriptableObject data to an Excel workbook.</summary>
    public static class PMR_SOExcelReflection
    {
        private const string DataSheetName = "Data";
        private const string FormatMarker = "$PMR";
        private const string AssetMarker = "$SO";
        private const string ClassMarker = "$CLASS";
        private const string ListMarker = "$LIST";
        private const string ItemMarker = "$ITEM";
        private const string TemplateMarker = "$TEMPLATE";
        private const string EmbeddedTexturePrefix = "texture64:";
        private const string TextureFilePrefix = "texturepath:";

        public static PMR_ExcelWorkbook Scan(ScriptableObject asset, PMR_SOExcelScanOptions options = null)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            return Scan(new[] { asset }, options);
        }

        public static PMR_ExcelWorkbook Scan(IEnumerable<ScriptableObject> assets, PMR_SOExcelScanOptions options = null)
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            options = options ?? new PMR_SOExcelScanOptions();
            var workbook = new PMR_ExcelWorkbook();

            foreach (var asset in assets.Where(item => item != null).Distinct())
            {
                var sheet = workbook.AddSheet(asset.name);
                sheet.AddRow(FormatMarker, "1", "PMR Scoped SO", "Value");
                string assetPath = AssetDatabase.GetAssetPath(asset);
                string assetDirectory = Path.GetDirectoryName(assetPath)?.Replace('\\', '/') ?? string.Empty;
                sheet.AddRow(AssetMarker, assetDirectory, asset.GetType().AssemblyQualifiedName, asset.name);

                var serializedObject = new SerializedObject(asset);
                serializedObject.UpdateIfRequiredOrScript();
                sheet.AddRow(Indent(1, ClassMarker), "root", asset.GetType().FullName, string.Empty);
                WriteChildren(sheet, serializedObject.GetIterator(), 2, options);
            }

            return workbook;
        }

        public static void Export(ScriptableObject asset, string filePath, PMR_SOExcelScanOptions options = null)
        {
            PMR_ExcelFile.Write(filePath, Scan(asset, options));
        }

        public static void Export(IEnumerable<ScriptableObject> assets, string filePath, PMR_SOExcelScanOptions options = null)
        {
            PMR_ExcelFile.Write(filePath, Scan(assets, options));
        }

        /// <summary>Exports ScriptableObjects addressed by Unity asset paths. Intended for editor automation and AI tools.</summary>
        public static PMR_SOExcelExportResult ExportByAssetPaths(IEnumerable<string> assetPaths, string filePath, PMR_SOExcelScanOptions options = null)
        {
            if (assetPaths == null) throw new ArgumentNullException(nameof(assetPaths));
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Output path is required.", nameof(filePath));

            var warnings = new List<string>();
            var assets = new List<ScriptableObject>();
            foreach (string rawPath in assetPaths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string assetPath = NormalizeAssetPath(rawPath);
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
                if (asset == null)
                {
                    warnings.Add($"ScriptableObject not found: {rawPath}");
                    continue;
                }
                assets.Add(asset);
            }

            if (assets.Count == 0)
                throw new InvalidOperationException("No valid ScriptableObject assets were provided.");

            Export(assets, filePath, options);
            return new PMR_SOExcelExportResult(Path.GetFullPath(filePath), assets.Count, warnings);
        }

        private static string NormalizeAssetPath(string path)
        {
            string normalized = path.Trim().Replace('\\', '/');
            if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                return normalized;
            if (Path.IsPathRooted(normalized))
            {
                string dataPath = Application.dataPath.Replace('\\', '/').TrimEnd('/');
                if (normalized.StartsWith(dataPath + "/", StringComparison.OrdinalIgnoreCase))
                    return "Assets/" + normalized.Substring(dataPath.Length + 1);
            }
            return normalized;
        }

        public static PMR_SOExcelImportResult Import(ScriptableObject asset, string filePath)
        {
            var result = Import(asset, PMR_ExcelFile.Read(filePath));
            return result;
        }

        public static PMR_SOExcelImportResult Import(ScriptableObject asset, PMR_ExcelWorkbook workbook)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (workbook == null) throw new ArgumentNullException(nameof(workbook));

            var sheet = workbook.Sheets.FirstOrDefault(candidate =>
                candidate.RowCount > 1 && candidate.GetCell(0, 0) == FormatMarker &&
                Enumerable.Range(1, candidate.RowCount - 1).Any(row =>
                    candidate.GetCell(row, 0).TrimStart() == AssetMarker &&
                    (AssetRowMatches(candidate, row, AssetDatabase.GetAssetPath(asset), asset.name) ||
                     (AssetRowMatches(candidate, row, AssetDatabase.GetAssetPath(asset), null) &&
                      string.Equals(candidate.Name, asset.name, StringComparison.OrdinalIgnoreCase)))));
            if (sheet == null)
                throw new InvalidOperationException($"No PMR SO sheet matches asset '{AssetDatabase.GetAssetPath(asset)}'.");

            var warnings = new List<string>();
            int assigned = 0;
            string targetPath = AssetDatabase.GetAssetPath(asset);
            int assetRow = FindAssetRow(sheet, targetPath, asset.name);
            string importedName = assetRow >= 0 ? sheet.GetCell(assetRow, 3).Trim() : string.Empty;
            if (!string.IsNullOrEmpty(importedName))
            {
                string fileName = Path.GetFileNameWithoutExtension(importedName);
                if (!string.IsNullOrEmpty(fileName) && !string.Equals(Path.GetFileNameWithoutExtension(targetPath), fileName, StringComparison.Ordinal))
                {
                    string renameError = AssetDatabase.RenameAsset(targetPath, fileName);
                    if (!string.IsNullOrEmpty(renameError)) warnings.Add($"无法重命名 SO 文件: {renameError}");
                }
                asset.name = fileName;
            }
            var serializedObject = new SerializedObject(asset);
            Undo.RecordObject(asset, "Import PMR Excel");

            bool activeAsset = false;
            bool foundAsset = false;
            int skippedTemplateDepth = -1;
            var scopes = new Dictionary<int, SerializedProperty>();
            var itemCounts = new Dictionary<string, int>();

            for (int row = 1; row < sheet.RowCount; row++)
            {
                string markerCell = sheet.GetCell(row, 0);
                string marker = markerCell.TrimStart();
                int depth = MarkerDepth(markerCell);

                if (marker == AssetMarker)
                {
                    activeAsset = row == assetRow;
                    foundAsset |= activeAsset;
                    scopes.Clear();
                    itemCounts.Clear();
                    continue;
                }
                if (!activeAsset) continue;

                if (skippedTemplateDepth >= 0)
                {
                    if (string.IsNullOrWhiteSpace(markerCell) || depth > skippedTemplateDepth) continue;
                    skippedTemplateDepth = -1;
                }

                if (string.IsNullOrWhiteSpace(markerCell))
                {
                    var owner = DeepestScope(scopes);
                    string field = sheet.GetCell(row, 1);
                    var property = ResolveRelative(owner, serializedObject, field);
                    if (property == null) { warnings.Add($"Row {row + 1}: field '{field}' was not found."); continue; }
                    if (TrySetValue(property, sheet.GetCell(row, 3), asset, out string warning)) assigned++;
                    else warnings.Add($"Row {row + 1} ({field}): {warning}");
                    continue;
                }

                RemoveDeeperScopes(scopes, depth);
                if (marker == ClassMarker)
                {
                    string field = sheet.GetCell(row, 1);
                    scopes[depth] = field == "root" ? null : ResolveRelative(ParentScope(scopes, depth), serializedObject, field);
                }
                else if (marker == ListMarker)
                {
                    string field = sheet.GetCell(row, 1);
                    var list = ResolveRelative(ParentScope(scopes, depth), serializedObject, field);
                    if (!IsCollection(list)) { warnings.Add($"Row {row + 1}: list '{field}' was not found."); continue; }
                    list.arraySize = 0;
                    itemCounts[list.propertyPath] = 0;
                    scopes[depth] = list;
                }
                else if (marker == ItemMarker)
                {
                    var list = ParentScope(scopes, depth);
                    if (!IsCollection(list)) { warnings.Add($"Row {row + 1}: $ITEM is not inside a $LIST domain."); continue; }
                    int index = itemCounts.TryGetValue(list.propertyPath, out int count) ? count : 0;
                    list.arraySize = index + 1;
                    itemCounts[list.propertyPath] = index + 1;
                    scopes[depth] = list.GetArrayElementAtIndex(index);
                }
                else if (marker == TemplateMarker)
                {
                    skippedTemplateDepth = depth;
                }
            }

            if (!foundAsset)
                warnings.Add($"Asset '{targetPath}' does not have a matching $SO domain in the workbook.");

            serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return new PMR_SOExcelImportResult(assigned, warnings);
        }

        private static int FindAssetRow(PMR_ExcelSheet sheet, string targetPath, string assetName)
        {
            for (int row = 1; row < sheet.RowCount; row++)
                if (sheet.GetCell(row, 0).TrimStart() == AssetMarker &&
                    (AssetRowMatches(sheet, row, targetPath, assetName) || AssetRowMatches(sheet, row, targetPath, null)))
                    return row;
            return -1;
        }

        private static bool AssetRowMatches(PMR_ExcelSheet sheet, int row, string targetPath, string assetName)
        {
            string storedPath = sheet.GetCell(row, 1).Replace('\\', '/');
            string normalizedTarget = targetPath.Replace('\\', '/');
            if (string.Equals(storedPath, normalizedTarget, StringComparison.OrdinalIgnoreCase)) return true;
            string targetDirectory = Path.GetDirectoryName(normalizedTarget)?.Replace('\\', '/') ?? string.Empty;
            return string.Equals(storedPath, targetDirectory, StringComparison.OrdinalIgnoreCase) &&
                   (string.IsNullOrEmpty(assetName) || string.Equals(sheet.GetCell(row, 3), assetName, StringComparison.OrdinalIgnoreCase));
        }

        private static void WriteChildren(PMR_ExcelSheet sheet, SerializedProperty parent, int depth, PMR_SOExcelScanOptions options)
        {
            foreach (var property in ImmediateChildren(parent, options.IncludeHiddenFields))
            {
                if (!options.IncludeScriptReference && property.propertyPath == "m_Script") continue;
                WriteProperty(sheet, property, depth, options);
            }
        }

        private static void WriteProperty(PMR_ExcelSheet sheet, SerializedProperty property, int depth, PMR_SOExcelScanOptions options)
        {
            string name = options.UseDisplayNames ? property.displayName : PropertySegment(property.propertyPath);
            if (IsCollection(property))
            {
                sheet.AddRow(Indent(depth, ListMarker), name, property.arraySize, property.type);
                if (property.arraySize == 0)
                {
                    property.arraySize = 1;
                    var template = property.GetArrayElementAtIndex(0);
                    sheet.AddRow(Indent(depth + 1, TemplateMarker), "复制此域并改为 $ITEM 以新增元素", GetTypeName(template), string.Empty);
                    if (HasSerializableChildren(template)) WriteChildren(sheet, template, depth + 2, options);
                    else if (IsCollection(template)) WriteProperty(sheet, template, depth + 2, options);
                    else sheet.AddRow(string.Empty, "Value", GetTypeName(template), GetValue(template));
                    property.arraySize = 0;
                    return;
                }
                for (int index = 0; index < property.arraySize; index++)
                {
                    var element = property.GetArrayElementAtIndex(index);
                    sheet.AddRow(Indent(depth + 1, ItemMarker), index, GetTypeName(element), string.Empty);
                    if (HasSerializableChildren(element)) WriteChildren(sheet, element, depth + 2, options);
                    else if (IsCollection(element)) WriteProperty(sheet, element, depth + 2, options);
                    else sheet.AddRow(string.Empty, "Value", GetTypeName(element), GetValue(element));
                }
                return;
            }

            if (HasSerializableChildren(property))
            {
                sheet.AddRow(Indent(depth, ClassMarker), name, property.type, string.Empty);
                WriteChildren(sheet, property, depth + 1, options);
                return;
            }

            sheet.AddRow(string.Empty, name, GetTypeName(property), GetValue(property));
        }

        private static IEnumerable<SerializedProperty> ImmediateChildren(SerializedProperty parent, bool includeHidden)
        {
            var iterator = parent.Copy();
            var end = parent.depth < 0 ? null : parent.GetEndProperty();
            int childDepth = parent.depth + 1;
            bool enterChildren = true;
            while (Next(iterator, enterChildren, includeHidden) && (end == null || !SerializedProperty.EqualContents(iterator, end)))
            {
                if (iterator.depth == childDepth) yield return iterator.Copy();
                enterChildren = false;
            }
        }

        private static string Indent(int depth, string marker) => new string(' ', depth * 2) + marker;
        private static int MarkerDepth(string marker) => (marker.Length - marker.TrimStart().Length) / 2;

        private static void RemoveDeeperScopes(IDictionary<int, SerializedProperty> scopes, int depth)
        {
            foreach (int key in scopes.Keys.Where(key => key >= depth).ToArray()) scopes.Remove(key);
        }

        private static SerializedProperty ParentScope(IDictionary<int, SerializedProperty> scopes, int depth)
        {
            for (int current = depth - 1; current >= 0; current--)
                if (scopes.TryGetValue(current, out var property)) return property;
            return null;
        }

        private static SerializedProperty DeepestScope(IDictionary<int, SerializedProperty> scopes)
        {
            return scopes.Count == 0 ? null : scopes.OrderByDescending(pair => pair.Key).First().Value;
        }

        private static SerializedProperty ResolveRelative(SerializedProperty owner, SerializedObject root, string field)
        {
            if (string.IsNullOrWhiteSpace(field) || field == "Value") return owner;
            return owner == null ? root.FindProperty(field) : owner.FindPropertyRelative(field);
        }

        private static void AddCollectionSheet(PMR_ExcelWorkbook workbook, SerializedProperty collection, PMR_SOExcelScanOptions options)
        {
            var sheet = workbook.AddSheet(collection.propertyPath);
            var rows = new List<Dictionary<string, Cell>>();
            var columns = new List<string>();
            var columnTypes = new Dictionary<string, string>();

            for (int index = 0; index < collection.arraySize; index++)
            {
                var values = new Dictionary<string, Cell>();
                FlattenElement(collection.GetArrayElementAtIndex(index), values, columns, options);
                foreach (var pair in values)
                    if (!columnTypes.ContainsKey(pair.Key)) columnTypes[pair.Key] = pair.Value.Type;
                rows.Add(values);
            }

            sheet.AddRow(new[] { "Index" }.Concat(columns));
            sheet.AddRow(new[] { "#type" }.Concat(columns.Select(column => columnTypes.TryGetValue(column, out string type) ? type : string.Empty)));
            for (int index = 0; index < rows.Count; index++)
            {
                var values = new List<string> { index.ToString(CultureInfo.InvariantCulture) };
                values.AddRange(columns.Select(column => rows[index].TryGetValue(column, out Cell cell) ? cell.Value : string.Empty));
                sheet.AddRow(values);
            }
        }

        private static void CollectLeafProperties(SerializedProperty property, ICollection<SerializedProperty> target, bool includeHidden)
        {
            if (!HasSerializableChildren(property))
            {
                target.Add(property.Copy());
                return;
            }

            var child = property.Copy();
            var end = property.GetEndProperty();
            bool enterChildren = true;
            while (Next(child, enterChildren, includeHidden) && !SerializedProperty.EqualContents(child, end))
            {
                if (child.depth == property.depth + 1)
                    CollectLeafProperties(child.Copy(), target, includeHidden);
                enterChildren = false;
            }
        }

        private static void FlattenElement(SerializedProperty element, IDictionary<string, Cell> values, IList<string> columns, PMR_SOExcelScanOptions options)
        {
            if (!HasSerializableChildren(element) || IsCollection(element))
            {
                if (IsCollection(element))
                {
                    for (int index = 0; index < element.arraySize; index++)
                        Flatten(element.GetArrayElementAtIndex(index), "[" + index + "]", values, columns, options);
                }
                else AddCell("Value", GetTypeName(element), GetValue(element), values, columns);
                return;
            }

            var child = element.Copy();
            var end = element.GetEndProperty();
            bool enterChildren = true;
            while (Next(child, enterChildren, options.IncludeHiddenFields) && !SerializedProperty.EqualContents(child, end))
            {
                if (child.depth == element.depth + 1)
                    Flatten(child.Copy(), string.Empty, values, columns, options);
                enterChildren = false;
            }
        }

        private static void Flatten(SerializedProperty property, string path, IDictionary<string, Cell> values, IList<string> columns, PMR_SOExcelScanOptions options)
        {
            string segment = options.UseDisplayNames ? property.displayName : PropertySegment(property.propertyPath);
            string currentPath = string.IsNullOrEmpty(path) ? segment : path + "." + segment;

            if (IsCollection(property))
            {
                for (int index = 0; index < property.arraySize; index++)
                    Flatten(property.GetArrayElementAtIndex(index), currentPath + "[" + index + "]", values, columns, options);
                if (property.arraySize == 0) AddCell(currentPath, "Array", string.Empty, values, columns);
                return;
            }

            if (HasSerializableChildren(property))
            {
                var child = property.Copy();
                var end = property.GetEndProperty();
                bool enterChildren = true;
                while (Next(child, enterChildren, options.IncludeHiddenFields) && !SerializedProperty.EqualContents(child, end))
                {
                    if (child.depth == property.depth + 1)
                        Flatten(child.Copy(), currentPath, values, columns, options);
                    enterChildren = false;
                }
                return;
            }

            AddCell(currentPath, GetTypeName(property), GetValue(property), values, columns);
        }

        private static void AddCell(string path, string type, string value, IDictionary<string, Cell> values, IList<string> columns)
        {
            string name = string.IsNullOrEmpty(path) ? "Value" : path;
            if (!columns.Contains(name)) columns.Add(name);
            values[name] = new Cell(type, value);
        }

        private static bool IsCollection(SerializedProperty property)
        {
            return property != null && property.isArray && property.propertyType != SerializedPropertyType.String;
        }

        private static bool Next(SerializedProperty property, bool enterChildren, bool includeHidden)
        {
            return includeHidden ? property.Next(enterChildren) : property.NextVisible(enterChildren);
        }

        private static bool HasSerializableChildren(SerializedProperty property)
        {
            return property.hasVisibleChildren && property.propertyType != SerializedPropertyType.ObjectReference &&
                   property.propertyType != SerializedPropertyType.ManagedReference && !IsCollection(property);
        }

        private static string GetValue(SerializedProperty property)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer: return property.longValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean: return property.boolValue ? "true" : "false";
                case SerializedPropertyType.Float: return property.doubleValue.ToString("R", CultureInfo.InvariantCulture);
                case SerializedPropertyType.String: return property.stringValue ?? string.Empty;
                case SerializedPropertyType.Color: return property.colorValue.ToString();
                case SerializedPropertyType.ObjectReference: return ObjectReference(property.objectReferenceValue);
                case SerializedPropertyType.LayerMask: return property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Enum: return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumDisplayNames.Length ? property.enumDisplayNames[property.enumValueIndex] : property.intValue.ToString(CultureInfo.InvariantCulture);
                case SerializedPropertyType.Vector2: return Vector(property.vector2Value.x, property.vector2Value.y);
                case SerializedPropertyType.Vector3: return Vector(property.vector3Value.x, property.vector3Value.y, property.vector3Value.z);
                case SerializedPropertyType.Vector4: return Vector(property.vector4Value.x, property.vector4Value.y, property.vector4Value.z, property.vector4Value.w);
                case SerializedPropertyType.Rect: return property.rectValue.ToString();
                case SerializedPropertyType.Character: return ((char)property.intValue).ToString();
                case SerializedPropertyType.AnimationCurve: return property.animationCurveValue == null ? string.Empty : property.animationCurveValue.length + " keys";
                case SerializedPropertyType.Bounds: return property.boundsValue.ToString();
                case SerializedPropertyType.Quaternion: return Vector(property.quaternionValue.x, property.quaternionValue.y, property.quaternionValue.z, property.quaternionValue.w);
                case SerializedPropertyType.ExposedReference: return ObjectReference(property.exposedReferenceValue);
                case SerializedPropertyType.Vector2Int: return property.vector2IntValue.ToString();
                case SerializedPropertyType.Vector3Int: return property.vector3IntValue.ToString();
                case SerializedPropertyType.RectInt: return property.rectIntValue.ToString();
                case SerializedPropertyType.BoundsInt: return property.boundsIntValue.ToString();
                case SerializedPropertyType.ManagedReference: return property.managedReferenceFullTypename ?? string.Empty;
                case SerializedPropertyType.Hash128: return property.hash128Value.ToString();
                default: return property.ToString();
            }
        }

        private static string GetTypeName(SerializedProperty property)
        {
            if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue != null)
                return property.objectReferenceValue.GetType().FullName;
            if (property.propertyType == SerializedPropertyType.ManagedReference && !string.IsNullOrEmpty(property.managedReferenceFullTypename))
                return property.managedReferenceFullTypename;
            return property.type;
        }

        private static string ObjectReference(UnityEngine.Object value)
        {
            if (value == null) return string.Empty;
            string path = AssetDatabase.GetAssetPath(value);
            if ((value is Texture2D || value is Sprite) && !string.IsNullOrEmpty(path))
            {
                return TextureFilePrefix + AssetPathToAbsolute(path);
            }
            return string.IsNullOrEmpty(path) ? value.name : path;
        }

        private static SerializedProperty FindElementProperty(SerializedProperty element, string relativePath)
        {
            if (relativePath == "Value") return element;
            string unityPath = relativePath.Replace("[", ".Array.data[");
            if (unityPath.StartsWith(".")) unityPath = unityPath.Substring(1);
            return element.FindPropertyRelative(unityPath);
        }

        private static bool TrySetValue(SerializedProperty property, string value, ScriptableObject owner, out string warning)
        {
            warning = null;
            try
            {
                switch (property.propertyType)
                {
                    case SerializedPropertyType.Integer: property.longValue = string.IsNullOrWhiteSpace(value) ? 0 : long.Parse(value, CultureInfo.InvariantCulture); return true;
                    case SerializedPropertyType.Boolean: property.boolValue = !string.IsNullOrWhiteSpace(value) && (value == "1" || bool.Parse(value)); return true;
                    case SerializedPropertyType.Float: property.doubleValue = string.IsNullOrWhiteSpace(value) ? 0d : double.Parse(value, CultureInfo.InvariantCulture); return true;
                    case SerializedPropertyType.String: property.stringValue = value ?? string.Empty; return true;
                    case SerializedPropertyType.Enum:
                        int enumIndex = Array.FindIndex(property.enumDisplayNames, name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase));
                        property.enumValueIndex = enumIndex >= 0 ? enumIndex : int.Parse(value, CultureInfo.InvariantCulture); return true;
                    case SerializedPropertyType.ObjectReference:
                        property.objectReferenceValue = ResolveObjectReference(property, value, owner, out warning);
                        return warning == null;
                    case SerializedPropertyType.Vector2: { var parsed = ParseVector(value, 2); property.vector2Value = new Vector2(parsed.x, parsed.y); return true; }
                    case SerializedPropertyType.Vector3: { var parsed = ParseVector(value, 3); property.vector3Value = new Vector3(parsed.x, parsed.y, parsed.z); return true; }
                    case SerializedPropertyType.Vector4: { float[] parts = ParseParts(value, 4); property.vector4Value = new Vector4(parts[0], parts[1], parts[2], parts[3]); return true; }
                    case SerializedPropertyType.Vector2Int: { float[] parts = ParseParts(value, 2); property.vector2IntValue = new Vector2Int((int)parts[0], (int)parts[1]); return true; }
                    case SerializedPropertyType.Vector3Int: { float[] parts = ParseParts(value, 3); property.vector3IntValue = new Vector3Int((int)parts[0], (int)parts[1], (int)parts[2]); return true; }
                    case SerializedPropertyType.Character: property.intValue = string.IsNullOrEmpty(value) ? 0 : value[0]; return true;
                    default: warning = $"Type '{property.propertyType}' is read-only in the basic importer."; return false;
                }
            }
            catch (Exception exception) { warning = exception.Message; return false; }
        }

        private static UnityEngine.Object ResolveObjectReference(SerializedProperty property, string value, ScriptableObject owner, out string warning)
        {
            warning = null;
            if (string.IsNullOrWhiteSpace(value)) return null;
            if (value.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                var explicitAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(value.Replace('\\', '/'));
                if (explicitAsset != null) return explicitAsset;
            }

            bool isSprite = property.type.IndexOf("Sprite", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isTexture = isSprite || property.type.IndexOf("Texture2D", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isTexture)
            {
                if (value.StartsWith(TextureFilePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string source = value.Substring(TextureFilePrefix.Length);
                    if (!Path.IsPathRooted(source)) source = Path.GetFullPath(source);
                    if (!File.Exists(source)) { warning = "Texture file was not found: " + source; return null; }
                    string existingAssetPath = source.Replace('\\', '/');
                    if (existingAssetPath.StartsWith(Application.dataPath.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                        existingAssetPath = "Assets" + existingAssetPath.Substring(Application.dataPath.Length).Replace('\\', '/');
                    var existingTexture = isSprite
                        ? (UnityEngine.Object)AssetDatabase.LoadAssetAtPath<Sprite>(existingAssetPath)
                        : AssetDatabase.LoadAssetAtPath<Texture2D>(existingAssetPath);
                    if (existingTexture != null) return existingTexture;
                    byte[] bytes = File.ReadAllBytes(source);
                    string embedded = EmbeddedTexturePrefix + Path.GetExtension(source) + ":" + Convert.ToBase64String(bytes);
                    return ResolveObjectReference(property, embedded, owner, out warning);
                }
                if (value.StartsWith(EmbeddedTexturePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string embedded = value.Substring(EmbeddedTexturePrefix.Length);
                    int separator = embedded.IndexOf(':');
                    if (separator <= 0) { warning = "Embedded texture payload is invalid."; return null; }
                    string extension = embedded.Substring(0, separator);
                    byte[] bytes;
                    try { bytes = Convert.FromBase64String(embedded.Substring(separator + 1)); }
                    catch (FormatException) { warning = "Embedded texture payload is invalid base64."; return null; }

                    string embeddedFolder = "Assets/Sprites/" + owner.name;
                    EnsureAssetFolder(embeddedFolder);
                    string hash;
                    using (var sha = SHA256.Create())
                        hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).Substring(0, 16).ToLowerInvariant();
                    string assetPath = embeddedFolder + "/ImportedTexture_" + hash + (extension.StartsWith(".") ? extension : "." + extension);
                    string absolutePath = AssetPathToAbsolute(assetPath);
                    // Embedded images are additive. Never replace an existing asset file during import.
                    if (!File.Exists(absolutePath))
                        File.WriteAllBytes(absolutePath, bytes);
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    var imported = isSprite
                        ? (UnityEngine.Object)AssetDatabase.LoadAssetAtPath<Sprite>(assetPath)
                        : AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                    if (imported != null) return imported;
                    warning = "Embedded texture was written but could not be imported: " + assetPath;
                    return null;
                }
                string folder = "Assets/Sprites/" + owner.name;
                string directPath = folder + "/" + value.TrimStart('/', '\\');
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(directPath);
                if (texture != null) return texture;

                if (AssetDatabase.IsValidFolder(folder))
                {
                    string fileName = System.IO.Path.GetFileNameWithoutExtension(value);
                    foreach (string guid in AssetDatabase.FindAssets(fileName + " t:Texture2D", new[] { folder }))
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), fileName, StringComparison.OrdinalIgnoreCase))
                            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    }
                }
                warning = $"Texture2D '{value}' was not found under '{folder}' ({Application.dataPath}/Sprites/{owner.name}).";
                return null;
            }

            warning = $"Asset '{value}' was not found.";
            return null;
        }

        private static void EnsureAssetFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            string name = Path.GetFileName(assetFolder);
            EnsureAssetFolder(parent);
            if (!AssetDatabase.IsValidFolder(assetFolder)) AssetDatabase.CreateFolder(parent, name);
        }

        private static string AssetPathToAbsolute(string assetPath)
        {
            string relative = assetPath.Replace('/', Path.DirectorySeparatorChar).Substring("Assets".Length)
                .TrimStart(Path.DirectorySeparatorChar);
            return Path.Combine(Application.dataPath, relative);
        }

        private static Vector3 ParseVector(string value, int count)
        {
            float[] parts = ParseParts(value, count);
            return new Vector3(parts[0], parts[1], count > 2 ? parts[2] : 0f);
        }

        private static float[] ParseParts(string value, int count)
        {
            string[] raw = (value ?? string.Empty).Trim('(', ')').Split(',');
            if (raw.Length < count) throw new FormatException($"Expected {count} comma-separated values.");
            var result = new float[count];
            for (int index = 0; index < count; index++) result[index] = float.Parse(raw[index], CultureInfo.InvariantCulture);
            return result;
        }

        private static string PropertySegment(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Value";
            int dot = path.LastIndexOf('.');
            string result = dot < 0 ? path : path.Substring(dot + 1);
            return result == "data" ? "Value" : result;
        }

        private static string Vector(params float[] values)
        {
            return string.Join(",", values.Select(value => value.ToString("R", CultureInfo.InvariantCulture)));
        }

        private readonly struct Cell
        {
            public Cell(string type, string value) { Type = type; Value = value; }
            public string Type { get; }
            public string Value { get; }
        }
    }
}
