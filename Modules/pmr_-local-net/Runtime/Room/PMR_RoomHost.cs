using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// Host端房间逻辑: 成员管理 / 踢人 / 房主迁移
    /// </summary>
    public class PMR_RoomHost
    {
        private PMR_PlayerMapper _playerMapper;
        private PMR_RoomOpener _opener;
        private readonly List<PMR_PlayerInfo> _members = new List<PMR_PlayerInfo>();
        private bool _isConnected;

        public event Action<PMR_PlayerInfo> OnPlayerJoined;
        public event Action<PMR_PlayerInfo> OnPlayerLeft;

        public PMR_RoomHost(PMR_PlayerMapper playerMapper, PMR_RoomOpener opener)
        {
            _playerMapper = playerMapper;
            _opener = opener;
        }

        public void SetConnected()
        {
            _isConnected = true;
        }

        public void AddMember(PMR_PlayerInfo player)
        {
            if (!_isConnected) return;

            if (!_members.Exists(m => m.ip == player.ip))
            {
                _members.Add(player);
                _playerMapper.Add(player.ip, player);
                _opener?.UpdateAdvert(_members.Count);
                OnPlayerJoined?.Invoke(player);
                Debug.Log($"[PMR_RoomHost] 成员加入: {player.ip} ({player.playerName})");
            }
        }

        public void RemoveMember(string ip)
        {
            if (!_isConnected) return;

            var player = _members.Find(m => m.ip == ip);
            _members.RemoveAll(m => m.ip == ip);
            _playerMapper.Remove(ip);
            _opener?.UpdateAdvert(_members.Count);
            if (player != null)
                OnPlayerLeft?.Invoke(player);
            Debug.Log($"[PMR_RoomHost] 成员离开: {ip}");
        }

        public PMR_PlayerInfo GetMember(string ip)
        {
            return _members.Find(m => m.ip == ip);
        }

        public int MemberCount => _members.Count;

        /// <summary>
        /// 房主迁移: 当前房主离开时, 指派第一个成员为新Host
        /// </summary>
        public PMR_PlayerInfo MigrateHost()
        {
            foreach (var m in _members)
            {
                if (!m.isHost)
                {
                    m.isHost = true;
                    return m;
                }
            }
            return null;
        }
    }
}
