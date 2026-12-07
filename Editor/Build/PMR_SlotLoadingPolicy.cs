using System;
using System.Collections.Generic;
using System.Linq;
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
            var selected = settings.SlotLoaderId;
            PMR_SlotLoaderRegistry.Get(selected).Validate(EditorUserBuildSettings.activeBuildTarget);
            settings.SlotLoaderId = selected; // Persist a stable identity after legacy migration.
            settings.SaveSettings();
            Apply(selected, EditorUserBuildSettings.activeBuildTarget);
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
            Apply(backend == PMR_SlotAssetBackend.Addressables ? PMR_SlotLoaderRegistry.AddressablesId : PMR_SlotLoaderRegistry.CustomerId, target);
        }

        public static string GetAppliedLoaderId(BuildTarget target) => PMR_SlotLoaderRegistry.Identify(GetSymbols(target));

        internal static void Apply(string loaderId, BuildTarget target)
        {
            PMR_SlotLoaderRegistry.Get(loaderId).Validate(target);
            var current = GetSymbols(target);
            var desired = PMR_SlotLoaderRegistry.BuildDefines(loaderId, current);
            if (new HashSet<string>(current).SetEquals(desired)) return;
            PMR_PlayerBuildSettings.SetDefines(target, string.Join(";", desired));
        }

        public static bool IsApplied(string loaderId, BuildTarget target)
        {
            var current = GetSymbols(target);
            return new HashSet<string>(current.Where(symbol => !string.IsNullOrEmpty(symbol)))
                .SetEquals(PMR_SlotLoaderRegistry.BuildDefines(loaderId, current));
        }

        internal static void CollectMismatches(string loaderId, BuildTarget target, List<string> errors)
        {
            try
            {
                PMR_SlotLoaderRegistry.Get(loaderId).Validate(target);
                if (!IsApplied(loaderId, target)) errors.Add("Slot loader differs from PMR_Setting (expected " + loaderId + "). Apply resource loading settings.");
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException) { errors.Add(exception.Message); }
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
