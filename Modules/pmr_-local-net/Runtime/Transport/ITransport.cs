using System;

namespace PMR
{
    public interface ITransport
    {
        event Action<int> OnConnected;
        event Action<int> OnDisconnected;
        event Action<int, byte[]> OnData;
        bool IsServer { get; }
        void StartServer(int port);
        void StartClient(string ip, int port);
        void Stop();
        void Send(int clientId, byte[] data, bool reliable = true);
        void SendAll(byte[] data, bool reliable = true);
        void Update();
    }
}
