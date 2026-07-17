using UnityEngine;

/// <summary>出生点接口, 实现此接口后 PMR_NetworkSync 自动识别为玩家出生点</summary>
public interface IPlayerSpawnPoint
{
    Vector3 Position { get; }
    Quaternion Rotation { get; }
}
