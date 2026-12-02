using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal sealed class EditorCommandPathMappingGUI : IDisposable
    {
        private SerializedObject serialized;
        private Vector2 scroll;

        internal void Draw(Type commandType)
        {
            if (!EditorCommandPathMappingStore.IsEnabled(commandType)) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var config = EditorCommandPathMappingStore.Load(commandType);
                EditorGUILayout.LabelField("名称 → 路径", EditorStyles.boldLabel);
                if (config == null)
                {
                    EditorGUILayout.HelpBox("为此命令创建独立的映射 SO。输入名称时会自动替换为配置的路径；未命中时仍使用原参数。", MessageType.Info);
                    if (GUILayout.Button("创建此命令的路径映射 SO"))
                    {
                        config = EditorCommandPathMappingStore.CreateOrLoad(commandType);
                        EditorGUIUtility.PingObject(config);
                    }
                }
                if (config != null)
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.ObjectField("映射 SO", config, typeof(EditorCommandPathMappingConfig), false);
                    if (serialized == null || serialized.targetObject != config)
                    {
                        Dispose();
                        serialized = new SerializedObject(config);
                    }
                    serialized.Update();
                    scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MaxHeight(220));
                    EditorGUILayout.PropertyField(serialized.FindProperty("mappings"), new GUIContent("路径映射"), true);
                    EditorGUILayout.EndScrollView();
                    if (serialized.ApplyModifiedProperties()) AssetDatabase.SaveAssetIfDirty(config);
                    foreach (string error in config.GetValidationErrors().Take(5))
                        EditorGUILayout.HelpBox(error, MessageType.Warning);
                }
                EditorGUILayout.SelectableLabel(EditorCommandPathMappingStore.GetAssetPath(commandType), EditorStyles.wordWrappedMiniLabel, GUILayout.Height(32));
            }
        }

        public void Dispose()
        {
            serialized?.Dispose();
            serialized = null;
        }
    }
}
