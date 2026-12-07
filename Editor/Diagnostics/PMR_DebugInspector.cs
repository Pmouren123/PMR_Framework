using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using PMR;
using PMR_Command;
using PMR_Model;
using PMR_System;
using UnityEditor;
using UnityEngine;

namespace PMR.Editor
{
    internal static class PMR_DebugInspector
    {
        public const int DefaultLimit = 200;
        public const int MaxLimit = 1000;
        public const int MaxFields = 80;
        public const int MaxDataKeys = 40;
        public const int MaxSubscribers = 200;
        public const int MaxValueLength = 256;
        public const int MaxCollectionItems = 8;
        public const int MaxValueDepth = 2;

        public static PMR_Framework FindFramework()
        {
#if UNITY_2023_1_OR_NEWER
            return UnityEngine.Object.FindAnyObjectByType<PMR_Framework>();
#else
            return UnityEngine.Object.FindObjectOfType<PMR_Framework>();
#endif
        }

        public static PMR_SystemMgr FindSystemManager()
        {
            PMR_Framework framework = FindFramework();
            return framework != null ? framework.SystemMgr : null;
        }

        public static PMR_ModelMgr FindModelManager()
        {
            PMR_Framework framework = FindFramework();
            return framework != null ? framework.ModelMgr : null;
        }

        public static int ClampLimit(int limit)
        {
            if (limit <= 0)
                return DefaultLimit;
            return Math.Min(limit, MaxLimit);
        }

        public static string NormalizeScope(string scope)
        {
            scope = string.IsNullOrWhiteSpace(scope) ? "all" : scope.Trim().ToLowerInvariant();
            return scope == "all" || scope == "global" || scope == "scene" ? scope : null;
        }

        public static bool MatchesScope(string scope, PMR_RegistrationScope registrationScope)
        {
            if (scope == "global")
                return registrationScope != PMR_RegistrationScope.Scene;
            if (scope == "scene")
                return registrationScope == PMR_RegistrationScope.Scene;
            return true;
        }

