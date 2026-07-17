using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using PMR;
using PMR_System;
using UnityEngine;
using UnityEngine.Networking;

namespace PMR
{
    public class PMR_NetMgr : PMR_BaseSystem, IUpdateSystem
    {
        private readonly Dictionary<string, PMR_WebSocketClient> wsClients = new Dictionary<string, PMR_WebSocketClient>();
        private int pendingHttpCount;

        public int PendingHttpCount => pendingHttpCount;

        #region HTTP (Axios风格)

        public class HttpHandler
        {
            public PMR_NetMgr Owner;
            public string BaseUrl = "";

            public PMR_HttpRequest Get(string url) => Request("GET", BaseUrl + url);
            public PMR_HttpRequest Post(string url) => Request("POST", BaseUrl + url);
            public PMR_HttpRequest Put(string url) => Request("PUT", BaseUrl + url);
            public PMR_HttpRequest Delete(string url) => Request("DELETE", BaseUrl + url);

            public HttpHandler Create(string baseUrl)
            {
                return new HttpHandler { Owner = Owner, BaseUrl = baseUrl.TrimEnd('/') };
            }

            private PMR_HttpRequest Request(string method, string url)
            {
                var req = new PMR_HttpRequest();
                req.Method = method;
                req.Url = url;
                req.Owner = Owner;
                return req;
            }
        }

        private HttpHandler _httpHandler;
        public HttpHandler Http => _httpHandler ?? (_httpHandler = new HttpHandler { Owner = this });

        internal void SendHttpRequest(PMR_HttpRequest request)
        {
            StartCoroutine(ExecuteHttpRequest(request));
        }

        private IEnumerator ExecuteHttpRequest(PMR_HttpRequest request)
        {
            pendingHttpCount++;

            var req = request.Method.ToUpper() switch
            {
                "GET" => UnityWebRequest.Get(request.BuildUrl()),
                "DELETE" => UnityWebRequest.Delete(request.BuildUrl()),
                _ => new UnityWebRequest(request.BuildUrl(), request.Method.ToUpper())
            };

            // Body
            if (request.BodyData != null && request.Method != "GET" && request.Method != "DELETE")
            {
                req.uploadHandler = new UploadHandlerRaw(request.BodyData);
                req.downloadHandler = new DownloadHandlerBuffer();
            }
            else if (request.Method != "GET")
            {
                req.downloadHandler = new DownloadHandlerBuffer();
            }

            // Headers
            foreach (var kv in request.Headers)
                req.SetRequestHeader(kv.Key, kv.Value);

            req.timeout = request.TimeoutSeconds;

            yield return req.SendWebRequest();
            pendingHttpCount--;

            var response = new PMR_HttpResponse
            {
                Url = request.Url,
                StatusCode = (int)req.responseCode,
                IsSuccess = req.result == UnityWebRequest.Result.Success,
                Body = req.downloadHandler?.text,
                RawData = req.downloadHandler?.data,
                Error = req.error
            };

            if (response.IsSuccess) request.OnThen?.Invoke(response);
            else request.OnCatch?.Invoke(response);

            try { req.Dispose(); } catch { }
        }

        #endregion

        #region WebSocket

        public void ConnectWS(string url, Dictionary<string, string> headers = null,
            Action onOpen = null, Action<byte[]> onMessage = null,
            Action<string> onClose = null, Action<string> onError = null)
        {
            if (wsClients.ContainsKey(url))
            {
                Debug.LogWarning($"[PMR_Net] WebSocket {url} 已连接，先断开旧连接。");
                DisconnectWS(url);
            }

            var client = new PMR_WebSocketClient(url, headers);
            if (onOpen != null) client.Opened += onOpen;
            if (onMessage != null) client.MessageReceived += onMessage;
            if (onClose != null) client.Closed += onClose;
            if (onError != null) client.Error += onError;

            wsClients[url] = client;
            client.Connect();
        }

        public void SendWS(string url, byte[] data)
        {
            if (wsClients.TryGetValue(url, out var client))
                client.Send(data);
            else
                Debug.LogWarning($"[PMR_Net] WebSocket {url} 未连接。");
        }

        public void SendWSText(string url, string text)
        {
            SendWS(url, Encoding.UTF8.GetBytes(text));
        }

