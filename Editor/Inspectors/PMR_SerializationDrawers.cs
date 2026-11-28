using System.Collections;
using System.Reflection;
using PMR;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(PMR_SerializableDictionary<,>), true)]
public sealed class PMR_SerializableDictionaryDrawer : PropertyDrawer
{
    private const float Gap = 4f;
    private const float ButtonWidth = 22f;
    private const float WarningHeight = 38f;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        SerializedProperty keys = property.FindPropertyRelative("keys");
        SerializedProperty values = property.FindPropertyRelative("values");

        if (keys == null || values == null)
        {
            EditorGUI.HelpBox(position, $"{label.text} 的序列化字段不完整。", MessageType.Error);
            return;
        }

        EditorGUI.BeginProperty(position, label, property);

        Rect headerRect = NextLine(ref position);
        int count = Mathf.Max(keys.arraySize, values.arraySize);
        var header = new GUIContent(label)
        {
            text = $"{label.text} ({count})"
        };
        property.isExpanded = EditorGUI.Foldout(headerRect, property.isExpanded, header, true);

        if (!property.isExpanded)
        {
            EditorGUI.EndProperty();
            return;
        }

        position.y += Gap;

        if (property.serializedObject.isEditingMultipleObjects)
        {
            EditorGUI.HelpBox(
                new Rect(position.x, position.y, position.width, WarningHeight),
                "字典暂不支持多对象同时编辑。",
                MessageType.Info);
            EditorGUI.EndProperty();
            return;
        }

        EditorGUI.BeginChangeCheck();
        bool normalizedSizes = keys.arraySize != count || values.arraySize != count;
        if (keys.arraySize != count) keys.arraySize = count;
        if (values.arraySize != count) values.arraySize = count;

        int oldIndent = EditorGUI.indentLevel;
        EditorGUI.indentLevel++;
        Rect contentRect = EditorGUI.IndentedRect(position);
        EditorGUI.indentLevel = 0;

        Rect columnsRect = new Rect(
            contentRect.x,
            contentRect.y,
            contentRect.width,
            EditorGUIUtility.singleLineHeight);
        GetColumnRects(columnsRect, out Rect keyHeader, out Rect valueHeader, out _);
        EditorGUI.LabelField(keyHeader, "键", EditorStyles.centeredGreyMiniLabel);
        EditorGUI.LabelField(valueHeader, "值", EditorStyles.centeredGreyMiniLabel);
        contentRect.y += EditorGUIUtility.singleLineHeight + Gap;

        int removeIndex = -1;
        bool hasDuplicate = false;
        bool hasNullKey = false;

        for (int i = 0; i < count; i++)
        {
            SerializedProperty key = keys.GetArrayElementAtIndex(i);
            SerializedProperty value = values.GetArrayElementAtIndex(i);
            float rowHeight = GetRowHeight(key, value);
            var rowRect = new Rect(contentRect.x, contentRect.y, contentRect.width, rowHeight);
            GetColumnRects(rowRect, out Rect keyRect, out Rect valueRect, out Rect removeRect);

            bool duplicate = IsDuplicate(keys, i);
            bool nullKey = IsNullKey(key);
            hasDuplicate |= duplicate;
            hasNullKey |= nullKey;

            if (duplicate || nullKey)
            {
                Color tint = EditorGUIUtility.isProSkin
                    ? new Color(0.62f, 0.24f, 0.18f, 0.32f)
                    : new Color(1f, 0.55f, 0.42f, 0.28f);
                EditorGUI.DrawRect(new Rect(keyRect.x - 2f, keyRect.y - 1f, keyRect.width + 4f, keyRect.height + 2f), tint);
            }

            EditorGUI.PropertyField(keyRect, key, GUIContent.none, true);
            EditorGUI.PropertyField(valueRect, value, GUIContent.none, true);

            GUIContent removeContent = EditorGUIUtility.IconContent("Toolbar Minus");
            removeContent.tooltip = "删除键值对";
            if (GUI.Button(removeRect, removeContent, EditorStyles.iconButton))
                removeIndex = i;

            contentRect.y += rowHeight + Gap;
        }

        var footerRect = new Rect(
            contentRect.x,
            contentRect.y,
            contentRect.width,
            EditorGUIUtility.singleLineHeight);
        EditorGUI.LabelField(footerRect, $"{count} 项", EditorStyles.miniLabel);

