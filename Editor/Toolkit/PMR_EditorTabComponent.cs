using PMR;
using UnityEditor;
using UnityEngine;

public interface IPMR_EditorTabComponent
{
    string TabId { get; }
    string DisplayName { get; }
    int Order { get; }
    bool IsVisible(UnityEngine.Object target);
    void Draw(UnityEngine.Object target, SerializedObject targetObject);
}
