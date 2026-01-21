using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using WpfPlayer.Models;

namespace WpfPlayer.Data
{
    // (可選) 定義一個介面，方便未來切換到資料庫
    public interface ICameraRepository
    {
        List<GroupInfo> GetAllGroups();
        List<CameraInfo> GetAllCameras(); // 新增獲取所有攝影機的方法
        List<CameraInfo> GetCamerasByGroupId(string groupId);
    }

    public class JsonCameraRepository : ICameraRepository
    {
        private readonly string _groupsFilePath;
        private readonly string _camerasFilePath;
        private List<CameraInfo>? _allCamerasCache; // 內部快取

        public JsonCameraRepository(string groupsFilePath = "Groups.json", string camerasFilePath = "Cameras.json")
        {
            _groupsFilePath = groupsFilePath;
            _camerasFilePath = camerasFilePath;
        }

        public List<GroupInfo> GetAllGroups()
        {
            try
            {
                if (!File.Exists(_groupsFilePath)) return new List<GroupInfo>();
                string json = File.ReadAllText(_groupsFilePath);
                return JsonSerializer.Deserialize<List<GroupInfo>>(json) ?? new List<GroupInfo>();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error reading groups file: {ex.Message}");
                return new List<GroupInfo>();
            }
        }

        // 讀取並快取所有攝影機
        public List<CameraInfo> GetAllCameras()
        {
            if (_allCamerasCache == null) // 只在第一次呼叫時讀取檔案
            {
                try
                {
                    if (!File.Exists(_camerasFilePath)) return new List<CameraInfo>();
                    string json = File.ReadAllText(_camerasFilePath);
                    _allCamerasCache = JsonSerializer.Deserialize<List<CameraInfo>>(json) ?? new List<CameraInfo>();

                    // 【重要】在這裡填充 RTSP URL (如果 JSON 中為空)
                    // 這只是示例，你需要根據你的 URL 規則修改
                    foreach (var cam in _allCamerasCache)
                    {
                        if (string.IsNullOrEmpty(cam.MainStream))
                            cam.MainStream = $"rtsp://service:!QAZ2wsx@{cam.IpAddress}/h264";
                        if (string.IsNullOrEmpty(cam.VcaUrl))
                            cam.VcaUrl = $"rtsp://service:!QAZ2wsx@{cam.IpAddress}/metadata"; // 假設 VCA URL 格式
                        // 同理填充 SubStream
                    }

                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Error reading cameras file: {ex.Message}");
                    _allCamerasCache = new List<CameraInfo>();
                }
            }
            return _allCamerasCache;
        }

        public List<CameraInfo> GetCamerasByGroupId(string groupId)
        {
            // 從快取中篩選
            return GetAllCameras().Where(cam => cam.Group == groupId).ToList();
        }
    }
}
