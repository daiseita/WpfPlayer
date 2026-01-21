// CellViewModel.cs
using System.Diagnostics;
using System.Windows.Input;
using WpfPlayer.Models;
using WpfPlayer.Vca;

namespace WpfPlayer.ViewModels
{
    public class CellViewModel : ViewModelBase, IDisposable
    {
        private readonly VideoMatrixManager _manager; // 持有對管理者的引用

        private CameraInfo? _currentCamera;
        /// <summary>
        /// 目前在這個格子中顯示的攝影機 (如果是 null，則為空格)
        /// </summary>
        public CameraInfo? CurrentCamera
        {
            get => _currentCamera;
            set {
                _currentCamera = value; OnPropertyChanged();
                // 【新增】當攝影機改變時，必須通知 UI 更新 CanPtz 屬性
                OnPropertyChanged(nameof(CanPtz));
                // 【新增】並通知命令重新評估其 CanExecute 狀態               
                ((RelayCommand)PtzControlCommand).RaiseCanExecuteChanged();
            }
        }
      

        private bool _isPlaying;
        /// <summary>
        /// 指示此格子當前是否正在播放影像
        /// </summary>
        public bool IsPlaying
        {
            get => _isPlaying;
            set { _isPlaying = value; OnPropertyChanged(); }
        }

        private bool _isSelected;
        /// <summary>
        /// 指示此格子當前是否被使用者選中
        /// </summary>
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }

        // --- 【新增】PTZ 相關屬性 ---
        private bool _isPtzMode;
        /// <summary>
        /// 指示此格子是否正處於 PTZ 控制模式
        /// </summary>
        public bool IsPtzMode
        {
            get => _isPtzMode;
            set {
                _isPtzMode = value; OnPropertyChanged();
            }
        }

        /// <summary>
        /// 唯讀屬性，指示當前的攝影機是否支援 PTZ
        /// </summary>
        public bool CanPtz => CurrentCamera?.Type == CameraType.PTZ;

        /// <summary>
        /// 管理此格子的 VCA 狀態和繪圖指令
        /// </summary>
        public VcaStateManager VcaState { get; }

        /// <summary>
        /// 用於 UI 綁定，當使用者點擊此格子時觸發
        /// </summary>
        public ICommand SelectCommand { get; }

        /// <summary>
        /// 用於 UI 綁定，當使用者點擊關閉按鈕時觸發
        /// </summary>
        public ICommand CloseCommand { get; }
        /// <summary>
        /// 全螢幕切換
        /// </summary>
        public ICommand DoubleClickCommand { get; }
        
        public ICommand PtzControlCommand { get; }  // 執行 PTZ 動作 (移動, 縮放, 停止) 的命令

        public CellViewModel(VideoMatrixManager manager)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
            VcaState = new VcaStateManager(); // 建立 VCA 狀態管理器

            // 初始化命令
            SelectCommand = new RelayCommand(_ => _manager.SelectCell(this));
            // CloseCommand 的 CanExecute 綁定到 IsPlaying 屬性，只有在播放時才能關閉
            CloseCommand = new RelayCommand(_ => _manager.CloseCell(this), _ => IsPlaying);

            // 在 CellViewModel 的建構函式中初始化
            DoubleClickCommand = new RelayCommand(_ => _manager.ToggleFullScreen(this));
          
            PtzControlCommand = new RelayCommand(
                ExecutePtzControl, // 執行邏輯：交給一個專門的方法
                _ => CanPtz && IsPlaying // 啟用條件：同上
            );
        }

        // 【新增】PTZ 命令的執行方法
        private void ExecutePtzControl(object? parameter)
        {
            string? command = parameter as string;
            if (string.IsNullOrEmpty(command) || CurrentCamera == null) return;

            // TODO: 在這裡加入未來發送 CGI/API 命令的邏輯
            // 參數 parameter 將是 "PanLeft", "TiltUp", "ZoomIn", "Stop" 或更複雜的 (Direction, Speed) 物件

            Debug.WriteLine($"[PTZ Command] Camera: {CurrentCamera.Name}, Command: {command}");
        }

        #region IDisposable Implementation
        private bool _isDisposed;

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (_isDisposed) return;
            if (disposing)
            {
                // 釋放託管資源 (VcaStateManager 裡的 Timer)
                VcaState?.Dispose();
            }
            _isDisposed = true;
        }
        #endregion
    }
}
