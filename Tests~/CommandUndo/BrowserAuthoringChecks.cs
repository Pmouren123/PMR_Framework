using System;
using System.IO;
using System.Linq;
using PMR.Editor;
using UnityEngine;

internal static class BrowserAuthoringChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("Browser authoring: " + message);
    }

    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("Browser authoring accepted: " + message);
    }

    internal static void Run()
    {
        var layout = new CliCommandBrowserLayout();
        var root = layout.CreateFolder("调试工具");
        var child = layout.CreateFolder("面板", root.id);
        var other = layout.CreateFolder("独立目录");
        var grandchild = layout.CreateFolder("子目录", child.id);
        Check(layout.GetPath(grandchild.id) == "调试工具/面板/子目录", "nested path");
        Reject(() => layout.CreateFolder(" 调试工具 "), "duplicate sibling folder");
        Reject(() => layout.CreateFolder("a/b"), "slash in folder name");
        Reject(() => layout.CreateFolder(""), "empty folder name");
        Reject(() => layout.CreateFolder("child", "missing"), "missing parent");
        layout.CreateFolder("面板", other.id);
        layout.AddCommand(child.id, "PMRFrameworkEditor::PMR.Editor.ToolBarUseCommand");
        layout.AddCommand(child.id, "PMRFrameworkEditor::PMR.Editor.ToolBarUseCommand");
        layout.AddCommand(grandchild.id, "type:Game.Editor.NewCommand");
        layout.AddCommand(other.id, "PMRFrameworkEditor::PMR.Editor.ToolBarUseCommand");
        Check(layout.shortcuts.Count == 3, "shortcut additions are idempotent and allow multiple folders");
        string json = JsonUtility.ToJson(layout);
        var restored = JsonUtility.FromJson<CliCommandBrowserLayout>(json);
        Check(restored.Find(child.id).parentId == root.id && restored.shortcuts.Count == 3, "layout persistence round trip");
        restored.DeleteFolder(root.id);
        Check(restored.Find(root.id) == null && restored.Find(child.id) == null && restored.Find(grandchild.id) == null,
            "folder deletion removes descendants");
        Check(restored.Find(other.id) != null && restored.shortcuts.Count == 1 && restored.shortcuts[0].folderId == other.id,
            "folder deletion preserves unrelated folders and command references");
        restored.RemoveCommand(other.id, restored.shortcuts[0].commandKey);
        Check(restored.shortcuts.Count == 0, "remove shortcut without deleting folder");
        Reject(() => restored.AddCommand(root.id, "command"), "cannot add to deleted folder");
        string template = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Templates", "EditorCommand.cs.txt"));
        string source = CliCommandScriptTemplate.Build(template, true, "EditorCommand", "Game.Editor", "test.command", "<路径>", "说明\n\"引用\"", null, true);
        Check(source.Contains("global::PMR.CliContext") && source.Contains("global::PMR.Editor.EditorCommandPathMapping") &&
            source.Contains("说明\\n\\\"引用\\\"") && !source.Contains("{{"), "editor template and escaped strings");
        Reject(() => CliCommandScriptTemplate.Build(template, true, "class", "", "test", "", "", null, false), "keyword class name");
        Reject(() => CliCommandScriptTemplate.Build(template, true, "Valid", "bad namespace", "test", "", "", null, false), "invalid namespace");
        Reject(() => CliCommandScriptTemplate.Build(template, true, "Valid", "", "/test", "", "", null, false), "slash-prefixed command name");
        Console.WriteLine("PASS: browser folder hierarchy, persistence, safe deletion and command template validation");
    }

    internal static void GenerateTemplates(string directory)
    {
        foreach (bool editor in new[] { false, true })
            foreach (bool namespaced in new[] { false, true })
            {
                string name = (editor ? "GeneratedEditor" : "GeneratedCLI") + (namespaced ? "Namespaced" : "Global");
                string template = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Templates", editor ? "EditorCommand.cs.txt" : "CLICommand.cs.txt"));
                string source = CliCommandScriptTemplate.Build(template, editor, name, namespaced ? "PMR_TemplateChecks" : "",
                    "test." + name, "<参数>", "描述\n\"参数\"", "PMR_TemplateChecks.TemplateHost", namespaced);
                File.WriteAllText(Path.Combine(directory, name + ".cs"), source);
            }
        Console.WriteLine("Generated 4 browser CLICommand/EditorCommand template variants for compilation.");
    }
}
