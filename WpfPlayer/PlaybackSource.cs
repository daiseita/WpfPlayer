// PlaybackSource.cs
namespace WpfPlayer
{
    /// <summary>
    /// 代表一個影像播放來源的抽象基底類別
    /// </summary>
    public abstract class PlaybackSource
    {
        // 未來可以加入通用屬性，例如攝影機名稱
        public string? Name { get; set; }
    }

    /// <summary>
    /// 代表一個 RTSP 來源
    /// </summary>
    public class RtspPlaybackSource : PlaybackSource
    {
        // [MODIFIED] Rename Url to VideoUrl for clarity
        public string VideoUrl { get; set; }

        // [NEW] Add a specific property for the VCA metadata stream URL
        public string? VcaUrl { get; set; }

        public RtspPlaybackSource(string videoUrl, string? vcaUrl = null)
        {
            VideoUrl = videoUrl;
            VcaUrl = vcaUrl;
        }
    }

    /// <summary>
    /// 代表一個 Socket 來源 (為未來做準備)
    /// </summary>
    public class SocketPlaybackSource : PlaybackSource
    {
        public string IpAddress { get; set; } // <-- 【修改】此屬性現在由建構函式設定
        public int Port { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int Fps { get; set; }

        // 【修改】更新建構函式以接受 IP 位址
        public SocketPlaybackSource(string ipAddress, int port, int width, int height, int fps = 30)
        {
            IpAddress = ipAddress;
            Port = port;
            Width = width;
            Height = height;
            Fps = fps;
        }
    }
}