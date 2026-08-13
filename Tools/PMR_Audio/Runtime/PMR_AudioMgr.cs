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

        // BGM 播放列表
        private readonly List<BGMEntry> bgmPlaylist = new List<BGMEntry>();
        private int bgmIndex = -1;

        private struct BGMEntry
        {
            public AudioClip clip;
            public float volume;
        }

        private PMR_ComponentPool<PMR_AudioAgent> sfxPool;
        private Transform poolRoot;
        private AudioSource bgmSource;
        private List<PMR_AudioAgent> activeAgents = new List<PMR_AudioAgent>();
        private PMR_AudioConfig config;
        private bool enabledInSetting;

        // 音调起伏效果状态
        private readonly Dictionary<string, PitchEffectState> pitchEffectStates = new Dictionary<string, PitchEffectState>();

        private class PitchEffectState
        {
            public int triggerCount;
            public float lastTriggerTime;
        }

        // 连击音效状态
        private readonly Dictionary<string, ComboState> comboSFXStates = new Dictionary<string, ComboState>();

        private class ComboState
        {
            public AudioClip[] clips;
            public float comboSpan;
            public int index;
            public float lastTime;
        }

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

            gameObject.AddComponent<AudioListener>();
            config = PMR_Framework.Instance.Setting.inventory?.audioConfig;
            if (config == null)
                Debug.LogWarning("[PMR_Audio] Inventory 未配置 audioConfig, 只能通过 AudioClip 直接播放.");

            if (config != null)
                config.EnsureGroupsFromLegacyLists();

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
                PlaySFX(entry.Clip, volume ?? 1f, pitch ?? 1f);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{clipId}'");
        }

        /// <summary>播放音效 (按 groupId + clipId 从 AudioConfig Group 查找)</summary>
        public void PlaySFX(string groupId, string clipId, float? volume = null, float? pitch = null)
        {
            if (config != null && config.TryGetSFX(groupId, clipId, out var entry))
                PlaySFX(entry.Clip, volume ?? 1f, pitch ?? 1f);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{groupId}/{clipId}'");
        }

        /// <summary>在指定位置播放 3D 音效 (按 clipId 从 AudioConfig 查找)</summary>
        public void PlaySFXAt(string clipId, Vector3 position, float? volume = null, float spatialBlend = 1f,
            float minDistance = 1f, float maxDistance = 50f)
        {
            if (config != null && config.TryGetSFX(clipId, out var entry))
                PlaySFXAt(entry.Clip, position, volume ?? 1f, 1f, spatialBlend, minDistance, maxDistance);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{clipId}'");
        }

        /// <summary>在指定位置播放 3D 音效 (按 groupId + clipId 从 AudioConfig Group 查找)</summary>
        public void PlaySFXAt(string groupId, string clipId, Vector3 position, float? volume = null,
            float spatialBlend = 1f, float minDistance = 1f, float maxDistance = 50f)
        {
            if (config != null && config.TryGetSFX(groupId, clipId, out var entry))
                PlaySFXAt(entry.Clip, position, volume ?? 1f, 1f, spatialBlend, minDistance, maxDistance);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到音效 '{groupId}/{clipId}'");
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

        #region 连击音效

        /// <summary>触发连击音效: 按名称从 Config 查表, span 秒内每次触发播下一级, 超时重置</summary>
        public void TriggerComboSFX(string[] clipNames, float comboSpan, float? volume = null)
        {
            if (clipNames == null || clipNames.Length == 0) return;

            if (!enabledInSetting) return;
            if (config == null) return;

            string key = string.Join("|", clipNames);
            if (!comboSFXStates.TryGetValue(key, out var state))
            {
                var list = new List<AudioClip>(clipNames.Length);
                for (int i = 0; i < clipNames.Length; i++)
                {
                    if (config.TryGetSFX(clipNames[i], out var entry))
                        list.Add(entry.Clip);
                    else
                        Debug.LogWarning($"[PMR_Audio] 连击音效未找到: '{clipNames[i]}'");
                }
                if (list.Count == 0) return;
                state = new ComboState { clips = list.ToArray(), comboSpan = comboSpan };
                comboSFXStates[key] = state;
            }

            TriggerCombo(state, volume);
        }

        public void TriggerComboSFX(string groupId, string[] clipNames, float comboSpan, float? volume = null)
        {
            if (clipNames == null || clipNames.Length == 0) return;

            if (!enabledInSetting) return;
            if (config == null) return;

            string key = groupId + "|" + string.Join("|", clipNames);
            if (!comboSFXStates.TryGetValue(key, out var state))
            {
                var list = new List<AudioClip>(clipNames.Length);
                for (int i = 0; i < clipNames.Length; i++)
                {
                    if (config.TryGetSFX(groupId, clipNames[i], out var entry))
                        list.Add(entry.Clip);
                    else
                        Debug.LogWarning($"[PMR_Audio] 连击音效未找到: '{groupId}/{clipNames[i]}'");
                }
                if (list.Count == 0) return;
                state = new ComboState { clips = list.ToArray(), comboSpan = comboSpan };
                comboSFXStates[key] = state;
            }

            TriggerCombo(state, volume);
        }

        /// <summary>触发连击音效: 直接传 AudioClip 数组</summary>
        public void TriggerComboSFX(AudioClip[] clips, float comboSpan, float? volume = null)
        {
            if (clips == null || clips.Length == 0) return;

            var ids = new string[clips.Length];
            for (int i = 0; i < clips.Length; i++)
                ids[i] = clips[i] != null ? clips[i].GetEntityId().ToString() : "null";
            string key = string.Join("|", ids);
            if (!comboSFXStates.TryGetValue(key, out var state))
            {
                state = new ComboState { clips = clips, comboSpan = comboSpan };
                comboSFXStates[key] = state;
            }

            TriggerCombo(state, volume);
        }

        private void TriggerCombo(ComboState state, float? volume)
        {
            float now = Time.unscaledTime;
            if (now - state.lastTime > state.comboSpan)
                state.index = 0;

            int idx = Mathf.Min(state.index, state.clips.Length - 1);
            var clip = state.clips[idx];
            if (clip != null)
                PlaySFX(clip, volume ?? 1f);

            state.index++;
            state.lastTime = now;
        }

        #endregion

        #region 音调起伏效果

        /// <summary>播放带音调起伏效果的音效: windowSeconds 内每触发一次, 音调依次偏移 pitchStep</summary>
        public void PlaySFXWithPitchEffect(string clipId, float pitchStep = 0.1f, float windowSeconds = 0.5f, float? volume = null)
        {
            if (config == null || !config.TryGetSFX(clipId, out var entry)) return;

            float pitch = CalcPitchEffect(clipId, pitchStep, windowSeconds);
            PlaySFX(entry.Clip, volume ?? 1f, pitch);
        }

        public void PlaySFXWithPitchEffect(string groupId, string clipId, float pitchStep = 0.1f,
            float windowSeconds = 0.5f, float? volume = null)
        {
            if (config == null || !config.TryGetSFX(groupId, clipId, out var entry)) return;

            string key = groupId + "/" + clipId;
            float pitch = CalcPitchEffect(key, pitchStep, windowSeconds);
            PlaySFX(entry.Clip, volume ?? 1f, pitch);
        }

        /// <summary>播放带音调起伏效果的音效 (直接传 AudioClip, 不依赖 Config)</summary>
        public void PlaySFXWithPitchEffect(AudioClip clip, float pitchStep = 0.1f, float windowSeconds = 0.5f, float volume = 1f)
        {
            if (clip == null) return;
            float pitch = CalcPitchEffect(GetClipKey(clip), pitchStep, windowSeconds);
            PlaySFX(clip, volume, pitch);
        }

        /// <summary>播放 3D 音调起伏效果</summary>
        public void PlaySFXWithPitchEffectAt(string clipId, Vector3 position, float pitchStep = 0.1f,
            float windowSeconds = 0.5f, float? volume = null, float spatialBlend = 1f,
            float minDistance = 1f, float maxDistance = 50f)
        {
            if (config == null || !config.TryGetSFX(clipId, out var entry)) return;

            float pitch = CalcPitchEffect(clipId, pitchStep, windowSeconds);
            PlaySFXAt(entry.Clip, position, volume ?? 1f, pitch, spatialBlend, minDistance, maxDistance);
        }

        public void PlaySFXWithPitchEffectAt(string groupId, string clipId, Vector3 position, float pitchStep = 0.1f,
            float windowSeconds = 0.5f, float? volume = null, float spatialBlend = 1f,
            float minDistance = 1f, float maxDistance = 50f)
        {
            if (config == null || !config.TryGetSFX(groupId, clipId, out var entry)) return;

            string key = groupId + "/" + clipId;
            float pitch = CalcPitchEffect(key, pitchStep, windowSeconds);
            PlaySFXAt(entry.Clip, position, volume ?? 1f, pitch, spatialBlend, minDistance, maxDistance);
        }

        /// <summary>播放 3D 音调起伏效果 (直接传 AudioClip, 不依赖 Config)</summary>
        public void PlaySFXWithPitchEffectAt(AudioClip clip, Vector3 position, float pitchStep = 0.1f,
            float windowSeconds = 0.5f, float volume = 1f, float spatialBlend = 1f,
            float minDistance = 1f, float maxDistance = 50f)
        {
            if (clip == null) return;
            float pitch = CalcPitchEffect(GetClipKey(clip), pitchStep, windowSeconds);
            PlaySFXAt(clip, position, volume, pitch, spatialBlend, minDistance, maxDistance);
        }

        private float CalcPitchEffect(string key, float pitchStep, float windowSeconds)
        {
            if (!pitchEffectStates.TryGetValue(key, out var state))
            {
                state = new PitchEffectState();
                pitchEffectStates[key] = state;
            }

            float now = Time.unscaledTime;
            if (now - state.lastTriggerTime < windowSeconds)
                state.triggerCount++;

            state.lastTriggerTime = now;
            return 1f + state.triggerCount * pitchStep;
        }

        /// <summary>重置指定 ID 的音调起伏计数</summary>
        public void ResetPitchEffect(string clipId)
        {
            pitchEffectStates.Remove(clipId);
        }

        /// <summary>重置指定 AudioClip 的音调起伏计数</summary>
        public void ResetPitchEffect(AudioClip clip)
        {
            if (clip != null)
                pitchEffectStates.Remove(GetClipKey(clip));
        }

        private static string GetClipKey(AudioClip clip) => clip.GetEntityId().ToString();

        #endregion

        #endregion

        #region BGM

        /// <summary>播放背景音乐 (按 clipId 从 AudioConfig 查找)</summary>
        public void PlayBGM(string clipId, float? volume = null, bool loop = true, bool restartIfSame = false)
        {
            if (config != null && config.TryGetBGM(clipId, out var entry))
                PlayBGM(entry.Clip, volume ?? 1f, loop, restartIfSame);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{clipId}'");
        }

        /// <summary>播放背景音乐 (按 groupId + clipId 从 AudioConfig Group 查找)</summary>
        public void PlayBGM(string groupId, string clipId, float? volume = null, bool loop = true, bool restartIfSame = false)
        {
            if (config != null && config.TryGetBGM(groupId, clipId, out var entry))
                PlayBGM(entry.Clip, volume ?? 1f, loop, restartIfSame);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{groupId}/{clipId}'");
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
                CrossFadeBGM(entry.Clip, fadeDuration, volume ?? 1f);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{clipId}'");
        }

        /// <summary>切换 BGM (淡出旧的, 淡入新的, 按 groupId + clipId)</summary>
        public void CrossFadeBGM(string groupId, string clipId, float fadeDuration = 1f, float? volume = null)
        {
            if (config != null && config.TryGetBGM(groupId, clipId, out var entry))
                CrossFadeBGM(entry.Clip, fadeDuration, volume ?? 1f);
            else
                Debug.LogWarning($"[PMR_Audio] 未找到 BGM '{groupId}/{clipId}'");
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

        #region 播放列表

        /// <summary>设置 BGM 播放列表 (按 clipId 从 Config 查表)</summary>
        public void SetBGMPlaylist(string[] clipIds)
        {
            if (config == null || clipIds == null || clipIds.Length == 0) return;
            bgmPlaylist.Clear();
            for (int i = 0; i < clipIds.Length; i++)
            {
                if (config.TryGetBGM(clipIds[i], out var entry))
                    bgmPlaylist.Add(new BGMEntry { clip = entry.Clip, volume = 1f });
            }
            if (bgmPlaylist.Count > 0)
                bgmIndex = -1;
        }

        /// <summary>设置 BGM 播放列表 (按 groupId + clipId 从 AudioConfig Group 查表)</summary>
        public void SetBGMPlaylist(string groupId, string[] clipIds)
        {
            if (config == null || clipIds == null || clipIds.Length == 0) return;
            bgmPlaylist.Clear();
            for (int i = 0; i < clipIds.Length; i++)
            {
                if (config.TryGetBGM(groupId, clipIds[i], out var entry))
                    bgmPlaylist.Add(new BGMEntry { clip = entry.Clip, volume = 1f });
            }
            if (bgmPlaylist.Count > 0)
                bgmIndex = -1;
        }

        /// <summary>设置 BGM 播放列表 (直接传 AudioClip)</summary>
        public void SetBGMPlaylist(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return;
            bgmPlaylist.Clear();
            for (int i = 0; i < clips.Length; i++)
                bgmPlaylist.Add(new BGMEntry { clip = clips[i], volume = 1f });
            bgmIndex = -1;
        }

        /// <summary>播放下一首 BGM, 列表循环</summary>
        public void NextBGM(float fadeDuration = 1f)
        {
            if (bgmPlaylist.Count == 0) return;
            bgmIndex = (bgmIndex + 1) % bgmPlaylist.Count;
            var entry = bgmPlaylist[bgmIndex];
            CrossFadeBGM(entry.clip, fadeDuration, entry.volume);
        }

        /// <summary>播放上一首 BGM, 列表循环</summary>
        public void PrevBGM(float fadeDuration = 1f)
        {
            if (bgmPlaylist.Count == 0) return;
            bgmIndex = (bgmIndex - 1 + bgmPlaylist.Count) % bgmPlaylist.Count;
            var entry = bgmPlaylist[bgmIndex];
            CrossFadeBGM(entry.clip, fadeDuration, entry.volume);
        }

        /// <summary>切换 BGM 播放列表并立即播放第一首</summary>
        public void SwitchBGMPlaylist(string[] clipNames, float fadeDuration = 1f)
        {
            SetBGMPlaylist(clipNames);
            if (bgmPlaylist.Count > 0)
            {
                bgmIndex = 0;
                CrossFadeBGM(bgmPlaylist[0].clip, fadeDuration, bgmPlaylist[0].volume);
            }
        }

        /// <summary>切换 BGM 播放列表并立即播放第一首 (按 groupId)</summary>
        public void SwitchBGMPlaylist(string groupId, string[] clipNames, float fadeDuration = 1f)
        {
            SetBGMPlaylist(groupId, clipNames);
            if (bgmPlaylist.Count > 0)
            {
                bgmIndex = 0;
                CrossFadeBGM(bgmPlaylist[0].clip, fadeDuration, bgmPlaylist[0].volume);
            }
        }

        #endregion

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
