using System.Collections.Generic;
using PMR_System;
using UnityEngine;

namespace PMR
{
    public class PMR_AudioMgr : PMR_BaseSystem, IUpdateSystem
    {
        [Header("SFX 池")]
        [SerializeField] private int sfxPoolInitSize = 10;
        [SerializeField] private int sfxPoolMaxSize = 30;

        [Header("默认音量")]
        [SerializeField][Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField][Range(0f, 1f)] private float sfxVolume = 1f;
        [SerializeField][Range(0f, 1f)] private float bgmVolume = 1f;

        [Header("静音")]
        [SerializeField] private bool muteAll;
        [SerializeField] private bool muteSFX;
        [SerializeField] private bool muteBGM;

        private PMR_ComponentPool<PMR_AudioAgent> sfxPool;
        private Transform poolRoot;
        private AudioSource bgmSource;
        private List<PMR_AudioAgent> activeAgents = new List<PMR_AudioAgent>();
        private PMR_AudioConfig config;
        private bool enabledInSetting;

        public float MasterVolume
        {
            get => masterVolume;
            set { masterVolume = Mathf.Clamp01(value); ApplyVolumeToAll(); }
        }

        public float SFXVolume
        {
            get => sfxVolume;
            set { sfxVolume = Mathf.Clamp01(value); ApplyVolumeToAll(); }
        }

        public float BGMVolume
        {
            get => bgmVolume;
            set { bgmVolume = Mathf.Clamp01(value); ApplyBGMVolume(); }
        }

        public bool MuteAll
        {
            get => muteAll;
            set { muteAll = value; ApplyVolumeToAll(); }
        }

        public bool MuteSFX
        {
            get => muteSFX;
            set { muteSFX = value; ApplyVolumeToAll(); }
        }

        public bool MuteBGM
        {
            get => muteBGM;
            set { muteBGM = value; ApplyBGMVolume(); }
        }

        /// <summary>当前 BGM 是否播放中</summary>
        public bool IsBGMPlaying => bgmSource != null && bgmSource.isPlaying;

        /// <summary>当前播放的 BGM Clip</summary>
        public AudioClip CurrentBGM => bgmSource?.clip;

        protected override void OnInitSystem()
        {
            enabledInSetting = PMR_Framework.Instance.Setting.enableAudio;
            if (!enabledInSetting)
            {
                Debug.Log("[PMR_Audio] 未启用 (Setting.enableAudio=false)");
                return;
            }

            config = PMR_Framework.Instance.Setting.inventory?.audioConfig;
            if (config == null)
                Debug.LogWarning("[PMR_Audio] Inventory 未配置 audioConfig, 只能通过 AudioClip 直接播放.");

            CreatePoolRoot();
            CreateSFXPool();
            CreateBGMSource();
        }

        private void CreatePoolRoot()
        {
            var go = new GameObject("PMR_AudioPool");
            go.transform.SetParent(transform);
            poolRoot = go.transform;
        }

        private void CreateSFXPool()
        {
            var templateGo = new GameObject("SFX_Agent_Template");
            templateGo.transform.SetParent(poolRoot);
            var template = templateGo.AddComponent<PMR_AudioAgent>();
            templateGo.SetActive(false);

            sfxPool = new PMR_ComponentPool<PMR_AudioAgent>(template, poolRoot, sfxPoolInitSize, sfxPoolMaxSize);
        }

        private void CreateBGMSource()
        {
            var go = new GameObject("BGM_Source");
            go.transform.SetParent(transform);
            bgmSource = go.AddComponent<AudioSource>();
            bgmSource.loop = true;
            bgmSource.playOnAwake = false;
        }

        #region SFX

        /// <summary>播放音效 (按 clipId 从 AudioConfig 查找)</summary>
        public void PlaySFX(string clipId, float? volume = null, float? pitch = null)
        {
            if (config != null && config.TryGetSFX(clipId, out var entry))
                PlaySFX(entry.Clip, volume ?? entry.DefaultVolume, pitch ?? entry.DefaultPitch);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{clipId}'");
        }

        /// <summary>在指定位置播放 3D 音效 (按 clipId 从 AudioConfig 查找)</summary>
        public void PlaySFXAt(string clipId, Vector3 position, float? volume = null, float spatialBlend = 1f,
            float minDistance = 1f, float maxDistance = 50f)
        {
            if (config != null && config.TryGetSFX(clipId, out var entry))
                PlaySFXAt(entry.Clip, position, volume ?? entry.DefaultVolume, entry.DefaultPitch, spatialBlend, minDistance, maxDistance);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{clipId}'");
        }

        /// <summary>播放音效 (按 AudioClip, 不依赖 Config)</summary>
        public void PlaySFX(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return;
            PlaySFXInternal(clip, volume, pitch, spatialBlend: 0f);
        }

        /// <summary>在指定位置播放 3D 音效 (按 AudioClip, 不依赖 Config)</summary>
        public void PlaySFXAt(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f,
            float spatialBlend = 1f, float minDistance = 1f, float maxDistance = 50f)
        {
            if (clip == null) return;
            var agent = sfxPool.Get();
            agent.transform.position = position;
            agent.Source.minDistance = minDistance;
            agent.Source.maxDistance = maxDistance;
            PlaySFXWithAgent(agent, clip, volume, pitch, spatialBlend);
        }

        private void PlaySFXInternal(AudioClip clip, float volume, float pitch, float spatialBlend = 0f)
        {
            var agent = sfxPool.Get();
            agent.transform.localPosition = Vector3.zero;
            PlaySFXWithAgent(agent, clip, volume, pitch, spatialBlend);
        }

