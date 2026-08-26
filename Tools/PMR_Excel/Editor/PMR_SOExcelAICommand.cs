using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    [InitializeOnLoad]
    internal static class PMR_SOExcelAICommand
    {
        static PMR_SOExcelAICommand()
        {
            RegisterWithCli();
            EditorApplication.delayCall += RegisterWithCli;
        }

        private static void RegisterWithCli()
        {
            var cliType = FindCliType();
            var register = cliType?.GetMethod("RegisterCommand", BindingFlags.Public | BindingFlags.Static);
            register?.Invoke(null, new object[]
            {
                "excel-export",
                "excel-export <output.xlsx> <Assets/SO.asset> [...] [--hidden] [--script] [--display]",
                (Action<string[]>)Execute
            });
            if (register != null) EditorApplication.delayCall -= RegisterWithCli;
        }

        private static Type FindCliType()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType("PMR_CLI.PMR_CLIWindow");
                if (type != null) return type;
            }
            return null;
        }

        private static void Execute(string[] args)
        {
            if (args == null || args.Length < 2)
                throw new ArgumentException("Usage: excel-export <output.xlsx> <Assets/SO.asset> [...] [--hidden] [--script] [--display]");

            string outputPath = args[0];
            var assetPaths = new List<string>();
            var options = new PMR_SOExcelScanOptions();
            for (int index = 1; index < args.Length; index++)
            {
                switch (args[index].ToLowerInvariant())
                {
                    case "--hidden": options.IncludeHiddenFields = true; break;
                    case "--script": options.IncludeScriptReference = true; break;
                    case "--display": options.UseDisplayNames = true; break;
                    default: assetPaths.Add(args[index]); break;
                }
            }

            var result = PMR_SOExcelReflection.ExportByAssetPaths(assetPaths, outputPath, options);
            AssetDatabase.Refresh();
            string message = $"[PMR Excel] Exported {result.ExportedAssets} asset(s) to '{result.OutputPath}'.";
            if (result.Warnings.Count > 0)
                message += " Warnings: " + string.Join(" | ", result.Warnings);
            Debug.Log(result.Warnings.Count == 0 ? message : "[PMR Excel] " + message);
        }
    }
}
