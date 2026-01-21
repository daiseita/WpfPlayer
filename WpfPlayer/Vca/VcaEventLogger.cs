using System;
using System.Collections.Concurrent; // 1. 引入 Concurrent 命名空間
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Diagnostics;

namespace WpfPlayer.Vca
{
    public class VcaEventLogger : IDisposable
    {
        private readonly VcdEventHub _eventHub;
        private readonly string _baseLogDir;
        private bool _isDisposed;

        // 定義子資料夾名稱
        private const string FolderUpdated = "ProcessObjectUpdated";
        private const string FolderRemoved = "ProcessObjectRemoved";

        // --- 【新增】過濾器相關成員 ---
        // Key: "{EventType}_{Camera}_{ID}", Value: LastLogTime
        private readonly ConcurrentDictionary<string, DateTime> _throttleCache = new();

        // 設定過濾閾值：例如 3000ms (半秒內重複的 ID 不記錄)
        private readonly TimeSpan _throttleInterval = TimeSpan.FromMilliseconds(10000);

        public VcaEventLogger(VcdEventHub eventHub)
        {
            _eventHub = eventHub;
            _baseLogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vcalog");
            EnsureDirectories();

            //_eventHub.ObjectUpdated += OnObjectUpdated;
            //_eventHub.ObjectRemoved += OnObjectRemoved;
        }

        // ... (EnsureDirectories 方法保持不變) ...

        // --- 事件處理 ---

        private void OnObjectUpdated(string cameraName, object data)
        {
            // 【新增】呼叫過濾判斷
            // 如果需要略過，直接 return
            if (ShouldSkipEvent(FolderUpdated, cameraName, data))
            {
                return;
            }

            _ = SaveLogAsync(FolderUpdated, cameraName, data);
        }

        private void OnObjectRemoved(string cameraName, uint objectId)
        {
            // 【優化】當物件移除時，順便從過濾快取中清除，釋放記憶體
            RemoveFromThrottleCache(FolderUpdated, cameraName, objectId);

            _ = SaveLogAsync(FolderRemoved, cameraName, objectId);
        }

        // --- 【新增】過濾器核心邏輯 ---

        /// <summary>
        /// 判斷是否應該略過此事件 (Throttle)
        /// </summary>
        private bool ShouldSkipEvent(string eventType, string cameraName, object data)
        {
            // 1. 嘗試取得 ID
            var id = GetIdProperty(data);
            if (id == null) return false; // 如果找不到 ID，預設不應略過 (或視需求決定)

            // 2. 組合唯一 Key: "EventType_Camera_ID"
            string cacheKey = $"{eventType}_{cameraName}_{id}";

            // 3. 檢查時間
            var now = DateTime.Now;
            if (_throttleCache.TryGetValue(cacheKey, out var lastTime))
            {
                // 如果距離上次記錄的時間還不到閾值，則略過 (Skip)
                if (now - lastTime < _throttleInterval)
                {
                    return true;
                }
            }

            // 4. 更新時間 (表示這次我們會記錄)
            _throttleCache[cacheKey] = now;
            return false;
        }

        /// <summary>
        /// 從快取中移除 (用於物件消失時)
        /// </summary>
        private void RemoveFromThrottleCache(string eventType, string cameraName, object id)
        {
            string cacheKey = $"{eventType}_{cameraName}_{id}";
            _throttleCache.TryRemove(cacheKey, out _);
        }

        /// <summary>
        /// 使用反射取得物件的 "Id" 屬性值
        /// </summary>
        private object? GetIdProperty(object data)
        {
            if (data == null) return null;

            // 如果是基礎型別 (如 int, uint)，直接回傳
            if (data.GetType().IsPrimitive) return data;

            // 嘗試尋找名為 "Id" 或 "ObjectId" 的屬性
            var prop = data.GetType().GetProperty("Id") ?? data.GetType().GetProperty("ObjectId");
            if (prop != null)
            {
                return prop.GetValue(data);
            }
            return null;
        }

        // ... (SaveLogAsync 方法保持不變) ...

        // ... (Dispose 方法保持不變) ...

        private void EnsureDirectories()
        {
            try
            {
                if (!Directory.Exists(_baseLogDir)) Directory.CreateDirectory(_baseLogDir);

                string pathUpdated = Path.Combine(_baseLogDir, FolderUpdated);
                if (!Directory.Exists(pathUpdated)) Directory.CreateDirectory(pathUpdated);

                string pathRemoved = Path.Combine(_baseLogDir, FolderRemoved);
                if (!Directory.Exists(pathRemoved)) Directory.CreateDirectory(pathRemoved);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VcaEventLogger] Error creating directories: {ex.Message}");
            }
        }
        public void Dispose()
        {
            if (!_isDisposed)
            {
                _eventHub.ObjectUpdated -= OnObjectUpdated;
                _eventHub.ObjectRemoved -= OnObjectRemoved;
                _isDisposed = true;
            }
        }
        private async Task SaveLogAsync(string eventFolder, string cameraName, object eventData)
        {
            try
            {
                // 產生檔名: yyyyMMddHHmmss_fff
                string timestamp = DateTime.Now.ToString("yyyyMMddHHmmss_fff");

                // 為了確保檔名合法，移除 cameraName 可能包含的非法字元
                string safeCamName = string.Join("_", cameraName.Split(Path.GetInvalidFileNameChars()));

                // 最終檔名格式
                string fileName = $"{timestamp}_{safeCamName}.json";

                string fullPath = Path.Combine(_baseLogDir, eventFolder, fileName);

                // 序列化設定
                var options = new JsonSerializerOptions { WriteIndented = true };

                // 包裝資料
                var logPayload = new
                {
                    Timestamp = DateTime.Now,
                    Camera = cameraName,
                    Event = eventFolder,
                    Data = eventData // 這裡如果是 uint，JsonSerializer 會正確處理為數字
                };

                // 寫入檔案 (非同步)
                using (FileStream fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(fs, logPayload, options);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[VcaEventLogger] Failed to save log: {ex.Message}");
            }
        }
    }
}