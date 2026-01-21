using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Input;
// [Removal] using PlayerWrapper; -> The classes are in global namespace or referenced directly.

namespace WpfPlayer.ViewModels
{
    public class PlaybackViewModel : ViewModelBase, IDisposable
    {
        // 直接使用類別名稱，假設它在全域命名空間
        private ManagedPlaybackPlayer? _player;
        private string _rtspUrl = "rtsp://service:!QAZ2wsx@192.168.168.58/rtsp_tunnel?inst=2&rec=1&line=3&seek=822148500";
        private double _speed = 1.0;
        private bool _isPlaying = false;
        private string _statusMessage = "Ready";

        // UI 綁定屬性
        public string RtspUrl 
        { 
            get => _rtspUrl; 
            set { _rtspUrl = value; OnPropertyChanged(); } 
        }

        public double Speed 
        { 
            get => _speed; 
            set 
            { 
                if (_speed != value)
                {
                    _speed = value; 
                    OnPropertyChanged();
                    Debug.WriteLine($"[PlaybackViewModel] Speed changed to {value}. IsPlaying={IsPlaying}");
                    
                    // 【關鍵修正】Bosch 需要重新連線 (帶有新 URL 參數) 才能改變 Server 端送出的速度。
                    // Client-side 的 SetSpeed 只能做「慢動作」，無法做「快轉」(因為資料來不及)。
                    // 所以這裡直接重新觸發 Play。
                    if (IsPlaying)
                    {
                        StatusMessage = $"Switching speed to {value}x ...";
                        ExecutePlay(null);
                    }
                }
            } 
        }

        public bool IsPlaying 
        { 
            get => _isPlaying; 
            set { _isPlaying = value; OnPropertyChanged(); } 
        }

        public string StatusMessage 
        { 
            get => _statusMessage; 
            set { _statusMessage = value; OnPropertyChanged(); } 
        }

        // 命令
        public ICommand PlayCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand SetSpeedCommand { get; }

        public PlaybackViewModel()
        {
            PlayCommand = new RelayCommand(ExecutePlay, CanExecutePlay);
            StopCommand = new RelayCommand(ExecuteStop, CanExecuteStop);
            SetSpeedCommand = new RelayCommand(ExecuteSetSpeed);
        }

        private bool CanExecutePlay(object? parameter) => !_isPlaying;
        private bool CanExecuteStop(object? parameter) => _isPlaying;

        private async void ExecutePlay(object? parameter)
        {
            try
            {
                // 移除舊的連線
                if (_player != null)
                {
                    _player.Close();
                    _player.Dispose();
                    _player = null;
                }

                _player = new ManagedPlaybackPlayer();

                StatusMessage = "Connecting...";
                
                string finalUrl = _rtspUrl;
                // 自動附加 speed 參數 (如果原本沒有的話，或者覆蓋它)
                // 為了簡單，我們假設原本 URL 沒有 speed，或者我們append它
                // Bosch 允許重複參數嗎？通常後面覆蓋前面。
                // 為了保險，我們可以用簡易字串操作來附加
                if (finalUrl.Contains("?"))
                {
                   // 嘗試同時加入 speed 與 scale 參數
                   // speed=-100 (百分比), scale=-1.0 (浮點數倍率)
                   // 必須加入 speed 參數，否則 Bosch 攝影機會變成正向播放
                   // speed=-100 代表 1x 逆播 (理論值)，但可能會造成跳躍
                   // 保持原狀先恢復逆播功能
                   if (_speed < 0) 
                       finalUrl += $"&speed={_speed * 100}&scale={_speed:0.0}"; 
                   else
                       finalUrl += $"&speed={_speed * 100}";
                }
                else
                {
                   if (_speed < 0) 
                       finalUrl += $"?speed={_speed * 100}&scale={_speed:0.0}";
                   else
                       finalUrl += $"?speed={_speed * 100}";
                }

                // 傳入 PlaybackPlayer 的 speed 參數用於內部 clock sync
                bool result = await Task.Run(() => _player.Play(finalUrl, _speed));
                
                if (result)
                {
                    IsPlaying = true;
                    StatusMessage = $"Playing at {_speed}x";
                    
                    CommandManager.InvalidateRequerySuggested();
                }
                else
                {
                    StatusMessage = "Failed to connect.";
                    ExecuteStop(null);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error: {ex.Message}";
            }
        }

        private void ExecuteStop(object? parameter)
        {
            if (_player != null)
            {
                _player.Close();
                _player.Dispose();
                _player = null;
            }
            IsPlaying = false;
            StatusMessage = "Stopped";
            CommandManager.InvalidateRequerySuggested();
        }

        private void ExecuteSetSpeed(object? parameter)
        {
            if (double.TryParse(parameter?.ToString(), out double newSpeed))
            {
                Speed = newSpeed;
            }
        }

        public IntPtr GetSharedSurface()
        {
            return _player != null ? _player.GetSharedSurface() : IntPtr.Zero;
        }

        public (int Width, int Height) GetVideoResolution()
        {
            return _player != null ? 
                (_player.GetVideoResolution().Item1, _player.GetVideoResolution().Item2) 
                : (0, 0);
        }

        public void Dispose()
        {
            ExecuteStop(null);
        }
    }
}
