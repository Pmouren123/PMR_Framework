using System.Collections.Generic;

namespace PMR
{
    /// <summary>IP到玩家的双向映射, 用IP作唯一标识</summary>
    public class PMR_PlayerMapper
    {
        private Dictionary<string, PMR_PlayerInfo> _ipToPlayer = new Dictionary<string, PMR_PlayerInfo>();

        public int Count => _ipToPlayer.Count;

        public void Add(string ip, PMR_PlayerInfo player)
        {
            _ipToPlayer[ip] = player;
        }

        public void Remove(string ip)
        {
            _ipToPlayer.Remove(ip);
        }

        public void RemoveAll()
        {
            _ipToPlayer.Clear();
        }

        public PMR_PlayerInfo GetByIp(string ip)
        {
            return _ipToPlayer.TryGetValue(ip, out var player) ? player : null;
        }

        public PMR_PlayerInfo GetByPlayerId(string playerId)
        {
            foreach (var kv in _ipToPlayer)
            {
                if (kv.Value.playerId == playerId)
                    return kv.Value;
            }
            return null;
        }

        public IEnumerable<PMR_PlayerInfo> AllPlayers => _ipToPlayer.Values;
    }
}
