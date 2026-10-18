using UnityEngine;

namespace PMR
{
    public interface ISceneGameObjectRouter
    {
        GameObject Get(string route);
        bool TryGet(string route, out GameObject target);
        bool Register(string route, GameObject target);
        bool Unregister(string route);
        bool UpdateRoute(string route, GameObject target);
        void Clear();
        bool Contains(GameObject target);
        string GetAutomaticRoute(GameObject target);
    }
}
