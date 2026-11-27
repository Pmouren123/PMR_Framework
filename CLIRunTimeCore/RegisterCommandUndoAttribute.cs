using System;

namespace PMR
{
    /// <summary>
    /// Opts a BaseCommand into CLI/editor Undo history using its implemented Undo().
    /// Each successful execution captures a shallow copy of the Command's fields.
    /// Explicit ICliUndoSource receipts take precedence over this attribute.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
    public sealed class RegisterCommandUndoAttribute : Attribute
    {
    }
}
