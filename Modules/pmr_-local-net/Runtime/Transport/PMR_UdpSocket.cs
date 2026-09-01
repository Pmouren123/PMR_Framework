using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace PMR
{
    /// <summary>
    /// UDP Socket封装: Send单播 / Broadcast广播 / StartReceive异步监听
    /// </summary>
    public class PMR_UdpSocket
    {
        private Socket _socket;
        private Thread _receiveThread;
        private volatile bool _isRunning;
        private CancellationTokenSource _cts;

        public event Action<byte[], IPEndPoint> OnReceived;
        public event Action<string> OnError;

        public bool IsRunning => _isRunning;
        public IPEndPoint RemoteEndPoint { get; set; }

        public PMR_UdpSocket(int bindPort = 0)
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);

            if (bindPort > 0)
                _socket.Bind(new IPEndPoint(IPAddress.Any, bindPort));
        }

        public void StartReceive()
        {
            if (_isRunning) return;
            _isRunning = true;
            _cts = new CancellationTokenSource();
            _receiveThread = new Thread(ReceiveLoop)
            {
                IsBackground = true,
                Name = "PMR_UdpSocket_Recv"
            };
            _receiveThread.Start();
        }

        public void Send(byte[] data, string ip, int port)
        {
            Send(data, new IPEndPoint(IPAddress.Parse(ip), port));
        }

        public void Send(byte[] data, IPEndPoint endpoint)
        {
            try { _socket.SendTo(data, endpoint); }
            catch (Exception ex) { OnError?.Invoke($"UDP发送失败: {ex.Message}"); }
        }

        public void Connect(IPEndPoint endpoint)
        {
            RemoteEndPoint = endpoint;
            _socket.Connect(endpoint);
        }

        public void Broadcast(byte[] data, int port)
        {
            try
            {
                _socket.EnableBroadcast = true;
                _socket.SendTo(data, new IPEndPoint(IPAddress.Broadcast, port));
            }
            catch (Exception ex) { OnError?.Invoke($"UDP广播失败: {ex.Message}"); }
        }

        public void Stop()
        {
            _isRunning = false;
            _cts?.Cancel();
            try { _socket?.Close(); } catch { }
            _socket = null;
        }

        private void ReceiveLoop()
        {
            byte[] buffer = new byte[2048];
            EndPoint remoteEndpoint = new IPEndPoint(IPAddress.Any, 0);

            while (_isRunning && !_cts.IsCancellationRequested)
            {
                try
                {
                    if (_socket.Available == 0)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    int received = _socket.ReceiveFrom(buffer, ref remoteEndpoint);
                    if (received > 0)
                    {
                        byte[] data = new byte[received];
                        Array.Copy(buffer, 0, data, 0, received);
                        OnReceived?.Invoke(data, (IPEndPoint)remoteEndpoint);
                    }
                }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }
            }
        }
    }
}
