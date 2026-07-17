using System.Collections;
using System;

namespace PMR
{
    /// <summary>异步初始化接口: 实现此接口的 System 会在协程中完成初始化</summary>
    public interface IAsyncInitSystem
    {
        /// <summary>异步初始化协程, yield return 等待资源加载完成后返回</summary>
        IEnumerator OnAsyncInit(Action<float> onProgress = null);
    }
}
