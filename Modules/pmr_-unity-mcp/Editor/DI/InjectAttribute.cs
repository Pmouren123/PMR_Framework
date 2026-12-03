// Copyright (C) PMR. Licensed under MIT.

using System;

namespace PMR.UnityMCP.Editor.DI
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    internal sealed class InjectAttribute : Attribute
    {
    }
}
