using System;

namespace PMR
{
    public readonly struct PMR_RuntimeContextScope : IDisposable
    {
        private readonly PMR_RegistrationScope previousScope;
        private readonly string previousSceneName;
        private readonly PMR_ServiceContainer previousServices;

        internal PMR_RuntimeContextScope(PMR_RegistrationScope scope, string sceneName, PMR_ServiceContainer services)
        {
            previousScope = PMR_RuntimeContext.CurrentScope;
            previousSceneName = PMR_RuntimeContext.CurrentSceneName;
            previousServices = PMR_RuntimeContext.CurrentServices;
            PMR_RuntimeContext.CurrentScope = scope;
            PMR_RuntimeContext.CurrentSceneName = sceneName ?? string.Empty;
            PMR_RuntimeContext.CurrentServices = services;
        }

        public void Dispose()
        {
            PMR_RuntimeContext.CurrentScope = previousScope;
            PMR_RuntimeContext.CurrentSceneName = previousSceneName;
            PMR_RuntimeContext.CurrentServices = previousServices;
        }
    }

    public static class PMR_RuntimeContext
    {
        [ThreadStatic] private static PMR_RegistrationScope currentScope;
        [ThreadStatic] private static string currentSceneName;
        [ThreadStatic] private static PMR_ServiceContainer currentServices;

        public static PMR_RegistrationScope CurrentScope
        {
            get => currentScope;
            internal set => currentScope = value;
        }

        public static string CurrentSceneName
        {
            get => currentSceneName ?? string.Empty;
            internal set => currentSceneName = value ?? string.Empty;
        }

        public static PMR_ServiceContainer CurrentServices
        {
            get => currentServices;
            internal set => currentServices = value;
        }

        public static PMR_RuntimeContextScope Push(PMR_RegistrationScope scope, string sceneName,
            PMR_ServiceContainer services)
        {
            return new PMR_RuntimeContextScope(scope, sceneName, services);
        }
    }
}
