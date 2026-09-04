namespace PMR
{
    /// <summary>Simple static UI API for runtime panels.</summary>
    public static class PMR_UI
    {
        private static global::PMR_UISystem Manager => PMR_Framework.GetSystem<global::PMR_UISystem>();

        public static PMR_BasePanel Open(string panelId, object userData = null, bool animate = true)
        {
            return Manager?.Open(panelId, userData, animate);
        }

        public static PMR_BasePanel Open(string panelId, float fadeDuration)
        {
            return Manager?.Open(panelId, fadeDuration);
        }

        public static PMR_BasePanel Open(string panelId, float fadeDuration, UnityEngine.AnimationCurve fadeCurve)
        {
            return Manager?.Open(panelId, fadeDuration, fadeCurve);
        }

        public static void Close(string panelId, bool animate = true)
        {
            Manager?.Close(panelId, animate);
        }

        public static void Close(string panelId, float fadeDuration)
        {
            Manager?.Close(panelId, fadeDuration);
        }

        public static void Close(string panelId, float fadeDuration, UnityEngine.AnimationCurve fadeCurve)
        {
            Manager?.Close(panelId, fadeDuration, fadeCurve);
        }

        public static PMR_BasePanel Get(string panelId)
        {
            return Manager?.Get(panelId);
        }

        public static bool IsOpen(string panelId)
        {
            return Manager != null && Manager.IsOpen(panelId);
        }
    }
}