        GUIContent addContent = EditorGUIUtility.IconContent("Toolbar Plus");
        addContent.tooltip = "添加键值对";
        var addRect = new Rect(footerRect.xMax - ButtonWidth, footerRect.y, ButtonWidth, footerRect.height);
        bool add = GUI.Button(addRect, addContent, EditorStyles.iconButton);
        contentRect.y += EditorGUIUtility.singleLineHeight;

        if (hasDuplicate || hasNullKey)
        {
            contentRect.y += Gap;
            string message = hasDuplicate && hasNullKey
                ? "键不能为空；重复键保存时以后面的值为准。"
                : hasNullKey
                    ? "对象键不能为空。"
                    : "存在重复键；保存时以后面的值为准。";
            EditorGUI.HelpBox(
                new Rect(contentRect.x, contentRect.y, contentRect.width, WarningHeight),
                message,
                MessageType.Warning);
        }

        if (removeIndex >= 0)
        {
            DeleteArrayElement(keys, removeIndex);
            DeleteArrayElement(values, removeIndex);
        }
        else if (add)
        {
            keys.arraySize++;
            values.arraySize++;
        }

        bool changed = EditorGUI.EndChangeCheck() || normalizedSizes;
        EditorGUI.indentLevel = oldIndent;
        EditorGUI.EndProperty();

        if (changed)
        {
            string propertyPath = property.propertyPath;
            SerializedObject serializedObject = property.serializedObject;
            serializedObject.ApplyModifiedProperties();
            RefreshRuntimeDictionaries(serializedObject, propertyPath);
        }
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float height = EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded) return height;

        height += Gap;
        if (property.serializedObject.isEditingMultipleObjects)
            return height + WarningHeight;

        SerializedProperty keys = property.FindPropertyRelative("keys");
        SerializedProperty values = property.FindPropertyRelative("values");
        if (keys == null || values == null)
            return height + WarningHeight;

        height += EditorGUIUtility.singleLineHeight + Gap;
        int count = Mathf.Max(keys.arraySize, values.arraySize);
        bool hasInvalidKey = false;

        for (int i = 0; i < count; i++)
        {
            SerializedProperty key = i < keys.arraySize ? keys.GetArrayElementAtIndex(i) : null;
            SerializedProperty value = i < values.arraySize ? values.GetArrayElementAtIndex(i) : null;
            height += GetRowHeight(key, value) + Gap;

            if (key != null && (IsNullKey(key) || IsDuplicate(keys, i)))
                hasInvalidKey = true;
        }

        height += EditorGUIUtility.singleLineHeight;
        if (hasInvalidKey) height += Gap + WarningHeight;
        return height;
    }

    private static Rect NextLine(ref Rect position)
    {
        var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        position.y += EditorGUIUtility.singleLineHeight;
        return line;
    }

    private static float GetRowHeight(SerializedProperty key, SerializedProperty value)
    {
        float keyHeight = key == null
            ? EditorGUIUtility.singleLineHeight
            : EditorGUI.GetPropertyHeight(key, GUIContent.none, true);
        float valueHeight = value == null
            ? EditorGUIUtility.singleLineHeight
            : EditorGUI.GetPropertyHeight(value, GUIContent.none, true);
        return Mathf.Max(EditorGUIUtility.singleLineHeight, keyHeight, valueHeight);
    }

    private static void GetColumnRects(Rect row, out Rect key, out Rect value, out Rect button)
    {
        float fieldsWidth = Mathf.Max(0f, row.width - ButtonWidth - Gap * 2f);
        float keyWidth = fieldsWidth * 0.42f;
        float valueWidth = fieldsWidth - keyWidth;

        key = new Rect(row.x, row.y, keyWidth, row.height);
        value = new Rect(key.xMax + Gap, row.y, valueWidth, row.height);
        button = new Rect(value.xMax + Gap, row.y, ButtonWidth, EditorGUIUtility.singleLineHeight);
    }

    private static bool IsDuplicate(SerializedProperty keys, int index)
    {
        if (index < 0 || index >= keys.arraySize) return false;

        SerializedProperty candidate = keys.GetArrayElementAtIndex(index);
        for (int i = 0; i < keys.arraySize; i++)
        {
            if (i != index && SerializedProperty.DataEquals(candidate, keys.GetArrayElementAtIndex(i)))
                return true;
        }

        return false;
    }

    private static bool IsNullKey(SerializedProperty key)
    {
        return key.propertyType switch
        {
            SerializedPropertyType.ObjectReference => key.objectReferenceValue == null,
            SerializedPropertyType.ManagedReference => key.managedReferenceValue == null,
            _ => false
        };
    }

    private static void DeleteArrayElement(SerializedProperty array, int index)
    {
        int oldSize = array.arraySize;
        array.DeleteArrayElementAtIndex(index);
        if (array.arraySize == oldSize)
            array.DeleteArrayElementAtIndex(index);
    }

    private static void RefreshRuntimeDictionaries(SerializedObject serializedObject, string propertyPath)
    {
        foreach (Object target in serializedObject.targetObjects)
        {
            object value = GetTargetValue(target, propertyPath);
            if (value is ISerializationCallbackReceiver receiver)
                receiver.OnAfterDeserialize();

            EditorUtility.SetDirty(target);
        }
    }

    private static object GetTargetValue(object root, string propertyPath)
    {
        object current = root;
        string normalizedPath = propertyPath.Replace(".Array.data[", "[");
        string[] elements = normalizedPath.Split('.');

        foreach (string element in elements)
        {
            if (current == null) return null;

            int bracketIndex = element.IndexOf('[');
            if (bracketIndex < 0)
            {
                current = GetMemberValue(current, element);
                continue;
            }

            string memberName = element.Substring(0, bracketIndex);
            int endBracket = element.IndexOf(']', bracketIndex);
            if (endBracket < 0 ||
                !int.TryParse(element.Substring(bracketIndex + 1, endBracket - bracketIndex - 1), out int index))
                return null;

            current = GetIndexedValue(GetMemberValue(current, memberName), index);
        }

        return current;
    }

    private static object GetMemberValue(object source, string memberName)
    {
        for (System.Type type = source.GetType(); type != null; type = type.BaseType)
        {
            FieldInfo field = type.GetField(
                memberName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null) return field.GetValue(source);

            PropertyInfo property = type.GetProperty(
                memberName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property != null) return property.GetValue(source);
        }

        return null;
    }

    private static object GetIndexedValue(object source, int index)
    {
        if (source is IList list)
            return index >= 0 && index < list.Count ? list[index] : null;

        if (!(source is IEnumerable enumerable)) return null;

        IEnumerator enumerator = enumerable.GetEnumerator();
        for (int i = 0; i <= index; i++)
        {
            if (!enumerator.MoveNext()) return null;
        }

        return enumerator.Current;
    }
}

