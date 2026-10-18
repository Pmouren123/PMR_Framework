using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    [DisallowMultipleComponent]
    [AddComponentMenu("PMR_Framework/Scene GameObject Router")]
    public sealed class SceneGameObjectRouter : MonoBehaviour, ISceneGameObjectRouter
    {
        [Serializable]
        private sealed class RouteEntry
        {
            [SerializeField] private string route;
            [SerializeField] private GameObject target;

            public string Route => route;
            public GameObject Target { get => target; set => target = value; }

            public RouteEntry(string route, GameObject target)
            {
                this.route = route;
                this.target = target;
            }
        }

        [SerializeField] private List<RouteEntry> routes = new List<RouteEntry>();
        private Dictionary<string, RouteEntry> index;
        private PMR_SceneRuntime owner;

        public PMR_SceneRuntime Owner
        {
            get
            {
                if (owner != null && (owner.Scene != gameObject.scene ||
                    PMR_SceneRuntime.FindSceneFramework(gameObject.scene) != owner))
                    Detach();
                if (owner == null)
                    TryRegisterToScene();
                return owner;
            }
        }

        internal bool TryRegisterToScene(bool warnOnDuplicate = false)
        {
            if (owner != null && owner.Scene == gameObject.scene &&
                PMR_SceneRuntime.FindSceneFramework(gameObject.scene) == owner)
                return true;

            Detach();
            var scene = gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || scene.name == "DontDestroyOnLoad")
                return false;

            PMR_SceneRuntime candidate = PMR_SceneRuntime.FindSceneFramework(scene);

            if (candidate == null)
                return false;

            if (!candidate.RegisterGameObjectRouter(this))
            {
                if (warnOnDuplicate)
                    Debug.LogWarning("[SceneGameObjectRouter] This scene framework already owns a Router; the additional Router was not registered.", this);
                return false;
            }

            owner = candidate;
            return true;
        }

        private void Detach()
        {
            if (owner != null)
                owner.UnregisterGameObjectRouter(this);
            owner = null;
        }

        public GameObject Get(string route)
        {
            if (string.IsNullOrWhiteSpace(route) || Owner == null)
                return null;

            EnsureIndex();
            return index.TryGetValue(route, out RouteEntry entry) && entry != null && Contains(entry.Target)
                ? entry.Target
                : null;
        }

        public bool TryGet(string route, out GameObject target)
        {
            target = Get(route);
            return target != null;
        }

        public bool Register(string route, GameObject target)
        {
            if (string.IsNullOrWhiteSpace(route) || !Contains(target) || Owner == null)
                return false;

            EnsureIndex();
            if (index.ContainsKey(route))
                return false;

            var entry = new RouteEntry(route, target);
            routes.Add(entry);
            index.Add(route, entry);
            return true;
        }

        public bool Unregister(string route)
        {
            if (string.IsNullOrWhiteSpace(route) || Owner == null)
                return false;

            int removed = routes.RemoveAll(entry => entry != null && string.Equals(entry.Route, route, StringComparison.Ordinal));
            if (removed == 0)
                return false;

            index = null;
            return true;
        }

        public bool UpdateRoute(string route, GameObject target)
        {
            if (string.IsNullOrWhiteSpace(route) || !Contains(target) || Owner == null)
                return false;

            EnsureIndex();
            if (!index.TryGetValue(route, out RouteEntry entry) || entry == null)
                return false;

            entry.Target = target;
            return true;
        }

        public void Clear()
        {
            if (Owner == null)
                return;
            routes.Clear();
            index = null;
        }

        public bool Contains(GameObject target)
        {
            return target != null && gameObject.scene.IsValid() && gameObject.scene.isLoaded &&
                   gameObject.scene.name != "DontDestroyOnLoad" && target.scene == gameObject.scene;
        }

        public string GetAutomaticRoute(GameObject target)
        {
            if (!Contains(target))
                return null;

            var segments = new List<string>();
            Transform current = target.transform;
            while (current != null)
            {
                segments.Add(current.name);
                current = current.parent;
            }

            segments.Add(Owner != null ? Owner.FrameworkKey : gameObject.scene.name);
            segments.Reverse();
            return string.Join("/", segments);
        }

        private void EnsureIndex()
        {
            if (index != null)
                return;

            index = new Dictionary<string, RouteEntry>(StringComparer.Ordinal);
            foreach (RouteEntry entry in routes)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Route))
                    continue;
                if (index.ContainsKey(entry.Route))
                    index[entry.Route] = null;
                else
                    index.Add(entry.Route, entry);
            }
        }

        private void Awake() => TryRegisterToScene(true);
        private void OnEnable() => TryRegisterToScene();
        private void OnDestroy() => Detach();
        private void OnValidate() => index = null;
    }
}