        public static bool MatchesScene(string sceneFilter, PMR_RegistrationScope registrationScope, string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneFilter))
                return true;
            if (registrationScope != PMR_RegistrationScope.Scene)
                return false;
            return PMR_DebugPanelUtility.ContainsIgnoreCase(sceneName, sceneFilter);
        }

        public static bool ContainsQuery(string query, params string[] values)
        {
            if (string.IsNullOrWhiteSpace(query))
                return true;

            for (int i = 0; i < values.Length; i++)
            {
                if (PMR_DebugPanelUtility.ContainsIgnoreCase(values[i], query))
                    return true;
            }

            return false;
        }

        public static bool MatchesId(string id, params string[] values)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;

            string trimmed = id.Trim();
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(values[i]) &&
                    string.Equals(values[i].Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public static List<PMR_DebugSystemItem> CollectSystems(
            string scope, string scene, string query, bool includeState, bool registeredOnly, int limit)
        {
            var items = new List<PMR_DebugSystemItem>();
            var seen = new HashSet<Type>();
            PMR_SystemMgr manager = FindSystemManager();
            Dictionary<Type, MonoScript> scripts = includeState ? new Dictionary<Type, MonoScript>() : null;

            if (manager != null)
            {
                IReadOnlyList<ISystem> systems = manager.Systems;
                for (int i = 0; i < systems.Count; i++)
                {
                    ISystem system = systems[i];
                    if (system == null)
                        continue;

                    Type type = system.GetType();
                    seen.Add(type);
                    PMR_DebugSystemItem item = ToSystemItem(type, system, manager, includeState, scripts);
                    if (MatchesSystem(item, scope, scene, query))
                        items.Add(item);
                }
            }

            if (!registeredOnly)
            {
                foreach (Type type in TypeCache.GetTypesDerivedFrom<PMR_BaseSystem>())
                {
                    if (type == null || type.IsAbstract || type.IsGenericTypeDefinition || seen.Contains(type))
                        continue;

                    PMR_DebugSystemItem item = ToSystemItem(type, null, manager, includeState, scripts);
                    if (MatchesSystem(item, scope, scene, query))
                        items.Add(item);
                }
            }

            items.Sort(CompareSystems);
            if (items.Count > limit)
                items.RemoveRange(limit, items.Count - limit);
            return items;
        }

        public static List<PMR_DebugEventItem> CollectEvents(
            string query, bool includeState, int limit, string scope = "all", string scene = null)
        {
            var items = new List<PMR_DebugEventItem>();
            foreach (var center in PMR_EventCenterDiagnostics.LiveCenters())
            {
                if (!MatchesScope(scope, center.Scope) || !MatchesScene(scene, center.Scope, center.FrameworkKey)) continue;
                foreach (var pair in center.Events)
                {
                    var eventType = pair.Value.GetType();
                    bool generic = eventType.IsGenericType && eventType.GetGenericTypeDefinition() == typeof(PMR_Event<>);
                    var item = ToEventItem(center.GetType(), pair.Key, generic,
                        generic ? eventType.GetGenericArguments()[0].Name : string.Empty,
                        pair.Value, pair.Value.GetSubscribers(), includeState);
                    item.scope = ScopeName(center.Scope);
                    item.sceneName = center.FrameworkKey;
                    item.id = PMR_EventCenterDiagnostics.OwnerId(center) + ":" + item.id;
                    if (ContainsQuery(query, item.id, item.center, item.fieldName, item.payloadType)) items.Add(item);
                }
            }
            IReadOnlyList<Assembly> assemblies = PMR_DebugPanelUtility.GetLoadedAssemblies();
            for (int i = 0; i < assemblies.Count; i++)
            {
                Assembly assembly = assemblies[i];
                if (PMR_DebugPanelUtility.IsSystemAssembly(assembly))
                    continue;

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException)
                {
                    continue;
                }

                for (int typeIndex = 0; typeIndex < types.Length; typeIndex++)
                    if ((scope == "all" || string.IsNullOrEmpty(scope)) && string.IsNullOrEmpty(scene))
                        ScanEventFields(types[typeIndex], items, query, includeState);
            }

            items.Sort(CompareEvents);
            if (items.Count > limit)
                items.RemoveRange(limit, items.Count - limit);
            return items;
        }

        public static List<PMR_DebugModelItem> CollectModels(
            string scope, string scene, string query, bool includeState, bool registeredOnly, int limit,
            string id = null)
        {
            var items = new List<PMR_DebugModelItem>();
            var seen = new HashSet<Type>();
            var instances = new Dictionary<string, object>();
            PMR_ModelMgr manager = FindModelManager();
            Dictionary<Type, MonoScript> scripts = includeState ? new Dictionary<Type, MonoScript>() : null;

            if (manager != null)
            {
                foreach (object model in manager.GetAllModels())
                {
                    if (model == null)
                        continue;

                    Type type = model.GetType();
                    seen.Add(type);
                    PMR_SystemRegistrationInfo registration = manager.GetRegistration(model);
                    PMR_DebugModelItem item = ToModelItem(type, model, registration);
                    if (MatchesModel(item, scope, scene, query) && MatchesModelId(item, id))
                    {
                        items.Add(item);
                        instances[item.id] = model;
                    }
                }
            }

            if (!registeredOnly)
            {
                foreach (Type type in TypeCache.GetTypesDerivedFrom<PMR_BaseModel>())
                {
                    if (type == null || type.IsAbstract || type.IsGenericTypeDefinition || seen.Contains(type))
                        continue;

                    PMR_DebugModelItem item = ToModelItem(
                        type, null, ReadDeclaredModelRegistration(type));
                    if (MatchesModel(item, scope, scene, query) && MatchesModelId(item, id))
                        items.Add(item);
                }
            }

            items.Sort(CompareModels);
            if (items.Count > limit)
                items.RemoveRange(limit, items.Count - limit);

            // Read values only after identity, filters and limit have selected the requested Models.
            if (includeState)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    PMR_DebugModelItem item = items[i];
                    if (!instances.TryGetValue(item.id, out object instance))
                        continue;
                    item.scriptPath = LocateScriptPath(instance.GetType(), scripts);
                    CollectFields(instance, item.fields);
                    CollectModelProperties(instance, item.properties);
                    CollectDataStore(instance as PMR_BaseModel, item.data);
                }
            }
            return items;
        }

        private static bool MatchesModelId(PMR_DebugModelItem item, string id)
        {
            return string.IsNullOrWhiteSpace(id) || MatchesId(id, item.id, item.typeName, item.fullName, item.alias);
        }

        public static PMR_BaseModel FindLiveModel(string id)
        {
            PMR_ModelMgr manager = FindModelManager();
            if (manager == null) return null;
            foreach (object model in manager.GetAllModels())
                if (model is PMR_BaseModel live &&
                    BuildModelId(model.GetType(), manager.GetRegistration(model), true) == id)
                    return live;
            return null;
        }

        public static List<string> CollectSceneKeys()
        {
            var keys = new List<string>();
            PMR_Framework framework = FindFramework();
            if (framework == null)
                return keys;

            foreach (PMR_SceneRuntime runtime in framework.SceneRuntimes)
            {
                if (runtime == null)
                    continue;
                string key = runtime.FrameworkKey;
                if (!string.IsNullOrWhiteSpace(key) && !keys.Contains(key))
                    keys.Add(key);
            }

            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        public static string LocateScriptPath(Type type, Dictionary<Type, MonoScript> cache)
        {
            if (type == null)
                return string.Empty;
            if (cache == null)
                cache = new Dictionary<Type, MonoScript>();
            return PMR_DebugPanelUtility.TryLocateScript(type, cache, out MonoScript script) && script != null
                ? AssetDatabase.GetAssetPath(script)
                : string.Empty;
        }

        public static string FormatValue(object value)
        {
            return FormatValue(value, MaxValueDepth, new HashSet<object>(ReferenceComparer.Instance));
        }

        private static PMR_DebugSystemItem ToSystemItem(
            Type type,
            ISystem instance,
            PMR_SystemMgr manager,
            bool includeState,
            Dictionary<Type, MonoScript> scripts)
        {
            PMR_SystemScopeAttribute scopeAttribute = type.GetCustomAttribute<PMR_SystemScopeAttribute>(true);
            PMR_SystemOrderAttribute orderAttribute = type.GetCustomAttribute<PMR_SystemOrderAttribute>(true);
            RegisterSystemAttribute registerAttribute = type.GetCustomAttribute<RegisterSystemAttribute>(true);
            PMR_SystemRegistrationInfo registration = instance != null && manager != null
                ? manager.GetRegistration(instance)
                : ReadDeclaredSystemRegistration(scopeAttribute, registerAttribute);

            var item = new PMR_DebugSystemItem
            {
                id = BuildSystemId(type, registration),
                typeName = type.Name,
                alias = PMR_RegistrationMetadata.Get(type).Alias,
                tags = new List<string>(PMR_RegistrationMetadata.Get(type).Tags),
                fullName = type.FullName ?? type.Name,
                assembly = type.Assembly.GetName().Name,
                scope = ScopeName(registration.Scope),
                sceneName = registration.SceneName ?? string.Empty,
                declaredScope = ScopeName(scopeAttribute != null
                    ? scopeAttribute.Scope
                    : registerAttribute != null && registerAttribute.FrameworkType == FrameworkType.Scene
                        ? PMR_RegistrationScope.Scene
                        : PMR_RegistrationScope.Global),
                declaredPriority = orderAttribute != null ? orderAttribute.Priority : 0,
                hasDeclaredScopeAttribute = scopeAttribute != null,
                priority = instance != null
                    ? instance.Priority
                    : (orderAttribute != null ? orderAttribute.Priority : 0),
                registered = instance != null,
                initialized = instance != null && instance.IsInitialized,
                present = instance != null,
                tickUpdate = typeof(IUpdateSystem).IsAssignableFrom(type),
                tickLateUpdate = typeof(ILateUpdateSystem).IsAssignableFrom(type),
                tickFixedUpdate = typeof(IFixedUpdateSystem).IsAssignableFrom(type),
                asyncInit = typeof(IAsyncInitSystem).IsAssignableFrom(type)
            };

            if (instance is PMR_BaseSystem host)
            {
                item.commandCount = host.CommandCount;
                IReadOnlyList<ICommand> registeredCommands = host.Commands;
                for (int i = 0; i < registeredCommands.Count; i++)
                {
                    ICommand command = registeredCommands[i];
                    if (command != null)
                        item.commands.Add(command.GetType().Name);
                }
            }

            if (instance is MonoBehaviour behaviour && behaviour != null)
            {
                item.gameObjectName = behaviour.gameObject.name;
                item.gameObjectScene = behaviour.gameObject.scene.name;
                item.instanceId = PMR_DebugPanelUtility.GetObjectId(behaviour);
                item.activeInHierarchy = behaviour.gameObject.activeInHierarchy;
            }

            if (includeState)
            {
                item.scriptPath = LocateScriptPath(type, scripts);
                if (instance != null)
                    CollectFields(instance, item.fields);
            }

            return item;
        }

        private static PMR_DebugModelItem ToModelItem(
            Type type,
            object instance,
            PMR_SystemRegistrationInfo registration)
        {
            RegisterModelAttribute registerAttribute = type.GetCustomAttribute<RegisterModelAttribute>(true);
            var item = new PMR_DebugModelItem
            {
                id = BuildModelId(type, registration, instance != null),
                typeName = type.Name,
                alias = PMR_RegistrationMetadata.Get(type).Alias,
                tags = new List<string>(PMR_RegistrationMetadata.Get(type).Tags),
                fullName = type.FullName ?? type.Name,
                assembly = type.Assembly.GetName().Name,
                scope = ScopeName(registration.Scope),
                sceneName = registration.SceneName ?? string.Empty,
                declaredOwner = registerAttribute == null
                    ? string.Empty
                    : registerAttribute.FrameworkType == FrameworkType.Scene
                        ? "scene:" + (registerAttribute.SceneKey ?? string.Empty)
                        : "global",
                present = instance != null,
                initialized = instance is PMR_BaseModel model && model.IsInitialized,
                dataCount = instance is PMR_BaseModel dataModel ? dataModel.DataCount : 0
            };

            return item;
        }

        private static void ScanEventFields(
            Type type,
            List<PMR_DebugEventItem> items,
            string query,
            bool includeState)
        {
            if (type == null || typeof(PMR_EventCenter).IsAssignableFrom(type))
                return;

            FieldInfo[] fields = type.GetFields(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                Type fieldType = field.FieldType;
                bool isGeneric = false;
                string payloadType = string.Empty;

                if (fieldType == typeof(PMR_Event))
                {
                    isGeneric = false;
                }
                else if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(PMR_Event<>))
                {
                    isGeneric = true;
                    Type[] args = fieldType.GetGenericArguments();
                    payloadType = args.Length > 0 ? args[0].Name : string.Empty;
                }
                else
                {
                    continue;
                }

                object instance = null;
                if (field.IsStatic)
                {
                    try
                    {
                        instance = field.GetValue(null);
                    }
                    catch (Exception)
                    {
                        instance = null;
                    }
                }

                IReadOnlyList<PMR_EventSubscriberInfo> subscribers = ReadSubscribers(instance);
                PMR_DebugEventItem item = ToEventItem(
                    type, field.Name, isGeneric, payloadType, instance, subscribers, includeState);
                if (ContainsQuery(query, item.id, item.center, item.fieldName, item.payloadType))
                    items.Add(item);
            }
        }

        private static PMR_DebugEventItem ToEventItem(
            Type declaringType,
            string fieldName,
            bool isGeneric,
            string payloadType,
            object instance,
            IReadOnlyList<PMR_EventSubscriberInfo> subscribers,
            bool includeState)
        {
            var item = new PMR_DebugEventItem
            {
                id = (declaringType.FullName ?? declaringType.Name) + "." + fieldName,
                center = declaringType.FullName ?? declaringType.Name,
                fieldName = fieldName,
                isGeneric = isGeneric,
                payloadType = payloadType,
                present = instance != null
            };

            if (instance == null)
                return item;

            item.subscriberCount = ReadIntProperty(instance, "SubscriberCount");
            item.invokeCount = ReadIntProperty(instance, "InvokeCount");
            subscribers = subscribers ?? Array.Empty<PMR_EventSubscriberInfo>();

            if (includeState)
            {
                if (instance is IPMR_EventCallerDiagnostics diagnostics)
                    foreach (var caller in diagnostics.GetCallers())
                        item.callers.Add(new PMR_DebugEventCallerItem
                        {
                            methodName = caller.MethodName, sourceFile = caller.SourceFile,
                            sourceLine = caller.SourceLine, invokeCount = caller.InvokeCount,
                            lastInvocationUtc = caller.LastInvocationUtc.ToString("O")
                        });
                int count = Math.Min(subscribers.Count, MaxSubscribers);
                for (int i = 0; i < count; i++)
                    item.subscribers.Add(ToSubscriberItem(subscribers[i]));
            }

            return item;
        }

        private static PMR_DebugSubscriberItem ToSubscriberItem(PMR_EventSubscriberInfo subscriber)
        {
            return new PMR_DebugSubscriberItem
            {
                methodName = subscriber.MethodName ?? string.Empty,
                target = FormatTarget(subscriber.Target),
                remainingInvocations = subscriber.RemainingInvocations
            };
        }

        private static void CollectFields(object instance, List<PMR_DebugFieldItem> fields)
        {
            if (instance == null || fields == null)
                return;

            FieldInfo[] members = instance.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            int added = 0;
            for (int i = 0; i < members.Length && added < MaxFields; i++)
            {
                FieldInfo field = members[i];
                if (field.IsStatic || !ShouldDumpField(field))
                    continue;

                object value;
                try
                {
                    value = field.GetValue(instance);
                }
                catch (Exception exception)
                {
                    value = exception.GetType().Name;
                }

                fields.Add(new PMR_DebugFieldItem
                {
                    name = field.Name,
                    type = DescribeType(field.FieldType),
                    value = FormatValue(value)
                });
                added++;
            }
        }

        private static void CollectModelProperties(object instance, List<PMR_DebugFieldItem> properties)
        {
            PropertyInfo[] members = instance.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
            for (int i = 0; i < members.Length && properties.Count < MaxFields; i++)
            {
                PropertyInfo property = members[i];
                if (property.DeclaringType == typeof(PMR_BaseModel) ||
                    property.GetGetMethod() == null || property.GetIndexParameters().Length != 0)
                    continue;

                string value;
                try
                {
                    value = FormatValue(property.GetValue(instance));
                }
                catch (Exception exception)
                {
                    value = "<" + (exception.InnerException ?? exception).GetType().Name + ">";
                }

                properties.Add(new PMR_DebugFieldItem
                {
                    name = property.Name,
                    type = DescribeType(property.PropertyType),
                    value = value
                });
            }
        }

        private static void CollectDataStore(PMR_BaseModel model, List<PMR_DebugFieldItem> data)
        {
            if (model == null || data == null)
                return;

            int added = 0;
            foreach (string key in model.DataKeys)
            {
                if (added >= MaxDataKeys)
                    break;

                string typeName = "null";
                string formatted = "null";
                if (model.TryGet(key, out object value) && value != null)
                {
                    typeName = DescribeType(value.GetType());
                    formatted = FormatValue(value);
                }

                data.Add(new PMR_DebugFieldItem
                {
                    name = key ?? string.Empty,
                    type = typeName,
                    value = formatted
                });
                added++;
            }
        }

        private static bool ShouldDumpField(FieldInfo field)
        {
            if (field == null || field.IsLiteral)
                return false;
            if (field.Name.IndexOf('<') >= 0)
                return false;
            if (field.DeclaringType == typeof(PMR_BaseModel) && field.Name == "dataStore")
                return false;
            if (field.IsPublic)
                return true;
            return field.GetCustomAttribute<SerializeField>() != null;
        }

        private static bool MatchesSystem(PMR_DebugSystemItem item, string scope, string scene, string query)
        {
            PMR_RegistrationScope registrationScope = ParseScope(item.scope);
            if (!MatchesScope(scope, registrationScope))
                return false;
            if (!MatchesScene(scene, registrationScope, item.sceneName))
                return false;
            return ContainsQuery(query, item.id, item.typeName, item.fullName, item.gameObjectName, item.sceneName,
                item.alias, string.Join(" ", item.tags));
        }

        private static bool MatchesModel(PMR_DebugModelItem item, string scope, string scene, string query)
        {
            PMR_RegistrationScope registrationScope = ParseScope(item.scope);
            if (!MatchesScope(scope, registrationScope))
                return false;
            if (!MatchesScene(scene, registrationScope, item.sceneName))
                return false;
            return ContainsQuery(query, item.id, item.typeName, item.fullName, item.sceneName, item.declaredOwner,
                item.alias, string.Join(" ", item.tags));
        }

        private static IReadOnlyList<PMR_EventSubscriberInfo> ReadSubscribers(object eventInstance)
        {
            if (eventInstance == null)
                return Array.Empty<PMR_EventSubscriberInfo>();

            MethodInfo method = eventInstance.GetType().GetMethod("GetSubscribers", BindingFlags.Public | BindingFlags.Instance);
            return method?.Invoke(eventInstance, null) as IReadOnlyList<PMR_EventSubscriberInfo>
                   ?? Array.Empty<PMR_EventSubscriberInfo>();
        }

        private static int ReadIntProperty(object instance, string propertyName)
        {
            PropertyInfo property = instance.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null)
                return 0;
            try
            {
                return (int)property.GetValue(instance);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static PMR_SystemRegistrationInfo ReadDeclaredSystemRegistration(
            PMR_SystemScopeAttribute scopeAttribute,
            RegisterSystemAttribute registerAttribute)
        {
            if (registerAttribute != null && registerAttribute.FrameworkType == FrameworkType.Scene)
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, registerAttribute.SceneKey);
            if (scopeAttribute != null)
                return new PMR_SystemRegistrationInfo(scopeAttribute.Scope, string.Empty);
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        private static PMR_SystemRegistrationInfo ReadDeclaredModelRegistration(Type type)
        {
            RegisterModelAttribute attribute = type.GetCustomAttribute<RegisterModelAttribute>(true);
            if (attribute != null && attribute.FrameworkType == FrameworkType.Scene)
                return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Scene, attribute.SceneKey);
            return new PMR_SystemRegistrationInfo(PMR_RegistrationScope.Global, string.Empty);
        }

        private static string BuildSystemId(Type type, PMR_SystemRegistrationInfo registration)
        {
            string fullName = type.FullName ?? type.Name;
            return registration.Scope == PMR_RegistrationScope.Scene
                ? fullName + "@Scene/" + (registration.SceneName ?? string.Empty)
                : fullName + "@Global";
        }

        private static string BuildModelId(Type type, PMR_SystemRegistrationInfo registration, bool present)
        {
            string fullName = type.FullName ?? type.Name;
            if (!present)
                return fullName;
            return registration.Scope == PMR_RegistrationScope.Scene
                ? fullName + "@Scene/" + (registration.SceneName ?? string.Empty)
                : fullName + "@Global";
        }

        private static string ScopeName(PMR_RegistrationScope scope)
        {
            return scope == PMR_RegistrationScope.Scene ? "scene" : "global";
        }

        private static PMR_RegistrationScope ParseScope(string scope)
        {
            return string.Equals(scope, "scene", StringComparison.OrdinalIgnoreCase)
                ? PMR_RegistrationScope.Scene
                : PMR_RegistrationScope.Global;
        }

        private static string FormatTarget(object target)
        {
            if (target == null)
                return string.Empty;
            if (target is UnityEngine.Object unityObject)
                return unityObject != null ? unityObject.name : "null";
            return target.ToString();
        }

        private static string DescribeType(Type type)
        {
            if (type == null)
                return "null";
            if (!type.IsGenericType)
                return type.Name;

            Type[] args = type.GetGenericArguments();
            var builder = new StringBuilder();
            string name = type.Name;
            int tick = name.IndexOf('`');
            builder.Append(tick >= 0 ? name.Substring(0, tick) : name);
            builder.Append('<');
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0)
                    builder.Append(',');
                builder.Append(DescribeType(args[i]));
            }

            builder.Append('>');
            return builder.ToString();
        }

        private static string FormatValue(object value, int depth, HashSet<object> seen)
        {
            if (value == null)
                return "null";
            if (value is string text)
                return Truncate(text);
            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is decimal)
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? type.Name;
            if (value is UnityEngine.Object unityObject)
                return unityObject != null
                    ? unityObject.name + " (" + PMR_DebugPanelUtility.GetObjectId(unityObject) + ")"
                    : "null";

            if (!type.IsValueType && !seen.Add(value))
                return DescribeType(type) + " <cycle>";
            if (depth <= 0)
                return DescribeType(type);

            if (value is IDictionary dictionary)
            {
                var builder = new StringBuilder();
                builder.Append('{');
                int index = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (index >= MaxCollectionItems)
                    {
                        builder.Append(",...");
                        break;
                    }

                    if (index > 0)
                        builder.Append(", ");
                    builder.Append(FormatValue(entry.Key, 0, seen));
                    builder.Append('=');
                    builder.Append(FormatValue(entry.Value, depth - 1, seen));
                    index++;
                }

                builder.Append('}');
                return Truncate(builder.ToString());
            }

            if (value is IEnumerable enumerable)
            {
                var builder = new StringBuilder();
                builder.Append('[');
                int index = 0;
                foreach (object entry in enumerable)
                {
                    if (index >= MaxCollectionItems)
                    {
                        builder.Append(",...");
                        break;
                    }

                    if (index > 0)
                        builder.Append(", ");
                    builder.Append(FormatValue(entry, depth - 1, seen));
                    index++;
                }

                builder.Append(']');
                return Truncate(builder.ToString());
            }

            try
            {
                string json = JsonUtility.ToJson(value);
                if (!string.IsNullOrEmpty(json) && json != "{}")
                    return Truncate(json);
            }
            catch (Exception)
            {
            }

            return Truncate(value.ToString());
        }

        private static string Truncate(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.Length <= MaxValueLength ? value : value.Substring(0, MaxValueLength) + "...";
        }

        private static int CompareSystems(PMR_DebugSystemItem left, PMR_DebugSystemItem right)
        {
            int scope = string.CompareOrdinal(left.scope, right.scope);
            if (scope != 0)
                return scope;
            int scene = string.CompareOrdinal(left.sceneName, right.sceneName);
            return scene != 0 ? scene : string.CompareOrdinal(left.fullName, right.fullName);
        }

        private static int CompareEvents(PMR_DebugEventItem left, PMR_DebugEventItem right)
        {
            int center = string.CompareOrdinal(left.center, right.center);
            return center != 0 ? center : string.CompareOrdinal(left.fieldName, right.fieldName);
        }

        private static int CompareModels(PMR_DebugModelItem left, PMR_DebugModelItem right)
        {
            int scope = string.CompareOrdinal(left.scope, right.scope);
            if (scope != 0)
                return scope;
            int scene = string.CompareOrdinal(left.sceneName, right.sceneName);
            return scene != 0 ? scene : string.CompareOrdinal(left.fullName, right.fullName);
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object left, object right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(object obj)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }
        }
    }
}