        public void DisconnectWS(string url)
        {
            if (wsClients.TryGetValue(url, out var client))
            {
                client.Close();
                wsClients.Remove(url);
            }
        }

        public bool IsWSConnected(string url)
        {
            return wsClients.TryGetValue(url, out _);
        }

        #endregion

        public bool Enabled { get; private set; }

        protected override void OnInitSystem()
        {
            Enabled = PMR_Framework.Instance.Setting.enableServerNet;
            if (!Enabled)
                Debug.Log("[PMR_Net] 未启用 (Setting.enableServerNet=false)");
        }

        public void OnSystemUpdate() { }

        protected override void OnDisposeSystem()
        {
            foreach (var kv in wsClients)
                kv.Value.Dispose();
            wsClients.Clear();
        }
    }

    /// <summary>Axios 风格请求构建器</summary>
    public class PMR_HttpRequest
    {
        internal string Method;
        internal string Url;
        internal PMR_NetMgr Owner;
        internal readonly Dictionary<string, string> Headers = new Dictionary<string, string>();
        internal readonly Dictionary<string, string> Params = new Dictionary<string, string>();
        internal byte[] BodyData;
        internal int TimeoutSeconds = 10;
        internal Action<PMR_HttpResponse> OnThen;
        internal Action<PMR_HttpResponse> OnCatch;

        /// <summary>设置请求头</summary>
        public PMR_HttpRequest SetHeader(string key, string value)
        {
            Headers[key] = value;
            return this;
        }

        /// <summary>设置查询参数</summary>
        public PMR_HttpRequest SetParam(string key, string value)
        {
            Params[key] = value;
            return this;
        }

        /// <summary>设置 Body (指定 Content-Type)</summary>
        public PMR_HttpRequest SetBody(string data, string contentType)
        {
            BodyData = Encoding.UTF8.GetBytes(data ?? "");
            Headers["Content-Type"] = contentType;
            return this;
        }

        /// <summary>设置 JSON Body (字符串)</summary>
        public PMR_HttpRequest SetJson(string json) => SetBody(json, "application/json");

        /// <summary>设置 JSON Body (对象, 用 JsonUtility 序列化)</summary>
        public PMR_HttpRequest SetJson<T>(T obj) => SetBody(JsonUtility.ToJson(obj), "application/json");

        /// <summary>设置 Form Body (application/x-www-form-urlencoded)</summary>
        public PMR_HttpRequest SetForm(Dictionary<string, string> fields)
        {
            var sb = new StringBuilder();
            int i = 0;
            foreach (var kv in fields)
            {
                if (i++ > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key));
                sb.Append('=');
                sb.Append(Uri.EscapeDataString(kv.Value));
            }
            return SetBody(sb.ToString(), "application/x-www-form-urlencoded");
        }

        /// <summary>设置纯文本 Body</summary>
        public PMR_HttpRequest SetText(string text) => SetBody(text, "text/plain");

        /// <summary>设置原始二进制 Body</summary>
        public PMR_HttpRequest SetRaw(byte[] data, string contentType = "application/octet-stream")
        {
            BodyData = data;
            Headers["Content-Type"] = contentType;
            return this;
        }

        /// <summary>设置超时(秒)</summary>
        public PMR_HttpRequest SetTimeout(int seconds)
        {
            TimeoutSeconds = Math.Max(1, seconds);
            return this;
        }

        /// <summary>成功回调</summary>
        public PMR_HttpRequest Then(Action<PMR_HttpResponse> callback)
        {
            OnThen = callback;
            return this;
        }

        /// <summary>失败回调</summary>
        public PMR_HttpRequest Catch(Action<PMR_HttpResponse> callback)
        {
            OnCatch = callback;
            return this;
        }

        /// <summary>发送请求</summary>
        public void Send()
        {
            Owner?.SendHttpRequest(this);
        }

        internal string BuildUrl()
        {
            if (Params.Count == 0) return Url;

            var sb = new StringBuilder(Url);
            sb.Append(Url.Contains("?") ? "&" : "?");
            int i = 0;
            foreach (var kv in Params)
            {
                if (i++ > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key));
                sb.Append('=');
                sb.Append(Uri.EscapeDataString(kv.Value));
            }
            return sb.ToString();
        }
    }
}
