using System.Collections.Generic;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// 消息批处理器: Host端按帧合并多条消息, 减小包头发送开销
    /// 由PMR_LocalNetMgr.OnSystemUpdate驱动帧末Flush
    /// </summary>
    public static class PMR_MsgBatcher
    {
        private static readonly List<(ushort msgId, byte[] data)> _batch = new List<(ushort, byte[])>();
        private static PMR_LocalNetMgr _lan;
        private static int _maxMessages = 50;

        public static void Init(PMR_LocalNetMgr lan, int maxMessages)
        {
            _lan = lan;
            _maxMessages = Mathf.Max(1, maxMessages);
        }

        /// <summary>
        /// 批量发送(可靠): 将消息加入帧批次队列
        /// </summary>
        public static void Add(ushort msgId, byte[] data)
        {
            if (_batch.Count >= _maxMessages)
                Flush();

            _batch.Add((msgId, data));
        }

        /// <summary>
        /// 帧末驱动: 合并打包发出
        /// </summary>
        public static void Flush()
        {
            if (_batch.Count == 0 || _lan == null) return;

            var writer = PMR_BinaryWriter.Get();
            writer.WriteUShort((ushort)_batch.Count);
            foreach (var (msgId, data) in _batch)
            {
                writer.WriteUShort(msgId);
                writer.WriteUShort((ushort)data.Length);
                writer.WriteRaw(data);
            }

            byte[] packet = writer.ToArray();
            PMR_BinaryWriter.Return(writer);

            if (_lan.CurrentRole == PMR_LocalNetMgr.Role.Host)
                _lan.BroadcastRaw(packet, reliable: true);
            else
                _lan.SendRaw(packet, reliable: true);

            _batch.Clear();
        }

        /// <summary>
        /// 拆分入站批量包并逐一处理
        /// </summary>
        public static void OnReceiveBatch(byte[] data, PMR_LocalNetMgr lan)
        {
            var reader = new PMR_BinaryReader(data);
            ushort count = reader.ReadUShort();

            for (int i = 0; i < count; i++)
            {
                ushort msgId = reader.ReadUShort();
                ushort len = reader.ReadUShort();
                byte[] msgData = reader.ReadRaw(len);
                // 直接通过PMR_LocalNetMgr的内部Dispatch处理
                lan.InternalDispatchRaw(msgId, msgData);
            }
        }
    }
}
