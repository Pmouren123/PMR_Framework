using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    [CreateAssetMenu(fileName = "PMR_AudioConfig", menuName = "PMR_Framework/Audio Config")]
    public class PMR_AudioConfig : ScriptableObject
    {
        public const string DefaultSFXGroupName = "Default SFX";
        public const string DefaultBGMGroupName = "Default BGM";

        [Header("SFX Groups")]
        [SerializeField] private PMR_AudioGroup[] sfxGroups;

        [Header("BGM Groups")]
        [SerializeField] private PMR_AudioGroup[] bgmGroups;

        [HideInInspector] public PMR_AudioEntry[] sfxClips;
        [HideInInspector] public PMR_AudioEntry[] bgmClips;

        private Dictionary<string, PMR_AudioGroup> sfxGroupIndex;
        private Dictionary<string, PMR_AudioGroup> bgmGroupIndex;

        public PMR_AudioGroup[] SFXGroups => sfxGroups;
        public PMR_AudioGroup[] BGMGroups => bgmGroups;

        public void EnsureGroupsFromLegacyLists()
        {
            MigrateLegacyLists();
            ValidateGroups(sfxGroups);
            ValidateGroups(bgmGroups);
            RebuildIndex();
        }

        public bool TryGetSFX(string clipId, out PMR_AudioEntry entry)
        {
            return TryGetFromGroups(sfxGroups, clipId, out entry);
        }

        public bool TryGetSFX(string groupId, string clipId, out PMR_AudioEntry entry)
        {
            return TryGetFromGroup(GetSFXGroup(groupId), clipId, out entry);
        }

        public bool TryGetBGM(string clipId, out PMR_AudioEntry entry)
        {
            return TryGetFromGroups(bgmGroups, clipId, out entry);
        }

        public bool TryGetBGM(string groupId, string clipId, out PMR_AudioEntry entry)
        {
            return TryGetFromGroup(GetBGMGroup(groupId), clipId, out entry);
        }

        public bool TryGetSFXGroup(string groupId, out PMR_AudioGroup group)
        {
            group = GetSFXGroup(groupId);
            return group != null;
        }

        public bool TryGetBGMGroup(string groupId, out PMR_AudioGroup group)
        {
            group = GetBGMGroup(groupId);
            return group != null;
        }

        public void RebuildIndex()
        {
            sfxGroupIndex = BuildGroupIndex(sfxGroups);
            bgmGroupIndex = BuildGroupIndex(bgmGroups);
        }

        private PMR_AudioGroup GetSFXGroup(string groupId)
        {
            if (string.IsNullOrWhiteSpace(groupId)) return null;
            EnsureIndex();
            return sfxGroupIndex.TryGetValue(groupId.Trim(), out var group) ? group : null;
        }

        private PMR_AudioGroup GetBGMGroup(string groupId)
        {
            if (string.IsNullOrWhiteSpace(groupId)) return null;
            EnsureIndex();
            return bgmGroupIndex.TryGetValue(groupId.Trim(), out var group) ? group : null;
        }

        private void EnsureIndex()
        {
            if (sfxGroupIndex == null || bgmGroupIndex == null)
                RebuildIndex();
        }

        private static Dictionary<string, PMR_AudioGroup> BuildGroupIndex(PMR_AudioGroup[] groups)
        {
            var result = new Dictionary<string, PMR_AudioGroup>(StringComparer.Ordinal);
            if (groups == null) return result;

            for (int i = 0; i < groups.Length; i++)
            {
                var group = groups[i];
                if (group == null) continue;
                group.TrimId();
                if (!string.IsNullOrEmpty(group.GroupId) && !result.ContainsKey(group.GroupId))
                    result.Add(group.GroupId, group);
                if (!string.IsNullOrEmpty(group.GroupName) && !result.ContainsKey(group.GroupName))
                    result.Add(group.GroupName, group);
            }

            return result;
        }

        private static bool TryGetFromGroups(PMR_AudioGroup[] groups, string key, out PMR_AudioEntry entry)
        {
            entry = null;
            if (groups == null || string.IsNullOrWhiteSpace(key)) return false;

            for (int i = 0; i < groups.Length; i++)
            {
                if (TryGetFromGroup(groups[i], key, out entry))
                    return true;
            }

            return false;
        }

        private static bool TryGetFromGroup(PMR_AudioGroup group, string key, out PMR_AudioEntry entry)
        {
            entry = null;
            if (group == null || string.IsNullOrWhiteSpace(key)) return false;
            return TryGet(group.Entries, key, out entry);
        }

        private static bool TryGet(PMR_AudioEntry[] list, string key, out PMR_AudioEntry entry)
        {
            entry = null;
            if (list == null || string.IsNullOrWhiteSpace(key)) return false;

            string normalizedKey = key.Trim();

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && string.Equals(list[i].ClipId, normalizedKey, StringComparison.Ordinal))
                {
                    entry = list[i];
                    return true;
                }
            }

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && !string.IsNullOrEmpty(list[i].ClipName) &&
                    string.Equals(list[i].ClipName, normalizedKey, StringComparison.Ordinal))
                {
                    entry = list[i];
                    return true;
                }
            }

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i]?.Clip != null && string.Equals(list[i].Clip.name, normalizedKey, StringComparison.Ordinal))
                {
                    entry = list[i];
                    return true;
                }
            }

            return false;
        }

        private void OnValidate()
        {
            EnsureGroupsFromLegacyLists();
        }

        private void OnEnable()
        {
            EnsureGroupsFromLegacyLists();
        }

        private void MigrateLegacyLists()
        {
            if ((sfxGroups == null || sfxGroups.Length == 0) && sfxClips != null && sfxClips.Length > 0)
                sfxGroups = new[] { new PMR_AudioGroup(DefaultSFXGroupName, DefaultSFXGroupName, sfxClips) };

            if ((bgmGroups == null || bgmGroups.Length == 0) && bgmClips != null && bgmClips.Length > 0)
                bgmGroups = new[] { new PMR_AudioGroup(DefaultBGMGroupName, DefaultBGMGroupName, bgmClips) };
        }

        private static void ValidateGroups(PMR_AudioGroup[] groups)
        {
            if (groups == null) return;
            for (int i = 0; i < groups.Length; i++)
                groups[i]?.Validate();
        }
    }

    [Serializable]
    public class PMR_AudioGroup
    {
        [SerializeField] private string groupId;
        [SerializeField] private string groupName;
        [SerializeField] private PMR_AudioEntry[] entries;

        public PMR_AudioGroup(string groupId, string groupName, PMR_AudioEntry[] entries)
        {
            this.groupId = groupId;
            this.groupName = groupName;
            this.entries = entries;
            Validate();
        }

        public string GroupId => groupId;
        public string GroupName => groupName;
        public PMR_AudioEntry[] Entries => entries;

        internal void Validate()
        {
            TrimId();
            if (entries == null) return;
            for (int i = 0; i < entries.Length; i++)
                entries[i]?.TrimId();
        }

        internal void TrimId()
        {
            if (!string.IsNullOrWhiteSpace(groupId))
                groupId = groupId.Trim();
            if (!string.IsNullOrWhiteSpace(groupName))
                groupName = groupName.Trim();
        }
    }

    [Serializable]
    public class PMR_AudioEntry
    {
        [SerializeField] private string clipId;
        [SerializeField] private string clipName;
        [SerializeField] private AudioClip clip;

        public string ClipId => clipId;
        public string ClipName => clipName;
        public AudioClip Clip => clip;

        internal void TrimId()
        {
            if (!string.IsNullOrWhiteSpace(clipId))
                clipId = clipId.Trim();
            if (!string.IsNullOrWhiteSpace(clipName))
                clipName = clipName.Trim();
        }
    }
}
