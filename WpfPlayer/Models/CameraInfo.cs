// CameraInfo.cs
using System;
using System.Text.Json.Serialization;

namespace WpfPlayer.Models
{
    // 【新增】定義播放模式的列舉
    public enum PlaybackMode
    {
        RTSP,
        Socket
    }
    // 定義攝影機類型的列舉
    public enum CameraType
    {
        Fixed, // 槍機
        PTZ,   // 全功能攝影機 (Pan-Tilt-Zoom)
        Thermal // 熱感攝影機
    }

    public class CameraInfo
    {
        public string Id { get; set; } = Guid.NewGuid().ToString(); // 與 JSON 的 string 匹配
        public string Name { get; set; } = string.Empty;
        public string IpAddress { get; set; } = string.Empty;
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public CameraType Type { get; set; }

        // 【新增】播放模式欄位
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public PlaybackMode Mode { get; set; } = PlaybackMode.RTSP; // 預設為 RTSP

        // --- RTSP 參數 ---
        public string? MainStream { get; set; }
        public string? SubStream { get; set; }
        public string? VcaUrl { get; set; }

        // --- 【新增】Socket 參數 ---
        public string? SocketIpAddress { get; set; } // Socket 來源 IP
        public int? SocketPort { get; set; }
        public int? SocketWidth { get; set; }
        public int? SocketHeight { get; set; }
        public int? SocketFps { get; set; }

        public string Group { get; set; } = string.Empty; // Group ID

        // --- 以下為程式內部使用的屬性，從 JSON 屬性衍生 ---

        [JsonIgnore]
        public PlaybackSource? MainPlaybackSource => CreatePlaybackSource(true);

        [JsonIgnore]
        public PlaybackSource? SubPlaybackSource => CreatePlaybackSource(false);

        // 【修改】根據 Mode 決定建立何種 PlaybackSource
        private PlaybackSource? CreatePlaybackSource(bool useMainStream)
        {
            switch (Mode)
            {
                case PlaybackMode.RTSP:
                    string? videoUrl = useMainStream ? MainStream : SubStream;
                    if (string.IsNullOrEmpty(videoUrl))
                    {
                        // (優化) 如果子碼流為空，自動回退到主碼流
                        videoUrl = useMainStream ? SubStream : MainStream;
                    }

                    if (string.IsNullOrEmpty(videoUrl)) return null;

                    // 只有主碼流才帶 VCA
                    string? vcaUrl = (useMainStream || SubStream == null) ? VcaUrl : null;
                    return new RtspPlaybackSource(videoUrl, vcaUrl);

                case PlaybackMode.Socket:
                    // Socket 模式通常只有一種來源 (主碼流)，且不帶 VCA
                    if (!useMainStream) return null; // Socket 不支援子碼流

                    if (SocketPort.HasValue && SocketWidth.HasValue && SocketHeight.HasValue)
                    {
                        return new SocketPlaybackSource(
                            SocketIpAddress ?? "127.0.0.1", // 預設 127.0.0.1
                            SocketPort.Value,
                            SocketWidth.Value,
                            SocketHeight.Value,
                            SocketFps ?? 30 // 預設 30 fps
                        );
                    }
                    return null;

                default:
                    return null;
            }
        }

        public override string ToString() => Name;
    }
}