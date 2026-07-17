using System;
using UnityEngine;

namespace PMR
{
    [CreateAssetMenu(fileName = "PMR_AudioConfig", menuName = "PMR_Framework/Audio Config")]
    public class PMR_AudioConfig : ScriptableObject
    {
        [Header("音效")]
        public PMR_AudioEntry[] sfxClips;

        [Header("背景音乐")]
        public PMR_AudioEntry[] bgmClips;

        /// <summary>按 ID 查找音效</summary>
        public bool TryGetSFX(string clipId, out PMR_AudioEntry entry)
        {
            return TryGet(sfxClips, clipId, out entry);
        }

        /// <summary>按 ID 查找 BGM</summary>
        public bool TryGetBGM(string clipId, out PMR_AudioEntry entry)
        {
            return TryGet(bgmClips, clipId, out entry);
        }

        private static bool TryGet(PMR_AudioEntry[] list, string key, out PMR_AudioEntry entry)
        {
            entry = null;
            if (list == null || string.IsNullOrWhiteSpace(key)) return false;

            // 优先匹配 clipId
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && string.Equals(list[i].ClipId, key, StringComparison.Ordinal))
                {
                    entry = list[i];
                    return true;
                }
            }

            // 回退: 按 AudioClip.name 匹配
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i]?.Clip != null && string.Equals(list[i].Clip.name, key, StringComparison.Ordinal))
                {
                    entry = list[i];
                    return true;
                }
            }

            return false;
        }

        private void OnValidate()
        {
            ValidateList(sfxClips);
            ValidateList(bgmClips);
        }

        private static void ValidateList(PMR_AudioEntry[] list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null)
                    list[i].TrimId();
            }
        }
    }

    [Serializable]
    public class PMR_AudioEntry
    {
        [SerializeField] private string clipId;
        [SerializeField] private AudioClip clip;

        [Range(0f, 1f)]
        [SerializeField] private float defaultVolume = 1f;

        [Range(0.1f, 3f)]
        [SerializeField] private float defaultPitch = 1f;

        public string ClipId => clipId;
        public AudioClip Clip => clip;
        public float DefaultVolume => defaultVolume;
        public float DefaultPitch => defaultPitch;

        internal void TrimId()
        {
            if (!string.IsNullOrWhiteSpace(clipId))
                clipId = clipId.Trim();
        }
    }
}
