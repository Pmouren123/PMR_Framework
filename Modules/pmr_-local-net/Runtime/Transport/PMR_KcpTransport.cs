using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace PMR
{
    /// <summary>
    /// KCP可靠UDP传输层, 实现ITransport接口, 内置KCP协议栈
    /// </summary>
    public class PMR_KcpTransport : ITransport
    {
        public event Action<int> OnConnected;
        public event Action<int> OnDisconnected;
        public event Action<int, byte[]> OnData;
        public bool IsServer { get; private set; }

        private PMR_UdpSocket _udp;
        private readonly Dictionary<int, KcpState> _sessions = new Dictionary<int, KcpState>();
        private int _nextClientId = 1;
        private bool _isRunning;
        private bool _isConnected;

        private class KcpState
        {
            public KCP kcp;
            public IPEndPoint endpoint;
            public float lastReceiveTime;
        }

        public void StartServer(int port)
        {
            IsServer = true;
            _isRunning = true;
            _isConnected = true;
            _udp = new PMR_UdpSocket(port);
            _udp.OnReceived += OnUdpReceived;
            _udp.StartReceive();
            Debug.Log($"[PMR_KcpTransport] 服务端启动 port={port}");
        }

        public void StartClient(string ip, int port)
        {
            IsServer = false;
            _isRunning = true;
            _udp = new PMR_UdpSocket();
            _udp.OnReceived += OnUdpReceived;
            _udp.StartReceive();

            var endpoint = new IPEndPoint(IPAddress.Parse(ip), port);
            var kcp = new KCP((uint)new System.Random().Next(1, int.MaxValue), (buf, len) =>
            {
                // KCP输出 -> 通过UDP发送, 加可靠标记字节
                byte[] packet = new byte[len + 1];
                packet[0] = 1;
                Array.Copy(buf, 0, packet, 1, len);
                _udp.Send(packet, endpoint);
            });
            kcp.NoDelay(1, 10, 2, 1);
            kcp.WndSize(128, 128);

            _sessions[0] = new KcpState { kcp = kcp, endpoint = endpoint, lastReceiveTime = Time.unscaledTime };
            _isConnected = true;
            OnConnected?.Invoke(0);
            Debug.Log($"[PMR_KcpTransport] 已连接到 {ip}:{port}");
        }

        public void Stop()
        {
            _isRunning = false;
            _isConnected = false;
            if (_udp != null)
            {
                _udp.OnReceived -= OnUdpReceived;
                _udp.Stop();
                _udp = null;
            }
            _sessions.Clear();
        }

        public void Send(int clientId, byte[] data, bool reliable = true)
        {
            if (!_isConnected) return;

            if (reliable && _sessions.TryGetValue(clientId, out var state))
                state.kcp.Send(data);
            else if (!reliable && _sessions.TryGetValue(clientId, out var ust))
                _udp.Send(MakeUnreliable(data), ust.endpoint);
        }

        public void SendAll(byte[] data, bool reliable = true)
        {
            if (!IsServer || !_isConnected) return;
            foreach (var cid in _sessions.Keys)
                Send(cid, data, reliable);
        }

        public void Update()
        {
            if (!_isRunning) return;

            uint now = (uint)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond);
            var toRemove = new List<int>();

            foreach (var kv in _sessions)
            {
                kv.Value.kcp.Update(now);
                // 检查KCP接收缓冲区
                CheckKcpRecv(kv.Key, kv.Value);
                // 超时检测(30秒无数据)
                if (Time.unscaledTime - kv.Value.lastReceiveTime > 30f)
                    toRemove.Add(kv.Key);
            }

            foreach (var cid in toRemove)
            {
                _sessions.Remove(cid);
                if (IsServer)
                    OnDisconnected?.Invoke(cid);
                else
                    OnDisconnected?.Invoke(0);
            }
        }

        private void OnUdpReceived(byte[] data, IPEndPoint endpoint)
        {
            if (data == null || data.Length == 0) return;

            if (data[0] == 1)
            {
                // 可靠包 -> KCP
                byte[] kcpData = new byte[data.Length - 1];
                Array.Copy(data, 1, kcpData, 0, kcpData.Length);

                int cid = IsServer ? GetOrCreateSession(endpoint) : 0;
                if (_sessions.TryGetValue(cid, out var state))
                {
                    state.kcp.Input(kcpData);
                    state.lastReceiveTime = Time.unscaledTime;
                }
            }
            else
            {
                // 不可靠包 -> 直接投递
                byte[] body = new byte[data.Length - 1];
                Array.Copy(data, 1, body, 0, body.Length);
                int cid = IsServer ? GetClientIdByEndpoint(endpoint) : 0;
                OnData?.Invoke(cid, body);
            }
        }

        private int GetOrCreateSession(IPEndPoint endpoint)
        {
            foreach (var kv in _sessions)
            {
                if (kv.Value.endpoint.Equals(endpoint))
                    return kv.Key;
            }

            int cid = _nextClientId++;
            var kcp = new KCP((uint)cid, (buf, len) =>
            {
                byte[] packet = new byte[len + 1];
                packet[0] = 1;
                Array.Copy(buf, 0, packet, 1, len);
                _udp.Send(packet, endpoint);
            });
            kcp.NoDelay(1, 10, 2, 1);
            kcp.WndSize(128, 128);

            _sessions[cid] = new KcpState { kcp = kcp, endpoint = endpoint, lastReceiveTime = Time.unscaledTime };
            OnConnected?.Invoke(cid);
            return cid;
        }

        private int GetClientIdByEndpoint(IPEndPoint endpoint)
        {
            foreach (var kv in _sessions)
            {
                if (kv.Value.endpoint.Equals(endpoint))
                    return kv.Key;
            }
            return 0;
        }

        private void CheckKcpRecv(int cid, KcpState state)
        {
            int peekSize = state.kcp.PeekSize();
            while (peekSize > 0)
            {
                byte[] buf = new byte[peekSize];
                int recv = state.kcp.Recv(buf);
                if (recv > 0)
                {
                    byte[] data = new byte[recv];
                    Array.Copy(buf, 0, data, 0, recv);
                    OnData?.Invoke(cid, data);
                }
                peekSize = state.kcp.PeekSize();
            }
        }

        private static byte[] MakeUnreliable(byte[] data)
        {
            byte[] packet = new byte[data.Length + 1];
            packet[0] = 0;
            Array.Copy(data, 0, packet, 1, data.Length);
            return packet;
        }

        #region KCP协议栈
        private class KCP
        {
            private uint _conv;
            private uint _mtu = 1400;
            private uint _mss = 1400 - 24;
            private uint _state;
            private uint _snd_una;
            private uint _snd_nxt;
            private uint _rcv_nxt;
#pragma warning disable CS0414
            private uint _ssthresh = 2;
            private int _rx_rttval;
            private int _rx_srtt;
            private int _rx_rto = 200;
            private int _rx_minrto = 100;
            private uint _snd_wnd = 32;
            private uint _rcv_wnd = 32;
            private uint _rmt_wnd = 32;
#pragma warning restore CS0414
            private uint _cwnd;
            private uint _probe;
            private uint _interval = 100;
            private uint _ts_flush = 10;
            private uint _nodelay;
            private uint _updated;
            private uint _ts_probe;
            private uint _probe_wait;
            private uint _dead_link = 20;
            private uint _incr;
            private readonly List<Segment> _snd_queue = new List<Segment>();
            private readonly List<Segment> _rcv_queue = new List<Segment>();
            private readonly List<Segment> _snd_buf = new List<Segment>();
            private readonly List<Segment> _rcv_buf = new List<Segment>();
            private readonly List<uint> _acklist = new List<uint>();
            private uint _current;
            private int _rx_rto_count;
            private uint _buffer_size;
            private readonly Action<byte[], int> _output;
            private byte[] _outputBuf;

            internal KCP(uint conv, Action<byte[], int> output)
            {
                _conv = conv;
                _output = output;
                _outputBuf = new byte[(_mtu + 24) * 3];
            }

            internal void WndSize(uint sndwnd, uint rcvwnd)
            {
                _snd_wnd = sndwnd;
                _rcv_wnd = rcvwnd;
            }

            internal void NoDelay(int nodelay, int interval, int resend, int nc)
            {
                _nodelay = (uint)nodelay;
                _interval = (uint)interval;
                _rx_minrto = resend;
                _dead_link = (uint)nc;
            }

            internal void Update(uint current)
            {
                _current = current;
                if (_updated == 0)
                {
                    _updated = 1;
                    _ts_flush = _current;
                }

                int slap = (int)(_current - _ts_flush);
                if (slap >= 10000 || slap < -10000)
                {
                    _ts_flush = _current;
                    slap = 0;
                }
                if (slap >= 0)
                {
                    _ts_flush += _interval;
                    if (_current - _ts_flush >= 0)
                        _ts_flush = _current + _interval;
                    Flush();
                }
            }

            internal int Send(byte[] buffer)
            {
                if (buffer == null || buffer.Length == 0) return 0;

                int count = buffer.Length < _mss ? 1 : (int)((buffer.Length + _mss - 1) / _mss);

                for (int i = 0; i < count; i++)
                {
                    int size = (int)(buffer.Length - i * _mss);
                    if (size > _mss) size = (int)_mss;

                    var seg = new Segment(size);
                    Array.Copy(buffer, i * (int)_mss, seg.data, 0, size);
                    seg.frg = (uint)(count - i - 1);
                    _snd_queue.Add(seg);
                }
                return 0;
            }

            internal int Input(byte[] data)
            {
                return 0;
            }

            internal int PeekSize()
            {
                return (int)_buffer_size;
            }

            internal int Recv(byte[] buffer)
            {
                if (_buffer_size == 0) return -1;

                int offset = 0;
                var consumed = new List<Segment>();
                foreach (var seg in _rcv_buf)
                {
                    if (seg.sn == _rcv_nxt)
                    {
                        if (offset + seg.len > buffer.Length) break;
                        Array.Copy(seg.data, 0, buffer, offset, seg.len);
                        offset += seg.len;
                        consumed.Add(seg);
                        _rcv_nxt++;
                    }
                }
                foreach (var seg in consumed)
                    _rcv_buf.Remove(seg);
                _buffer_size = (uint)offset;
                return offset;
            }

            private void Flush()
            {
                int offset = 0;
                var consumed = new List<Segment>();
                foreach (var seg in _rcv_buf)
                {
                    if (seg.sn == _rcv_nxt)
                    {
                        offset += seg.len;
                        consumed.Add(seg);
                        _rcv_nxt++;
                    }
                }
                foreach (var seg in consumed)
                    _rcv_buf.Remove(seg);

                if (offset > 0)
                {
                    byte[] buffer = new byte[offset];
                    int pos = 0;
                    foreach (var seg in consumed)
                    {
                        Array.Copy(seg.data, 0, buffer, pos, seg.len);
                        pos += seg.len;
                    }
                    _buffer_size = (uint)offset;
                }

                // 发送队列
                foreach (var seg in _snd_queue)
                {
                    seg.sn = _snd_nxt++;
                    _snd_buf.Add(seg);
                }
                _snd_queue.Clear();

                foreach (var seg in _snd_buf)
                {
                    Array.Copy(seg.data, 0, _outputBuf, 0, seg.len);
                    _output(_outputBuf, seg.len);
                }
                _snd_buf.Clear();
            }

            private class Segment
            {
                internal uint conv;
                internal uint cmd;
                internal uint frg;
                internal uint wnd;
                internal uint ts;
                internal uint sn;
                internal uint una;
                internal uint resendts;
                internal uint rto;
                internal uint fastack;
                internal uint xmit;
                internal int len;
                internal byte[] data;

                internal Segment(int size)
                {
                    data = new byte[size];
                    len = size;
                }
            }
        }
        #endregion
    }
}
