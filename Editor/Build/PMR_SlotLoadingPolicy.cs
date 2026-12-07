using System;
using System.Collections.Generic;
using PMR_Model;
using UnityEditor;

namespace PMR.Editor
{
    /// <summary>Applies the Slot backend before compilation. Build validation remains read-only.</summary>
    public static class PMR_SlotLoadingPolicy
    {
        public const string CustomLoaderDefine = "PMR_SLOT_CUSTOM_LOADER";

        /// <summary>Apply only resource loading to the current Unity target without changing native build profiles.</summary>
        public static void ApplySelected()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("Wait until Unity is idle in Edit Mode before applying Slot resource loading.");
            var settings = PMR_Setting.instance;
            ValidateBackend(settings.SlotAssetBackend);
            settings.SaveSettings();
            Apply(settings.SlotAssetBackend, EditorUserBuildSettings.activeBuildTarget);
        }

        public static void ValidateBackend(PMR_SlotAssetBackend backend)
        {
            if (!Enum.IsDefined(typeof(PMR_SlotAssetBackend), backend))
                throw new ArgumentOutOfRangeException(nameof(backend), backend, "Unsupported Slot resource loader.");
        }

        public static PMR_SlotAssetBackend GetAppliedBackend(BuildTarget target)
        {
            var symbols = GetSymbols(target);
            return symbols.Contains(CustomLoaderDefine) ? PMR_SlotAssetBackend.Custom : PMR_SlotAssetBackend.Addressables;
        }

        internal static void Apply(PMR_SlotAssetBackend backend, BuildTarget target)
        {
            ValidateBackend(backend);
            if (GetAppliedBackend(target) == backend) return;
            var symbols = GetSymbols(target);
            symbols.RemoveAll(symbol => symbol == CustomLoaderDefine);
            if (backend == PMR_SlotAssetBackend.Custom) symbols.Add(CustomLoaderDefine);
            PMR_PlayerBuildSettings.SetDefines(target, string.Join(";", symbols));
        }

        internal static void CollectMismatches(PMR_SlotAssetBackend backend, BuildTarget target, List<string> errors)
        {
            ValidateBackend(backend);
            if (GetAppliedBackend(target) != backend)
                errors.Add("Slot resource loader differs from PMR_Setting (expected " + backend + "). Apply the settings before building.");
        }

        private static List<string> GetSymbols(BuildTarget target) => new List<string>(
            (PMR_PlayerBuildSettings.GetDefines(target) ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
    }
}