        private void PlaySFXWithAgent(PMR_AudioAgent agent, AudioClip clip, float volume, float pitch, float spatialBlend)
        {
            agent.OnFinished = OnAgentFinished;
            activeAgents.Add(agent);
            agent.Play(clip, volume, pitch, spatialBlend);
            agent.SetVolume(masterVolume, sfxVolume, muteAll || muteSFX);
        }

        private void OnAgentFinished(PMR_AudioAgent agent)
        {
            activeAgents.Remove(agent);
            agent.OnFinished = null;
            sfxPool.Return(agent);
        }

        #endregion

        #region BGM

        /// <summary>播放背景音乐 (按 clipId 从 AudioConfig 查找)</summary>
        public void PlayBGM(string clipId, float? volume = null, bool loop = true, bool restartIfSame = false)
        {
            if (config != null && config.TryGetBGM(clipId, out var entry))
                PlayBGM(entry.Clip, volume ?? entry.DefaultVolume, loop, restartIfSame);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{clipId}'");
        }

        /// <summary>播放背景音乐 (按 AudioClip, 不依赖 Config)</summary>
        public void PlayBGM(AudioClip clip, float volume = 1f, bool loop = true, bool restartIfSame = false)
        {
            if (clip == null) return;

            if (bgmSource.clip == clip && bgmSource.isPlaying && !restartIfSame)
                return;

            bgmSource.clip = clip;
            bgmSource.loop = loop;
            bgmSource.volume = muteAll || muteBGM ? 0f : volume * bgmVolume * masterVolume;
            bgmSource.Play();
        }

        /// <summary>停止 BGM</summary>
        public void StopBGM(float fadeOutDuration = 0f)
        {
            if (bgmSource == null || !bgmSource.isPlaying) return;

            if (fadeOutDuration > 0f)
            {
                StartCoroutine(FadeOutBGM(fadeOutDuration));
            }
            else
            {
                bgmSource.Stop();
            }
        }

        private System.Collections.IEnumerator FadeOutBGM(float duration)
        {
            float startVol = bgmSource.volume;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                bgmSource.volume = Mathf.Lerp(startVol, 0f, elapsed / duration);
                yield return null;
            }
            bgmSource.Stop();
            ApplyBGMVolume();
        }

        /// <summary>暂停 BGM</summary>
        public void PauseBGM() => bgmSource?.Pause();

        /// <summary>恢复 BGM</summary>
        public void ResumeBGM() => bgmSource?.UnPause();

        /// <summary>切换 BGM (淡出旧的, 淡入新的, 按 clipId)</summary>
        public void CrossFadeBGM(string clipId, float fadeDuration = 1f, float? volume = null)
        {
            if (config != null && config.TryGetBGM(clipId, out var entry))
                CrossFadeBGM(entry.Clip, fadeDuration, volume ?? entry.DefaultVolume);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{clipId}'");
        }

        /// <summary>切换 BGM (淡出旧的, 淡入新的, 按 AudioClip)</summary>
        public void CrossFadeBGM(AudioClip newClip, float fadeDuration = 1f, float volume = 1f)
        {
            StartCoroutine(CrossFadeRoutine(newClip, fadeDuration, volume));
        }

        private System.Collections.IEnumerator CrossFadeRoutine(AudioClip newClip, float duration, float volume)
        {
            // 淡出旧 BGM
            if (bgmSource.isPlaying)
            {
                float startVol = bgmSource.volume;
                float elapsed = 0f;
                while (elapsed < duration * 0.5f)
                {
                    elapsed += Time.deltaTime;
                    bgmSource.volume = Mathf.Lerp(startVol, 0f, elapsed / (duration * 0.5f));
                    yield return null;
                }
                bgmSource.Stop();
            }

            // 淡入新 BGM
            bgmSource.clip = newClip;
            float targetVol = muteAll || muteBGM ? 0f : volume * bgmVolume * masterVolume;
            bgmSource.volume = 0f;
            bgmSource.loop = true;
            bgmSource.Play();

            float elapsed2 = 0f;
            while (elapsed2 < duration * 0.5f)
            {
                elapsed2 += Time.deltaTime;
                bgmSource.volume = Mathf.Lerp(0f, targetVol, elapsed2 / (duration * 0.5f));
                yield return null;
            }
            ApplyBGMVolume();
        }

        #endregion

        #region Volume

        private void ApplyVolumeToAll()
        {
            float finalVol = muteAll || muteSFX ? 0f : sfxVolume * masterVolume;
            foreach (var agent in activeAgents)
                agent.SetVolume(masterVolume, sfxVolume, muteAll || muteSFX);
        }

        private void ApplyBGMVolume()
        {
            if (bgmSource == null) return;
            bgmSource.volume = muteAll || muteBGM ? 0f : bgmVolume * masterVolume;
        }

        #endregion

        public void OnSystemUpdate()
        {
            if (!enabledInSetting) return;
            // 仅清理 null 引用 (Agent 回收逻辑在各自的 Update 中)
            for (int i = activeAgents.Count - 1; i >= 0; i--)
            {
                if (activeAgents[i] == null)
                    activeAgents.RemoveAt(i);
            }
        }

        protected override void OnDisposeSystem()
        {
            if (!enabledInSetting) return;
            if (sfxPool != null) { sfxPool.Clear(); sfxPool = null; }
            if (bgmSource != null) { Destroy(bgmSource.gameObject); bgmSource = null; }
            activeAgents.Clear();
        }
    }
}
