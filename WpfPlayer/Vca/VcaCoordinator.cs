// VcaCoordinator.cs
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using WpfPlayer.Models;
using WpfPlayer.Vca;
using WpfPlayer.ViewModels;

namespace WpfPlayer.Vca
{
    public class VcaCoordinator : IDisposable 
    {
        private readonly VcdEventHub _eventHub;
        private readonly ConcurrentDictionary<string, VcaEventReceiver> _activeReceivers = new();
        private readonly VideoMatrixManager _matrixManager;
        // 2. 新增 Logger 成員
        private readonly VcaEventLogger _eventLogger;
        private bool _isDisposed;
        public VcaCoordinator(VideoMatrixManager matrixManager)
        {
            _matrixManager = matrixManager;
            _eventHub = new VcdEventHub();

            // 訂閱所有我們關心的原始事件            
            _eventHub.FrameInfoParsed += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessFrameInfo(data));
            _eventHub.ObjectUpdated += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessObjectUpdated(data));
            _eventHub.ObjectRemoved += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessObjectRemoved(data));
            _eventHub.CounterUpdateParsed += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessCounterUpdate(data));
            _eventHub.FireAlarmParsed += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessFireAlarm(data));
            _eventHub.CrowdDensityParsed += (cam, data) => BroadcastToManagers(cam, manager => manager.ProcessCrowdDensity(data));

            _eventLogger = new VcaEventLogger(_eventHub);
        }
        private void BroadcastToManagers(string cameraName, Action<VcaStateManager> action)
        {
            var targetCells = _matrixManager.FindCellsByCameraName(cameraName);
            foreach (var cell in targetCells)
            {
                if (cell.VcaState != null)
                {
                    // 對每一個找到的 VcaStateManager 執行傳入的動作
                    action(cell.VcaState);
                }
            }
        }
     

        // 當一個頻道開始播放時，由外部呼叫此方法
        public void StartVcaForCamera(CameraInfo camera)
        {            
            // 【修改】使用 MainPlaybackSource 屬性，並檢查 VcaUrl
            if (camera?.MainPlaybackSource is not RtspPlaybackSource rtsp || string.IsNullOrEmpty(rtsp.VcaUrl))
            {
                return; // 如果不是 RTSP 或沒有 VCA URL，則不啟動
            }
            if (_activeReceivers.ContainsKey(camera.Name)) return;

            var streamProcessor = new VcdStreamProcessor(camera.Name, _eventHub);
            var receiver = new VcaEventReceiver(rtsp.VcaUrl, streamProcessor);

            if (_activeReceivers.TryAdd(camera.Name, receiver))
            {
                // 以非同步方式啟動，不阻塞呼叫者
                _ = receiver.StartReceivingAsync();
            }
        }

        // 當一個頻道關閉時，由外部呼叫此方法
        public void StopVcaForCamera(CameraInfo camera)
        {
            if (camera == null) return;
            if (_activeReceivers.TryRemove(camera.Name, out var receiver))
            {
                receiver.Dispose();
            }
           // _vcaResolutions.TryRemove(camera.Name, out _);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        protected virtual void Dispose(bool disposing)
        {
            if (!_isDisposed)
            {
                if (disposing)
                {
                    // 釋放 Logger
                    _eventLogger?.Dispose();

                    // 如果有其他需要釋放的 (如 _activeReceivers 內的資源) 也可以在此處理
                    foreach (var receiver in _activeReceivers.Values)
                    {
                        receiver.Dispose();
                    }
                    _activeReceivers.Clear();
                }
                _isDisposed = true;
            }
        }
    }
}