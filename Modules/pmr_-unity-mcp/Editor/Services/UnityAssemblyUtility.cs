// Copyright (C) PMR. Licensed under MIT.

using System;
using System.Collections.Generic;
using System.IO;
using ReflectionAssembly = System.Reflection.Assembly;
#if UNITY_6000_5_OR_NEWER
using UnityEditor.Compilation;
using UnityEngine.Assemblies;
#endif
using UnityEngine;

namespace PMR.UnityMCP.Editor.Services
{
    internal static class UnityAssemblyUtility
    {
        public static IEnumerable<ReflectionAssembly> GetLoadedAssemblies()
        {
#if UNITY_6000_5_OR_NEWER
            return CurrentAssemblies.GetLoadedAssemblies();
#else
            return AppDomain.CurrentDomain.GetAssemblies();
#endif
        }

#if UNITY_6000_5_OR_NEWER
        private static Dictionary<string, string> _compiledOutputPathsByName;
#endif

        public static void ResetCompiledAssemblyPathLookup()
        {
#if UNITY_6000_5_OR_NEWER
            _compiledOutputPathsByName = null;
#endif
        }

        public static string GetLoadedAssemblyPath(ReflectionAssembly assembly)
        {
            if (assembly == null)
                return null;

#if UNITY_6000_5_OR_NEWER
            var assemblyName = assembly.GetName().Name;
            if (!string.IsNullOrEmpty(assemblyName) &&
                GetCompiledOutputPathsByName().TryGetValue(assemblyName, out var compiledPath) &&
                !string.IsNullOrEmpty(compiledPath))
            {
                return compiledPath;
            }
#endif
            return GetAssemblyLocationFallback(assembly);
        }

#if UNITY_6000_5_OR_NEWER
        private static Dictionary<string, string> GetCompiledOutputPathsByName()
        {
            if (_compiledOutputPathsByName != null)
                return _compiledOutputPathsByName;

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var compiledAssembly in CompilationPipeline.GetAssemblies())
            {
                if (string.IsNullOrEmpty(compiledAssembly.name) ||
                    string.IsNullOrEmpty(compiledAssembly.outputPath) ||
                    map.ContainsKey(compiledAssembly.name))
                {
                    continue;
                }

                map.Add(compiledAssembly.name, ToFullPath(compiledAssembly.outputPath));
            }

            _compiledOutputPathsByName = map;
            return map;
        }

        private static string ToFullPath(string path)
        {
            if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path))
                return path;

            try
            {
                var projectRoot = Path.GetDirectoryName(Application.dataPath);
                return string.IsNullOrEmpty(projectRoot)
                    ? path
                    : Path.GetFullPath(Path.Combine(projectRoot, path));
            }
            catch (Exception)
            {
                return path;
            }
        }
#endif

        public static ReflectionAssembly LoadFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentException("Assembly path is required.", nameof(path));

#if UNITY_6000_5_OR_NEWER
            return CurrentAssemblies.LoadFromPath(path);
#else
            return ReflectionAssembly.Load(File.ReadAllBytes(path));
#endif
        }

        private static string GetAssemblyLocationFallback(ReflectionAssembly assembly)
        {
            var locationProperty = typeof(ReflectionAssembly).GetProperty("Location");
            return locationProperty?.GetValue(assembly, null) as string;
        }
    }
}
