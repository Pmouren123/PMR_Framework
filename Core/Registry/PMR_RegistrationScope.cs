using System;
using UnityEngine;

namespace PMR
{
    public enum PMR_RegistrationScope
    {
        Global,
        Scene
    }

    public readonly struct PMR_SystemRegistrationInfo
    {
        public PMR_SystemRegistrationInfo(PMR_RegistrationScope scope, string sceneName)
        {
            Scope = scope;
            SceneName = sceneName ?? string.Empty;
        }

        public PMR_RegistrationScope Scope { get; }
        public string SceneName { get; }
    }

    public readonly struct PMR_EventSubscriberInfo
    {
        public PMR_EventSubscriberInfo(string methodName, object target, PMR_RegistrationScope scope, string sceneName, int remainingInvocations)
        {
            MethodName = methodName ?? string.Empty;
            Target = target;
            Scope = scope;
            SceneName = sceneName ?? string.Empty;
            RemainingInvocations = remainingInvocations;
        }

        public string MethodName { get; }
        public object Target { get; }
        public PMR_RegistrationScope Scope { get; }
        public string SceneName { get; }
        public int RemainingInvocations { get; }
    }

    internal static class PMR_RegistrationScopeUtility
    {
        public static PMR_SystemRegistrationInfo FromTarget(object target)
        {
            GameObject gameObject = null;
            if (target is Component component) gameObject = component.gameObject;
            else if (target is GameObject targetGameObject) gameObject = targetGameObject;

            if (gameObject == null || !gameObject.scene.IsValid() || gameObject.scene.name == "DontDestroyOnLoad")
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);

            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, gameObject.scene.name);
        }

        public static PMR_EventSubscriberInfo FromDelegate(Delegate listener, int remainingInvocations,
            PMR_SystemRegistrationInfo registration)
        {
            string methodName = listener?.Method.DeclaringType == null
                ? listener?.Method.Name
                : listener.Method.DeclaringType.Name + "." + listener.Method.Name;
            return new PMR_EventSubscriberInfo(methodName, listener?.Target, registration.Scope,
                registration.SceneName, remainingInvocations);
        }
    }
}
