using System.Net;
using System.Net.Sockets;

namespace PMR
{
    /// <summary>IP注册器: 记录本机局域网IP</summary>
    public static class PMR_IpRegistrar
    {
        public static string LocalIP { get; private set; }

        static PMR_IpRegistrar()
        {
            Register();
        }

        public static void Register()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork)
                    {
                        LocalIP = ip.ToString();
                        return;
                    }
                }
            }
            catch { }
            LocalIP = "127.0.0.1";
        }
    }
}
