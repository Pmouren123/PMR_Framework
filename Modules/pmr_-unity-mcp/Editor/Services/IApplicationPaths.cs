// Copyright (C) PMR. Licensed under MIT.

namespace PMR.UnityMCP.Editor.Services
{
    internal interface IApplicationPaths
    {
        string ProjectPath { get; }
        string AssetsPath { get; }
        string TempPath { get; }
        string DataPath { get; }
        string PersistentDataPath { get; }
    }
}