public abstract class PMR_SerializableTupleDrawerBase : PropertyDrawer
{
    protected abstract int ItemCount { get; }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        var headerRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        property.isExpanded = EditorGUI.Foldout(headerRect, property.isExpanded, label, true);
        if (!property.isExpanded)
        {
            EditorGUI.EndProperty();
            return;
        }

        int oldIndent = EditorGUI.indentLevel;
        EditorGUI.indentLevel++;
        float y = headerRect.yMax + EditorGUIUtility.standardVerticalSpacing;

        for (int i = 1; i <= ItemCount; i++)
        {
            SerializedProperty item = property.FindPropertyRelative($"item{i}");
            if (item == null) continue;

            float itemHeight = EditorGUI.GetPropertyHeight(item, true);
            var itemRect = new Rect(position.x, y, position.width, itemHeight);
            EditorGUI.PropertyField(itemRect, item, new GUIContent($"Item {i}"), true);
            y += itemHeight + EditorGUIUtility.standardVerticalSpacing;
        }

        EditorGUI.indentLevel = oldIndent;
        EditorGUI.EndProperty();
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float height = EditorGUIUtility.singleLineHeight;
        if (!property.isExpanded) return height;

        for (int i = 1; i <= ItemCount; i++)
        {
            SerializedProperty item = property.FindPropertyRelative($"item{i}");
            if (item == null) continue;
            height += EditorGUIUtility.standardVerticalSpacing + EditorGUI.GetPropertyHeight(item, true);
        }

        return height;
    }
}

[CustomPropertyDrawer(typeof(PMR_SerializableTuple<,>), true)]
public sealed class PMR_SerializableTuple2Drawer : PMR_SerializableTupleDrawerBase
{
    protected override int ItemCount => 2;
}

[CustomPropertyDrawer(typeof(PMR_SerializableTuple<,,>), true)]
public sealed class PMR_SerializableTuple3Drawer : PMR_SerializableTupleDrawerBase
{
    protected override int ItemCount => 3;
}

[CustomPropertyDrawer(typeof(PMR_SerializableTuple<,,,>), true)]
public sealed class PMR_SerializableTuple4Drawer : PMR_SerializableTupleDrawerBase
{
    protected override int ItemCount => 4;
}
