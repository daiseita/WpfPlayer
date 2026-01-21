// VcaEventReceiver.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WpfPlayer.Vca
{
    /// <summary>
    /// VCA 事件接收器。
    /// 【新版】職責：使用 ManagedVcaReceiver (C++/CLI 橋樑) 從 C++ 核心接收 VCA 數據，
    /// 並將資料流餵給 VcdStreamProcessor。
    /// </summary>
    public class VcaEventReceiver : IDisposable
    {
        private readonly string _rtspUrl;
        private readonly VcdStreamProcessor _streamProcessor;
        private readonly ManagedVcaReceiver _receiver;
        private readonly List<byte> _dataBuffer = new List<byte>(8192);
        private bool _isDisposed;

        public VcaEventReceiver(string rtspUrl, VcdStreamProcessor streamProcessor)
        {
            _rtspUrl = rtspUrl;
            _streamProcessor = streamProcessor ?? throw new ArgumentNullException(nameof(streamProcessor));

            // 1. 建立 C++/CLI 橋樑的實例
            _receiver = new ManagedVcaReceiver();

            // 2. 訂閱來自 C++ 核心的數據回呼事件
            _receiver.OnVcaDataReceived += OnNativeDataReceived;
        }

        /// <summary>
        /// 開始接收 VCA 事件。此方法現在會立即返回，因為讀取操作在 C++ 的背景執行緒中進行。
        /// </summary>
        public Task StartReceivingAsync(CancellationToken cancellationToken = default)
        {
            if (_isDisposed)
                throw new ObjectDisposedException(nameof(VcaEventReceiver));

            Debug.WriteLine($"[VcaEventReceiver] Starting in-process receiver for {_rtspUrl}");

            // 3. 呼叫橋樑的 Start 方法，這會啟動 C++ 的背景讀取執行緒
            _receiver.Start(_rtspUrl);

            // 因為實際工作在背景執行緒，所以主方法可以立即完成
            return Task.CompletedTask;
        }

        /// <summary>
        /// 停止接收 VCA 事件並釋放資源。
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;

            Debug.WriteLine($"[VcaEventReceiver] Disposing receiver for {_rtspUrl}");

            // 4. 呼叫橋樑的 Dispose 方法，它會負責停止 C++ 執行緒並清理所有資源
            _receiver.Dispose();

            _isDisposed = true;
        }

        /// <summary>
        /// 這個方法會在 C++ 核心讀到 VCA 數據時被回呼執行。
        /// </summary>
        /// <param name="data">從 C++ 傳來的、已經複製好的 byte[] 陣列。</param>
        private void OnNativeDataReceived(byte[] data)
        {
            if (_isDisposed) return;

            // 5. 將收到的數據加入緩衝區
            _dataBuffer.AddRange(data);

            // 6. 將緩衝區的數據交給解析器處理（處理邏輯與之前完全一樣）
            _streamProcessor.ProcessBuffer(_dataBuffer);
        }
    }
}