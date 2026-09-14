using PMR;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PMR_UIFader))]
public class PMR_UIFaderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.HelpBox("可挂到任意 UI 物体。面板通过 Fader 挂槽引用本组件，留空则普通开启/关闭。禁用此组件，或取消勾选淡入/淡出，即立即显示/隐藏。", MessageType.Info);

        DrawFadeSection("淡入", "useFadeIn", "fadeInDuration", "fadeInCurve");
        EditorGUILayout.Space(4f);
        DrawFadeSection("淡出", "useFadeOut", "fadeOutDuration", "fadeOutCurve");

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawFadeSection(string label, string enabledProperty, string durationProperty, string curveProperty)
    {
        SerializedProperty enabled = serializedObject.FindProperty(enabledProperty);
        EditorGUILayout.PropertyField(enabled, new GUIContent(label));
        if (!enabled.boolValue)
            return;

        EditorGUI.indentLevel++;
        EditorGUILayout.PropertyField(serializedObject.FindProperty(durationProperty), new GUIContent("时长"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty(curveProperty), new GUIContent("曲线"));
        EditorGUI.indentLevel--;
    }
}
