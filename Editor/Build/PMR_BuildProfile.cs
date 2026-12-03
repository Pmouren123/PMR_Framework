using System;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    public enum PMR_AndroidPackageFormat { APK, AAB }

    [Serializable]
    public sealed class PMR_BuildProfile
    {
        [SerializeField] private ScriptingImplementation backend = ScriptingImplementation.IL2CPP;
        [SerializeField] private ManagedStrippingLevel stripping = ManagedStrippingLevel.Low;
        [SerializeField] private PMR_AndroidPackageFormat androidPackage = PMR_AndroidPackageFormat.APK;
        [SerializeField] private AndroidArchitecture androidArchitectures = AndroidArchitecture.ARM64;

        public ScriptingImplementation Backend { get => backend; set => backend = value; }
        public ManagedStrippingLevel Stripping { get => stripping; set => stripping = value; }
        public PMR_AndroidPackageFormat AndroidPackage { get => androidPackage; set => androidPackage = value; }
        public AndroidArchitecture AndroidArchitectures { get => androidArchitectures; set => androidArchitectures = value; }

        public PMR_BuildProfile() { }
        internal PMR_BuildProfile(ScriptingImplementation backend) { this.backend = backend; }
    }
}
