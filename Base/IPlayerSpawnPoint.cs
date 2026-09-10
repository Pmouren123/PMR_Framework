using UnityEngine;

/// <summary>出生点接口, 实现此接口后可由 PMR_NetworkSync.GetNextSpawnPoint / PMR_NetworkPlayer.Spawn*AtSpawnPoint 循环取用</summary>
public interface IPlayerSpawnPoint
{
    Vector3 Position { get; }
    Quaternion Rotation { get; }
}
