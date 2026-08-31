using System;
using UnityEngine;

namespace PMR
{
    /// <summary>音频代理 (挂 AudioSource, 播放结束自动回收)</summary>
    internal class PMR_AudioAgent : MonoBehaviour
    {
        public AudioSource Source { get; private set; }
        public Action<PMR_AudioAgent> OnFinished;

        private float volume = 1f;
        private bool wasPlaying;

        private void Awake()
        {
            Source = gameObject.AddComponent<AudioSource>();
        }

        private void OnEnable()
        {
            wasPlaying = false;
        }

        public void Play(AudioClip clip, float vol, float pitch, float spatialBlend = 0f)
        {
            volume = vol;
            Source.clip = clip;
            Source.volume = vol;
            Source.pitch = pitch;
            Source.spatialBlend = spatialBlend;
            Source.loop = false;
            Source.Play();
            wasPlaying = true;
        }

        private void Update()
        {
            if (wasPlaying && !Source.isPlaying)
            {
                OnFinished?.Invoke(this);
                wasPlaying = false;
            }
        }

        /// <summary>更新音量 (跟随全局音量变化)</summary>
        public void SetVolume(float masterVol, float sfxVol, bool muted)
        {
            Source.volume = muted ? 0f : volume * sfxVol * masterVol;
        }
    }
}
