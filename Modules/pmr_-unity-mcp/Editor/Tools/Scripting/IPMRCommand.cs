// Copyright (C) PMR. Licensed under MIT.

namespace PMR.UnityMCP.Editor.Tools.Scripting
{
    /// <summary>
    /// Implement this in a code snippet passed to <c>execute_code</c> to opt into
    /// the structured execution path: automatic Undo registration, change tracking,
    /// and structured log capture.
    ///
    /// Template:
    /// <code>
    /// using UnityEngine;
    /// using UnityEditor;
    /// using PMR.UnityMCP.Editor.Tools.Scripting;
    ///
    /// public class CommandScript : IPMRCommand
    /// {
    ///     public void Execute(ExecutionContext ctx)
    ///     {
    ///         var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
    ///         ctx.RegisterObjectCreation(go);          // Undo + tracking
    ///         ctx.Log("Created {0}", go.name);
    ///     }
    /// }
    /// </code>
    /// </summary>
    public interface IPMRCommand
    {
        void Execute(ExecutionContext ctx);
    }
}
