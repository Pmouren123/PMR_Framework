using System;

namespace PMR
{
    public class PMR_WebSocketEvent
    {
        public string Url;
        public byte[] Data;
        public string Text;
        public string Error;
        public object UserState;

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(Error)) return $"WS Error [{Url}]: {Error}";
            if (Data != null) return $"WS Data [{Url}]: {Data.Length} bytes";
            if (!string.IsNullOrEmpty(Text)) return $"WS Text [{Url}]: {Text}";
            return $"WS Event [{Url}]";
        }
    }

    public class PMR_HttpResponse
    {
        public string Url;
        public int StatusCode;
        public bool IsSuccess;
        public string Body;
        public byte[] RawData;
        public string Error;
        public int RetryCount;
        public object UserState;

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(Error)) return $"HTTP [{StatusCode}] {Url}: {Error}";
            return $"HTTP [{StatusCode}] {Url}: {(Body?.Length ?? 0)} chars";
        }
    }
}
