namespace PMR
{
    /// <summary>Simple static UI API for runtime panels.</summary>
    public static class PMR_UI
    {
        private static global::PMR_UISystem Manager => PMR_Framework.GetSystem<global::PMR_UISystem>();

        public static PMR_BasePanel Open(string panelName, object userData = null, bool animate = true)
        {
            return Manager?.Open(panelName, userData, animate);
        }

        public static PMR_BasePanel Open(string panelName, float fadeDuration)
        {
            return Manager?.Open(panelName, fadeDuration);
        }

        public static PMR_BasePanel Open(string panelName, float fadeDuration, UnityEngine.AnimationCurve fadeCurve)
        {
            return Manager?.Open(panelName, fadeDuration, fadeCurve);
        }

        public static void Close(string panelName, bool animate = true)
        {
            Manager?.Close(panelName, animate);
        }

        public static void Close(string panelName, float fadeDuration)
        {
            Manager?.Close(panelName, fadeDuration);
        }

        public static void Close(string panelName, float fadeDuration, UnityEngine.AnimationCurve fadeCurve)
        {
            Manager?.Close(panelName, fadeDuration, fadeCurve);
        }

        public static PMR_BasePanel Get(string panelName)
        {
            return Manager?.Get(panelName);
        }

        public static bool IsOpen(string panelName)
        {
            return Manager != null && Manager.IsOpen(panelName);
        }
    }
}
