using UnityEditor;
using UnityEngine;

/// <summary>PMR_Sorting 的 sortingLayerName 字段显示为 SortingLayer 下拉框</summary>
[CustomPropertyDrawer(typeof(PMR_SortingLayerAttribute))]
public class PMR_SortingLayerDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }

        var layers = SortingLayer.layers;
        var names = new string[layers.Length];
        int selectedIndex = 0;

        for (int i = 0; i < layers.Length; i++)
        {
            names[i] = layers[i].name;
            if (layers[i].name == property.stringValue)
                selectedIndex = i;
        }

        // 确保默认值 "Default" 能被选中
        if (string.IsNullOrEmpty(property.stringValue))
        {
            property.stringValue = "Default";
            property.serializedObject.ApplyModifiedProperties();
        }

        EditorGUI.BeginChangeCheck();
        selectedIndex = EditorGUI.Popup(position, label.text, selectedIndex, names);
        if (EditorGUI.EndChangeCheck() && selectedIndex >= 0 && selectedIndex < layers.Length)
        {
            property.stringValue = layers[selectedIndex].name;
            property.serializedObject.ApplyModifiedProperties();
            PMR_Sorting.s_EditorDirty = true;
        }
    }
}
