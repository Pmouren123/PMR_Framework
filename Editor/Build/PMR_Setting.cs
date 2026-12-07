using System;
using UnityEditor;
using UnityEngine;
using PMR_Model;

namespace PMR.Editor
{
    /// <summary>Project build policy. Applying a profile writes Unity's actual Project Settings.</summary>
    [FilePath("ProjectSettings/PMR_Setting.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class PMR_Setting : ScriptableSingleton<PMR_Setting>
    {
        [SerializeField] private PMR_BuildPlatform target = PMR_BuildPlatform.Windows;
        [SerializeField] private PMR_SlotAssetBackend slotAssetBackend = PMR_SlotAssetBackend.Addressables;
        [SerializeField] private string slotLoaderId;
        [SerializeField] private PMR_BuildProfile android = new PMR_BuildProfile();
        [SerializeField] private PMR_BuildProfile ios = new PMR_BuildProfile();
        [SerializeField] private PMR_BuildProfile windows = new PMR_BuildProfile(ScriptingImplementation.Mono2x);
        [SerializeField] private PMR_BuildProfile macos = new PMR_BuildProfile(ScriptingImplementation.Mono2x);
        [SerializeField] private PMR_BuildProfile webgl = new PMR_BuildProfile();

        public PMR_BuildPlatform Target { get => target; set => target = value; }
        public PMR_SlotAssetBackend SlotAssetBackend
        {
            get => string.IsNullOrEmpty(slotLoaderId) ? slotAssetBackend : PMR_SlotLoaderRegistry.Get(slotLoaderId).Backend;
            set
            {
                PMR_SlotLoadingPolicy.ValidateBackend(value);
                slotAssetBackend = value;
                slotLoaderId = value == PMR_SlotAssetBackend.Addressables ? PMR_SlotLoaderRegistry.AddressablesId : PMR_SlotLoaderRegistry.CustomerId;
            }
        }
        public string SlotLoaderId
        {
            get
            {
                if (!string.IsNullOrEmpty(slotLoaderId)) return slotLoaderId;
                PMR_SlotLoadingPolicy.ValidateBackend(slotAssetBackend);
                // Legacy Custom projects may already have a module activation symbol applied.
                if (slotAssetBackend == PMR_SlotAssetBackend.Custom)
                {
                    string applied = PMR_SlotLoadingPolicy.GetAppliedLoaderId(EditorUserBuildSettings.activeBuildTarget);
                    return PMR_SlotLoaderRegistry.Get(applied).Backend == PMR_SlotAssetBackend.Custom ? applied : PMR_SlotLoaderRegistry.CustomerId;
                }
                return PMR_SlotLoaderRegistry.AddressablesId;
            }
            set
            {
                var config = PMR_SlotLoaderRegistry.Get(value);
                slotLoaderId = config.Id;
                slotAssetBackend = config.Backend;
            }
        }

        public PMR_BuildProfile GetProfile(PMR_BuildPlatform platform)
        {
            switch (platform)
            {
                case PMR_BuildPlatform.Android: return android;
                case PMR_BuildPlatform.IOS: return ios;
                case PMR_BuildPlatform.Windows: return windows;
                case PMR_BuildPlatform.MacOS: return macos;
                case PMR_BuildPlatform.WebGL: return webgl;
                default: throw new ArgumentOutOfRangeException(nameof(platform), platform, "Unsupported PMR build platform.");
            }
        }

        public void SaveSettings() => Save(true);
    }
}
