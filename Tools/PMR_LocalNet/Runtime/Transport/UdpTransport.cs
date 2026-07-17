using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace PMR
{
    /// <summary>UDP 传输层, 内置可靠层 + 分片 + 弱网优化 (SRTT/RTO)</summary>
    public class UdpTransport : ITransport
    {
        public event Action<int> OnConnected;
        public event Action<int> OnDisconnected;
        public event Action<int, byte[]> OnData;
        public bool IsServer { get; private set; }

        private const int MTU = 1200;
        private const int HEADER_SIZE = 16;
        private const int MAX_PAYLOAD = MTU - HEADER_SIZE;
        private const int MAX_RETRIES = 5;
        private const float MIN_RTO = 0.2f;
        private const float MAX_RTO = 3f;
        private const float FRAG_TIMEOUT = 5f;

        private UdpClient socket;
        private IPEndPoint remoteEp;
        private readonly Dictionary<int, IPEndPoint> clientEndpoints = new Dictionary<int, IPEndPoint>();
        private readonly Dictionary<IPEndPoint, int> endpointToClientId = new Dictionary<IPEndPoint, int>();
        private int nextClientId;

        // 可靠层
        private uint seqCounter;
        private uint lastReceivedSeq;
        private uint ackSeq;
        private ushort ackBitmask;
        private readonly Dictionary<uint, PendingPacket> pendingPackets = new Dictionary<uint, PendingPacket>();
        private readonly List<uint> toRemove = new List<uint>();
        private float srtt = 0.5f;    // 平滑 RTT
        private float rto = 0.5f;     // 重传超时
        private bool hasRttSample;

        // 分片重组
        private readonly Dictionary<uint, FragBuffer> fragBuffers = new Dictionary<uint, FragBuffer>();

        // 批量发送缓冲 (packet coalescing)
        private readonly List<byte[]> sendBuffer = new List<byte[]>();
        private const float SEND_INTERVAL = 0.01f;
        private float sendTimer;
        private bool isRunning;
        private bool isConnected;
        private CancellationTokenSource cts;

        private struct PendingPacket
        {
            public byte[] data;
            public float sendTime;
            public int retries;
            public bool reliable;
        }

        private class FragBuffer
        {
            public byte[][] parts;
            public int receivedCount;
            public float createTime;
            public int totalLen;
        }

        public void StartServer(int port)
        {
            IsServer = true;
            isRunning = true;
            cts = new CancellationTokenSource();
            socket = new UdpClient(port);
            socket.EnableBroadcast = true;
            _ = ReceiveLoop();
            Debug.Log($"[UdpTransport] 服务端启动 port={port}");
        }

        public void StartClient(string ip, int port)
        {
            IsServer = false;
            isRunning = true;
            cts = new CancellationTokenSource();
            socket = new UdpClient();
            socket.EnableBroadcast = true;
            remoteEp = new IPEndPoint(IPAddress.Parse(ip), port);
            _ = ReceiveLoop();

            // 发送连接请求
            SendRaw(BuildHeader(PacketType.Connect, seqCounter++, 0, 0, 0, 0));
        }

        public void Stop()
        {
            if (isConnected)
            {
                SendRaw(BuildHeader(PacketType.Disconnect, seqCounter++, 0, 0, 0, 0));
            }
            isRunning = false;
            isConnected = false;
            cts?.Cancel();
            try { socket?.Close(); } catch { }
            socket?.Dispose();
            socket = null;
            pendingPackets.Clear();
            fragBuffers.Clear();
            clientEndpoints.Clear();
            endpointToClientId.Clear();
            sendBuffer.Clear();
        }

        public void Send(int clientId, byte[] data, bool reliable = true)
        {
            if (!isConnected) return;
            if (data == null || data.Length == 0) return;

            if (reliable)
            {
                // 可靠: 排队等待批量发送
                var hdr = BuildHeader(PacketType.Reliable, seqCounter, 0, 0, 0, 0);
                var packet = MergeHeaderPayload(hdr, data);

                if (packet.Length <= MTU)
                {
                    pendingPackets[seqCounter] = new PendingPacket
                    {
                        data = packet,
                        sendTime = Time.unscaledTime,
                        retries = 0,
                        reliable = true
                    };
                    seqCounter++;
                }
                else
                {
                    // 分片
                    uint fragId = seqCounter++;
                    int totalFrags = (data.Length + MAX_PAYLOAD - 1) / MAX_PAYLOAD;
                    for (byte i = 0; i < totalFrags; i++)
                    {
                        int offset = i * MAX_PAYLOAD;
                        int chunkLen = Math.Min(MAX_PAYLOAD, data.Length - offset);
                        var chunk = new byte[chunkLen];
                        Buffer.BlockCopy(data, offset, chunk, 0, chunkLen);

                        var fhdr = BuildHeader(PacketType.Reliable, fragId, 0, 0, i, (byte)totalFrags);
                        var fpacket = MergeHeaderPayload(fhdr, chunk);
                        pendingPackets[fragId + (uint)i] = new PendingPacket
                        {
                            data = fpacket,
                            sendTime = Time.unscaledTime,
                            retries = 0,
                            reliable = true
                        };
                    }
                }
            }
            else
            {
                // 不可靠: 直接发送
                var hdr = BuildHeader(PacketType.Unreliable, 0, 0, 0, 0, 0);
                var packet = MergeHeaderPayload(hdr, data);
                SendRaw(packet);
            }
        }

        public void SendAll(byte[] data, bool reliable = true)
        {
            if (!IsServer || !isConnected) return;
            foreach (var cid in clientEndpoints.Keys)
                Send(cid, data, reliable);
        }

        public void Update()
        {
            if (!isRunning) return;

            float now = Time.unscaledTime;

            // 重传检测
            toRemove.Clear();
            foreach (var kv in pendingPackets)
            {
                var pp = kv.Value;
                if (!pp.reliable) continue;
                if (now - pp.sendTime < rto) continue;

                if (pp.retries >= MAX_RETRIES)
                {
                    toRemove.Add(kv.Key);
                    if (!IsServer)
                    {
                        // Client: 重传耗尽, 断开
                        Debug.LogWarning("[UdpTransport] 重传耗尽, 断开连接");
                        isConnected = false;
                        OnDisconnected?.Invoke(0);
                        Stop();
                        return;
                    }
                    continue;
                }

                // 重传
                SendRaw(pp.data);
                pp.retries++;
                pp.sendTime = now;
                pendingPackets[kv.Key] = pp;
                rto = Math.Min(MAX_RTO, rto * 1.5f); // 退避
            }
            foreach (var id in toRemove) pendingPackets.Remove(id);
            toRemove.Clear();

            // 分片超时清理
            var expiredFrags = new List<uint>();
            foreach (var kv in fragBuffers)
            {
                if (now - kv.Value.createTime > FRAG_TIMEOUT)
                    expiredFrags.Add(kv.Key);
            }
            foreach (var id in expiredFrags) fragBuffers.Remove(id);

            // 可靠包批量发送
            sendTimer += Time.deltaTime;
            if (sendTimer >= SEND_INTERVAL && sendBuffer.Count == 0)
            {
                sendTimer = 0f;
                FlushReliablePackets();
            }
        }

        private void FlushReliablePackets()
        {
            // 收集待发送的可靠包
            sendBuffer.Clear();
            int totalSize = 0;
            foreach (var kv in pendingPackets)
            {
                var pp = kv.Value;
                if (!pp.reliable || pp.retries > 0) continue; // 新包才批量

                if (totalSize + pp.data.Length <= MTU)
                {
                    sendBuffer.Add(pp.data);
                    totalSize += pp.data.Length;
                    pp.retries = -1; // 标记已发送
                    pp.sendTime = Time.unscaledTime;
                    pendingPackets[kv.Key] = pp;
                }
            }

            foreach (var data in sendBuffer)
                SendRaw(data);
            sendBuffer.Clear();
        }

        #region 网络收发

        private async Task ReceiveLoop()
        {
            while (isRunning)
            {
                try
                {
                    var result = await socket.ReceiveAsync();
                    var ep = result.RemoteEndPoint;
                    ProcessPacket(ep, result.Buffer);
                }
                catch (ObjectDisposedException) { break; }
                catch (Exception e)
                {
                    if (isRunning) Debug.LogWarning($"[UdpTransport] 接收异常: {e.Message}");
                }
            }
        }

        private void SendRaw(byte[] data)
        {
            if (!isRunning) return;
            try
            {
                if (IsServer)
                {
                    foreach (var ep in clientEndpoints.Values)
                        socket.Send(data, data.Length, ep);
                }
                else if (remoteEp != null)
                {
                    socket.Send(data, data.Length, remoteEp);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[UdpTransport] 发送异常: {e.Message}");
            }
        }

        private void SendRawTo(IPEndPoint ep, byte[] data)
        {
            if (!isRunning) return;
            try { socket.Send(data, data.Length, ep); }
            catch (Exception e) { Debug.LogWarning($"[UdpTransport] 发送异常: {e.Message}"); }
        }

        private void ProcessPacket(IPEndPoint ep, byte[] data)
        {
            if (data.Length < HEADER_SIZE) return;

            ushort magic = (ushort)(data[0] | (data[1] << 8));
            if (magic != 0x504D) return;

            byte type = data[2];
            uint seq = (uint)(data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24));
            uint ackS = (uint)(data[8] | (data[9] << 8) | (data[10] << 16) | (data[11] << 24));
            ushort ackBits = (ushort)(data[12] | (data[13] << 8));
            byte fragId = data[14];
            byte fragCount = data[15];

            byte[] payload = null;
            if (data.Length > HEADER_SIZE)
            {
                payload = new byte[data.Length - HEADER_SIZE];
                Buffer.BlockCopy(data, HEADER_SIZE, payload, 0, payload.Length);
            }

            switch ((PacketType)type)
            {
                case PacketType.Connect:
                    HandleConnect(ep, seq, ackS, ackBits);
                    break;
                case PacketType.Disconnect:
                    HandleDisconnect(ep);
                    break;
                case PacketType.Reliable:
                    HandleReliable(ep, seq, ackS, ackBits, fragId, fragCount, payload);
                    break;
                case PacketType.Unreliable:
                    HandleUnreliable(ep, seq, ackS, ackBits, payload);
                    break;
                case PacketType.Ack:
                    HandleAck(ackS, ackBits);
                    break;
            }
        }

        private void HandleConnect(IPEndPoint ep, uint seq, uint ackSeq, ushort ackBits)
        {
            if (IsServer)
            {
                // 新客户端: 分配 clientId
                int cid;
                if (endpointToClientId.TryGetValue(ep, out cid))
                {
                    // 已存在, 发送 ACK 确认
                    var ackPkt = BuildAckPacket(seq, ackSeq, ackBits);
                    SendRawTo(ep, ackPkt);
                    return;
                }

                cid = nextClientId++;
                clientEndpoints[cid] = ep;
                endpointToClientId[ep] = cid;

                // 发送确认
                var ackPkt2 = BuildAckPacket(seq, ackSeq, ackBits);
                SendRawTo(ep, ackPkt2);

                OnConnected?.Invoke(cid);
                Debug.Log($"[UdpTransport] 客户端 #{cid} 连接 {ep}");
            }
            else
            {
                // Client 收到服务器的 Connect 响应
                if (!isConnected)
                {
                    isConnected = true;
                    OnConnected?.Invoke(0);
                    Debug.Log("[UdpTransport] 已连接到服务器");
                }
            }
        }

        private void HandleDisconnect(IPEndPoint ep)
        {
            if (IsServer)
            {
                if (endpointToClientId.TryGetValue(ep, out var cid))
                {
                    clientEndpoints.Remove(cid);
                    endpointToClientId.Remove(ep);
                    OnDisconnected?.Invoke(cid);
                    Debug.Log($"[UdpTransport] 客户端 #{cid} 断开");
                }
            }
            else
            {
                isConnected = false;
                OnDisconnected?.Invoke(0);
                Debug.Log("[UdpTransport] 服务器断开");
            }
        }

        private void HandleReliable(IPEndPoint ep, uint seq, uint ackSeq, ushort ackBits,
            byte fragId, byte fragCount, byte[] payload)
        {
            // 处理 ACK (捎带确认)
            HandleAck(ackSeq, ackBits);

            // 去重
            if (IsServer)
            {
                if (!endpointToClientId.TryGetValue(ep, out _)) return;
            }

            if (fragCount > 1)
            {
                // 分片重组
                HandleFragment(ep, seq, fragId, fragCount, payload);
                return;
            }

            if (payload == null) return;

            // 发送 ACK
            UpdateAckState(seq);
            SendAck(ep);

            int clientId = IsServer ? endpointToClientId[ep] : 0;
            OnData?.Invoke(clientId, payload);
        }

        private void HandleUnreliable(IPEndPoint ep, uint seq, uint ackSeq, ushort ackBits, byte[] payload)
        {
            if (payload == null) return;
            int clientId = IsServer ? endpointToClientId[ep] : 0;
            OnData?.Invoke(clientId, payload);
        }

        private void HandleAck(uint ackS, ushort ackBits)
        {
            // 清除已确认的可靠包
            toRemove.Clear();
            foreach (var kv in pendingPackets)
            {
                uint pseq = kv.Key;
                if (pseq == ackS || IsAckedInBitmask(pseq, ackS, ackBits))
                    toRemove.Add(pseq);
            }
            foreach (var id in toRemove)
            {
                pendingPackets.Remove(id);

                // 更新 RTT
                float rttSample = Time.unscaledTime;
                if (!hasRttSample)
                {
                    srtt = Math.Max(MIN_RTO, rttSample);
                    hasRttSample = true;
                }
                else
                {
                    srtt = 0.875f * srtt + 0.125f * rttSample;
                }
                rto = Mathf.Clamp(srtt * 2f, MIN_RTO, MAX_RTO);
            }
            toRemove.Clear();
        }

        private void HandleFragment(IPEndPoint ep, uint fragSeq, byte fragId, byte fragCount, byte[] payload)
        {
            if (!fragBuffers.TryGetValue(fragSeq, out var fb))
            {
                fb = new FragBuffer
                {
                    parts = new byte[fragCount][],
                    createTime = Time.unscaledTime,
                };
                fragBuffers[fragSeq] = fb;
            }

            if (fragId < fragCount)
            {
                fb.parts[fragId] = payload;
                fb.totalLen += payload?.Length ?? 0;
                fb.receivedCount++;
            }

            if (fb.receivedCount == fragCount)
            {
                // 重组完成
                var fullData = new byte[fb.totalLen];
                int offset = 0;
                for (int i = 0; i < fragCount; i++)
                {
                    if (fb.parts[i] != null)
                    {
                        Buffer.BlockCopy(fb.parts[i], 0, fullData, offset, fb.parts[i].Length);
                        offset += fb.parts[i].Length;
                    }
                }

                fragBuffers.Remove(fragSeq);

                // 发送 ACK
                UpdateAckState(fragSeq);
                SendAck(ep);

                int clientId = IsServer ? endpointToClientId[ep] : 0;
                OnData?.Invoke(clientId, fullData);
            }
        }

        private void UpdateAckState(uint seq)
        {
            if (seq > lastReceivedSeq)
            {
                ackBitmask <<= 1;
                lastReceivedSeq = seq;
                ackSeq = seq;
            }
            else
            {
                int diff = (int)(ackSeq - seq);
                if (diff > 0 && diff <= 16)
                    ackBitmask |= (ushort)(1 << (diff - 1));
            }
        }

        public void SendAck(IPEndPoint ep)
        {
            var pkt = BuildAckPacket(0, ackSeq, ackBitmask);
            SendRawTo(ep, pkt);
        }

        private static byte[] BuildAckPacket(uint seq, uint ackS, ushort ackBits)
        {
            return BuildHeader(PacketType.Ack, seq, ackS, ackBits, 0, 0);
        }

        private static bool IsAckedInBitmask(uint seq, uint ackS, ushort bitmask)
        {
            if (seq > ackS) return false;
            int diff = (int)(ackS - seq);
            if (diff == 0) return true;
            if (diff > 16) return false;
            return (bitmask & (1 << (diff - 1))) != 0;
        }

        #endregion

        #region 协议构建

        private enum PacketType : byte { Unreliable = 0, Reliable = 1, Ack = 2, Connect = 3, Disconnect = 4 }

        private static byte[] BuildHeader(PacketType type, uint seq, uint ackS, ushort ackBits,
            byte fragId, byte fragCount)
        {
            var hdr = new byte[HEADER_SIZE];
            hdr[0] = 0x4D;  // "PM"
            hdr[1] = 0x50;
            hdr[2] = (byte)type;
            hdr[3] = 0; // reserved
            hdr[4] = (byte)(seq & 0xFF);
            hdr[5] = (byte)((seq >> 8) & 0xFF);
            hdr[6] = (byte)((seq >> 16) & 0xFF);
            hdr[7] = (byte)((seq >> 24) & 0xFF);
            hdr[8] = (byte)(ackS & 0xFF);
            hdr[9] = (byte)((ackS >> 8) & 0xFF);
            hdr[10] = (byte)((ackS >> 16) & 0xFF);
            hdr[11] = (byte)((ackS >> 24) & 0xFF);
            hdr[12] = (byte)(ackBits & 0xFF);
            hdr[13] = (byte)((ackBits >> 8) & 0xFF);
            hdr[14] = fragId;
            hdr[15] = fragCount;
            return hdr;
        }

        private static byte[] MergeHeaderPayload(byte[] header, byte[] payload)
        {
            var result = new byte[HEADER_SIZE + payload.Length];
            Buffer.BlockCopy(header, 0, result, 0, HEADER_SIZE);
            Buffer.BlockCopy(payload, 0, result, HEADER_SIZE, payload.Length);
            return result;
        }

        #endregion
    }
}
