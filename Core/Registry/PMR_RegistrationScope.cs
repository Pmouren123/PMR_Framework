using System;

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

#if UNITY_EDITOR || PMR_EVENT_DIAGNOSTICS
    public readonly struct PMR_EventSubscriberInfo
    {
        public PMR_EventSubscriberInfo(string methodName, object target, int remainingInvocations)
            : this(methodName, target, remainingInvocations, null)
        {
        }

        public PMR_EventSubscriberInfo(string methodName, object target, int remainingInvocations, Type declaringType)
        {
            MethodName = methodName ?? string.Empty;
            Target = target;
            RemainingInvocations = remainingInvocations;
            DeclaringType = declaringType;
        }

        public string MethodName { get; }
        public object Target { get; }
        public int RemainingInvocations { get; }
        public Type DeclaringType { get; }
        internal static PMR_EventSubscriberInfo FromDelegate(Delegate listener, int remainingInvocations)
        {
            string methodName = listener?.Method.DeclaringType == null
                ? listener?.Method.Name
                : listener.Method.DeclaringType.Name + "." + listener.Method.Name;
            return new PMR_EventSubscriberInfo(methodName, listener?.Target, remainingInvocations, listener?.Method.DeclaringType);
        }
    }
#endif
}
