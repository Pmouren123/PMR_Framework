using System;

namespace PMR
{
    /// <summary>
    /// Client端房间逻辑: 加入/离开请求, 通过PMR_LocalNetMgr发送类型化消息
    /// </summary>
    public class PMR_RoomClient
    {
        private PMR_PlayerMapper _playerMapper;
        private bool _isConnected;

#pragma warning disable CS0067
        public event Action OnRemoteJoinFail;
        public event Action OnRemoteLeave;
#pragma warning restore CS0067

        public PMR_RoomClient(PMR_PlayerMapper playerMapper)
        {
            _playerMapper = playerMapper;
        }

        public void SetConnected()
        {
            _isConnected = true;
        }

        public void Join(PMR_RoomAdvert advert)
        {
            if (!_isConnected) return;

            var mgr = PMR_LocalNetMgr.Instance;
            if (mgr == null) return;

            var msg = new PMR_RoomJoinMsg
            {
                roomId = advert.roomId,
                ip = PMR_IpRegistrar.LocalIP,
                playerName = ""
            };
            mgr.Send(msg);
        }

        public void Leave()
        {
            if (!_isConnected) return;

            var mgr = PMR_LocalNetMgr.Instance;
            if (mgr == null) return;

            var msg = new PMR_RoomLeaveMsg
            {
                ip = PMR_IpRegistrar.LocalIP
            };
            mgr.Send(msg);
        }
    }
}
