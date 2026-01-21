using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WpfPlayer.Vca;
using WpfPlayer.ViewModels;

namespace WpfPlayer
{
    public partial class VideoHost : UserControl, IDisposable
    {
        private readonly ManagedPlayer player;
        private readonly D3DImage renderSurface;
        private StreamReceiver? _currentReceiver; // 【新增】
        private PlaybackSource? _currentActiveSource; // 【新增】用來追蹤目前正在播放的來源

        // PTZ 相關狀態
        private bool _isPtzMouseDown = false; // 旗標：滑鼠左鍵是否正為 PTZ 而按下
        private string _lastPtzDirection = "Stop"; // 上一個 PTZ 方向
        public VideoHost()
        {
            InitializeComponent();
            renderSurface = new D3DImage();
            DisplayImage.Source = renderSurface;
            player = new ManagedPlayer();
            this.DataContextChanged += OnDataContextChanged;

            // 【新增】我們需要監聽 UserControl 上的雙擊事件
            this.MouseDoubleClick += VideoHost_MouseDoubleClick;

            // 掛載 Loaded 和 Unloaded 事件
            this.Loaded += VideoHost_Loaded;
            this.Unloaded += VideoHost_Unloaded;

            // 【新增】訂閱可見度變更事件，這是復活連線的關鍵
            this.IsVisibleChanged += VideoHost_IsVisibleChanged;
        }
        public static readonly DependencyProperty IsControlBarVisibleProperty =
        DependencyProperty.Register(
            "IsControlBarVisible",                  // 屬性名稱
            typeof(bool),                           // 屬性類型
            typeof(VideoHost),                      // 擁有此屬性的類別
            new PropertyMetadata(true));            // 預設值為 true (顯示)

        public bool IsControlBarVisible
        {
            get { return (bool)GetValue(IsControlBarVisibleProperty); }
            set { SetValue(IsControlBarVisibleProperty, value); }
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is CellViewModel oldVm)
            {
                oldVm.PropertyChanged -= OnViewModelPropertyChanged;
                if (oldVm.VcaState != null)
                    oldVm.VcaState.VcaFrameReady -= OnVcaFrameReady;                
            }
            if (e.NewValue is CellViewModel newVm)
            {
                newVm.PropertyChanged += OnViewModelPropertyChanged;
                if (newVm.VcaState != null)
                    newVm.VcaState.VcaFrameReady += OnVcaFrameReady;                
                if(newVm.CurrentCamera?.MainPlaybackSource is RtspPlaybackSource && newVm.IsPlaying ==true )
                    //全螢幕放大-重新啟動播放RTSP流程
                    UpdatePlaybackState(newVm);
            }
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CellViewModel.IsPlaying))
            {
                if (DataContext is CellViewModel vm)
                {
                    Dispatcher.InvokeAsync(() => UpdatePlaybackState(vm));
                }
                // 【新增】當 PTZ 模式改變時，重設滑鼠
                else if (e.PropertyName == nameof(CellViewModel.IsPtzMode))
                {
                    ResetMouseState();
                }
            }
        }

        private async void UpdatePlaybackState(CellViewModel vm)
        {
            var sourceToPlay = vm.CurrentCamera?.SubPlaybackSource ?? vm.CurrentCamera?.MainPlaybackSource;
            if (vm.IsPlaying && sourceToPlay != null)
            {
                // --- 【BUG 修正 v2】 ---
                // 我們不能使用 '==' (參考相等)，因為 Get 屬性可能會回傳新物件。
                // 我們必須手動檢查「值的相等性」。

                //bool isAlreadyPlayingThis = false;

                // 檢查 _currentActiveSource 是否為 null
                //if (_currentActiveSource != null)
                //{
                //    // 檢查是否為 Socket 來源
                //    // 使用模式匹配 "is [Type] [variableName]" 來同時檢查類型並宣告新變數
                //    if (sourceToPlay is SocketPlaybackSource newSocket && _currentActiveSource is SocketPlaybackSource oldSocket)
                //    {
                //        // 比較 Socket 來源的值
                //        isAlreadyPlayingThis = (newSocket.IpAddress == oldSocket.IpAddress && newSocket.Port == oldSocket.Port);
                //    }
                //    // 檢查是否為 RTSP 來源
                //    else if (sourceToPlay is RtspPlaybackSource newRtsp && _currentActiveSource is RtspPlaybackSource oldRtsp)
                //    {
                //        // 比較 RTSP 來源的值
                //        isAlreadyPlayingThis = (newRtsp.VideoUrl == oldRtsp.VideoUrl);
                //    }
                //    // (未來如果還有其他來源類型，可以在這裡擴充)
                //}

                // 如果 isAlreadyPlayingThis 為 true，表示我們正在播放同一個來源
                //if (isAlreadyPlayingThis)
                //{
                //    Debug.WriteLine($"[VideoHost] UpdatePlaybackState: Already playing {sourceToPlay}. Ignoring redundant call.");
                //    return; // 已經在播了，忽略這次呼叫
                //}
                await PlayAsync(sourceToPlay);
            }
            else
            {
                // 【修改】確保呼叫非同步的 CloseAsync
                await CloseAsync();
            }
        }

        private async Task PlayAsync(PlaybackSource source)
        {

            _currentActiveSource = source;

            // 【修改】關閉任何可能存在的舊接收器
            _currentReceiver?.Dispose();
            _currentReceiver = null;

            bool success = false;
            if (source is RtspPlaybackSource rtsp)
            {
                success = await Task.Run(() => player.Play(rtsp.VideoUrl));
            }
            else if (source is SocketPlaybackSource socket)
            {
                // 1. 呼叫 C++ 準備解碼器
                success = await Task.Run(() => player.PlaySocket(socket.Width, socket.Height, socket.Fps));

                if (success)
                {
                    // 2. 建立並啟動 C# 監聽器
                    _currentReceiver = new StreamReceiver(socket.IpAddress, socket.Port);

                    // 3. 訂閱事件，將收到的資料餵給 C++
                    _currentReceiver.OnDataReceived += (data) =>
                    {
                        // 呼叫我們在步驟 1 新增的 C++/CLI 函式
                        player.FeedData(data);
                    };

                    _currentReceiver.Start();
                }
            }

            if (success)
            {
                var (videoWidth, videoHeight) = player.GetVideoResolution();
                if (DataContext is CellViewModel vm && vm.VcaState != null)
                {
                    vm.VcaState.SetVideoResolution(videoWidth, videoHeight);
                }

                renderSurface.Lock();
                try
                {
                    IntPtr backBuffer = player.GetSharedSurface();
                    if (backBuffer != IntPtr.Zero)
                    {
                        renderSurface.SetBackBuffer(D3DResourceType.IDirect3DSurface9, backBuffer);
                        Placeholder.Visibility = Visibility.Collapsed;

                    }
                }
                finally { renderSurface.Unlock(); }

                
            }
            else {
                // --- 【v12 修正】 ---
                // 如果 C++ player.Play() 或 C# StreamReceiver 建立失敗
                // 我們必須清除狀態，否則 _currentActiveSource 會卡在一個
                //「意圖播放但失敗」的狀態，導致下次無法播放。
                _currentActiveSource = null;
                // --- 【v12 修正完畢】 ---
            }
        }
        // 【新增】公開方法，用於從外部接收 VCA 繪圖指令
        public void DrawVcaFrame(VcaFrameWrapper frame)
        {
            // 直接將指令傳遞給 C++/CLI 橋樑
            player.FeedVcaFrame(frame);
        }
        private void Close()
        {
            // 【v12 修正】 立即清除狀態
            _currentActiveSource = null;
            // 【v4 修正：新增】
            // 在 C++ 核心關閉並銷毀表面之前，
            // 必須先解除 D3DImage 對該表面的綁定。
            renderSurface.Lock();
            try
            {
                // 設為 IntPtr.Zero 會清除背景緩衝區，並將 PixelWidth/Height 設回 0
                renderSurface.SetBackBuffer(D3DResourceType.IDirect3DSurface9, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                // 關閉時若發生錯誤，僅記錄，不應讓程式崩潰
                Debug.WriteLine($"[VideoHost] Error clearing back buffer in Close(): {ex.Message}");
            }
            finally
            {
                renderSurface.Unlock();
            }
            player.Close();
            Placeholder.Visibility = Visibility.Visible;            
            Debug.WriteLine("[VideoHost] Closed.");
        }
        // 【新增】一個可等待的 (awaitable) 關閉方法
        public async Task CloseAsync()
        {
            // 【新增】停止並釋放 StreamReceiver
            _currentReceiver?.Dispose();
            _currentReceiver = null;
            _currentActiveSource = null; // 【新增】清除狀態

            // 檢查 DataContext，但即使它為 null，我們也應嘗試關閉 (如果 player 仍在運行)
            if (DataContext is not CellViewModel vm)
            {
                Debug.WriteLine("[VideoHost] CloseAsync called without ViewModel, forcing close...");
            }
            else
            {
                Debug.WriteLine($"[VideoHost] CloseAsync started for {vm.CurrentCamera?.Name}...");
            }

            Debug.WriteLine("[VideoHost] CloseAsync started...");

            // 1. (在 UI 執行緒) 解除 D3DImage 綁定
    renderSurface.Lock();
    try
    {
        renderSurface.SetBackBuffer(D3DResourceType.IDirect3DSurface9, IntPtr.Zero);
    }
    catch (Exception ex)
    {
        Debug.WriteLine($"[VideoHost] Error clearing back buffer in CloseAsync(): {ex.Message}");
    }
    finally
    {
        renderSurface.Unlock();
    }
            
            // 2. 在背景執行緒上執行耗時的 C++ Close() (包含 join)
            await Task.Run(() => player.Close());

            // 3. 回到 UI 執行緒更新 UI
            Placeholder.Visibility = Visibility.Visible;

            //// 4. 更新 ViewModel 狀態
            //vm.IsPlaying = false;
            //vm.IsPtzMode = false;
            //vm.CurrentCamera = null;

            Debug.WriteLine("[VideoHost] CloseAsync finished.");
        }

        private void OnVcaFrameReady(VcaFrameWrapper frame)
        {
            // VCA 繪圖指令需要在 UI 執行緒上發出，以避免與渲染迴圈衝突
            // 但我們的 FeedVcaFrame 內部是執行緒安全的，所以可以直接呼叫
            player.FeedVcaFrame(frame);
        }

        // 【v3 修正：新增】
        private void VideoHost_Loaded(object sender, RoutedEventArgs e)
        {
            // 當控制項被 (重新) 載入到視覺樹時
            // (例如：第一次顯示，或從 ItemsControl 移到全螢幕 Grid)
            // 我們就開始監聽 CompositionTarget.Rendering
            CompositionTarget.Rendering += OnRendering;
            Debug.WriteLine("[VideoHost] Loaded. Hooked CompositionTarget.Rendering.");            
        }

        // 【v3 修正：新增】
        private void VideoHost_Unloaded(object sender, RoutedEventArgs e)
        {
            // 當控制項從視覺樹中被移除時
            // (例如：切換全螢幕，或關閉程式)
            // 我們就停止監聽，以避免不必要的資源消耗
            CompositionTarget.Rendering -= OnRendering;
            Debug.WriteLine("[VideoHost] Unloaded. Unhooked CompositionTarget.Rendering.");
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            // 【v4 修正】
            // 我們需要檢查所有三個條件：
            // 1. ViewModel 認為我們在播放
            // 2. WPF/DWM 準備好接收 (IsFrontBufferAvailable)
            // 3. 我們已經成功設定了有效的背景緩衝區 (PixelWidth > 0)
            if ((DataContext as CellViewModel)?.IsPlaying == true &&
                renderSurface.IsFrontBufferAvailable &&
                renderSurface.PixelWidth > 0)
            {
                renderSurface.Lock();
                renderSurface.AddDirtyRect(new Int32Rect(0, 0, renderSurface.PixelWidth, renderSurface.PixelHeight));
                renderSurface.Unlock();
            }
        }
        private void VideoHost_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // 1. 只關心「變為可見」的情況 (NewValue == true)
            if ((bool)e.NewValue == true)
            {
                CheckAndRestartSocketReceiver();
            }
        }
        private void CheckAndRestartSocketReceiver()
        {
            if (DataContext is CellViewModel vm && vm.IsPlaying)
            {
                var source = vm.CurrentCamera?.SubPlaybackSource ?? vm.CurrentCamera?.MainPlaybackSource;
                // 2. 檢查條件：
                //    - 是 Socket 模式
                //    - 目前 Receiver 是空的 (代表連線已死，需要復活)
                if (source is SocketPlaybackSource && _currentReceiver == null)
                {
                    Debug.WriteLine("[VideoHost] IsVisibleChanged detected missing receiver. Resurrecting connection...");

                    // 【關鍵】強制重置狀態，讓 PlayAsync 認為這是一個新的請求
                    // 如果不設為 null，PlayAsync 內的檢查可能會誤以為「正在播放同一個來源」而直接 return
                    _currentActiveSource = null;

                    // 3.全螢幕放大-重新啟動播放socket流程
                    UpdatePlaybackState(vm);
                }
            }
        }
        public void Dispose()
        {
            _currentReceiver?.Dispose(); // 【新增】
            Close();
            player.Dispose();
            (DataContext as CellViewModel)?.Dispose();
        }
        #region PTZ 與滑鼠事件處理 (全新/重構)
        // 1. 雙擊 (全螢幕) - 保持不變
        private void VideoHost_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 獲取 DataContext (也就是 CellViewModel)
            if (DataContext is CellViewModel vm && vm.DoubleClickCommand.CanExecute(null))
            {
                _currentReceiver?.Dispose();
                _currentReceiver = null;
                // 【建議新增】明確標記為「未在播放」，避免狀態不一致
                _currentActiveSource = null;

                // 執行 ViewModel 中的 DoubleClickCommand
                vm.DoubleClickCommand.Execute(null);
                // 標記事件已處理，防止可能的冒泡行為
                e.Handled = true;
            }
        }
        // 2. 滾輪 (Zoom) - 新增
        private void VideoHost_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            // 1. 獲取 ViewModel
            if (DataContext is not CellViewModel vm) return;

            // 2. 檢查是否處於 PTZ 模式，以及命令是否可執行
            if (vm.IsPtzMode && vm.PtzControlCommand.CanExecute(null))
            {
                // 3. 根據滾輪滾動方向 (Delta)，決定命令
                if (e.Delta > 0)
                {
                    // 向上滾動 (Delta 為正) = Zoom In
                    vm.PtzControlCommand.Execute("ZoomIn");
                }
                else if (e.Delta < 0)
                {
                    // 向下滾動 (Delta 為負) = Zoom Out
                    vm.PtzControlCommand.Execute("ZoomOut");
                }

                // 4. 【關鍵】將事件標記為已處理
                // 這能防止滾輪事件繼續「冒泡」到上層的 TreeView 或 ListBox，
                // 避免在縮放影像的同時，意外地滾動了攝影機列表。
                e.Handled = true;
            }

            // 如果不在 PTZ 模式 (vm.IsPtzMode == false)，
            // 我們【不】標記 e.Handled，
            // 這樣滾輪就可以正常地滾動父層的捲軸 (例如攝影機列表)。
        }

        // 3. 滑鼠移動 (Zoning 核心)
        private void VideoHost_MouseMove(object sender, MouseEventArgs e)
        {
            if (DataContext is not CellViewModel { IsPtzMode: true } vm)
            {
                this.Cursor = Cursors.Arrow;
                return;
            }

            var (direction, speedPercent) = GetPtzZone(e.GetPosition(this));
            this.Cursor = GetCursorForDirection(direction);

            // 【關鍵】現在我們檢查 _isPtzMouseDown 旗標
            if (_isPtzMouseDown && vm.PtzControlCommand.CanExecute(null))
            {
                if (direction != _lastPtzDirection)
                {
                    vm.PtzControlCommand.Execute(direction);
                    _lastPtzDirection = direction;
                }
            }
        }

        // 4. 滑鼠左鍵按下 (選取 或 PTZ啟動)
        private void VideoHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2) return;
            if (DataContext is not CellViewModel vm) return;

            if (vm.IsPtzMode)
            {
                if (vm.PtzControlCommand.CanExecute(null))
                {
                    _isPtzMouseDown = true; // 只設定旗標
                                            // 【移除】this.CaptureMouse(); 

                    var (direction, speedPercent) = GetPtzZone(e.GetPosition(this));
                    _lastPtzDirection = direction;
                    vm.PtzControlCommand.Execute(direction);
                    e.Handled = true;
                }
            }
            else
            {
                if (vm.SelectCommand.CanExecute(null))
                {
                    vm.SelectCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }

        // 5. 滑鼠左鍵放開 (停止 PTZ)
        private void VideoHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isPtzMouseDown) // 如果是在 PTZ 模式下彈起
            {
                _isPtzMouseDown = false;
                // 【移除】this.ReleaseMouseCapture();

                if (DataContext is CellViewModel vm && vm.PtzControlCommand.CanExecute(null))
                {
                    vm.PtzControlCommand.Execute("Stop");
                    _lastPtzDirection = "Stop";
                }
                e.Handled = true;
            }
        }

        // 6. 滑鼠移出 (重設游標並停止 PTZ)
        private void VideoHost_MouseLeave(object sender, MouseEventArgs e)
        {
            this.Cursor = Cursors.Arrow;
            if (_isPtzMouseDown) // 如果是在拖曳中移出
            {
                _isPtzMouseDown = false;
                // 【移除】this.ReleaseMouseCapture();
                if (DataContext is CellViewModel vm && vm.PtzControlCommand.CanExecute(null))
                {
                    vm.PtzControlCommand.Execute("Stop");
                    _lastPtzDirection = "Stop";
                }
            }
        }

        // 7. 輔助方法
        private void ResetMouseState()
        {
            _isPtzMouseDown = false;
            _lastPtzDirection = "Stop";
            this.Cursor = Cursors.Arrow;
            if (this.IsMouseCaptured)
            {
                this.ReleaseMouseCapture();
            }
        }

        // 8. 區域判斷輔助方法 (Zoning Logic)
        private (string Direction, double SpeedPercent) GetPtzZone(Point position)
        {
            double w = this.ActualWidth;
            double h = this.ActualHeight;
            if (w == 0 || h == 0) return ("Stop", 0);

            // 將影像分為 3x3 區域
            double xThird = w / 3.0;
            double yThird = h / 3.0;

            int col = position.X < xThird ? 0 : (position.X > xThird * 2 ? 2 : 1);
            int row = position.Y < yThird ? 0 : (position.Y > yThird * 2 ? 2 : 1);

            // 計算到中心點的距離
            double cX = w / 2.0;
            double cY = h / 2.0;
            double dist = Math.Sqrt(Math.Pow(position.X - cX, 2) + Math.Pow(position.Y - cY, 2));
            double maxDist = Math.Sqrt(Math.Pow(cX, 2) + Math.Pow(cY, 2));
            double speedPercent = Math.Min(dist / maxDist, 1.0) * 100.0;

            // 中心區域 = 停止
            if (row == 1 && col == 1) return ("Stop", 0);

            // 8 方向
            if (row == 0 && col == 0) return ("TiltUpLeft", speedPercent);
            if (row == 0 && col == 1) return ("TiltUp", speedPercent);
            if (row == 0 && col == 2) return ("TiltUpRight", speedPercent);
            if (row == 1 && col == 0) return ("PanLeft", speedPercent);
            if (row == 1 && col == 2) return ("PanRight", speedPercent);
            if (row == 2 && col == 0) return ("TiltDownLeft", speedPercent);
            if (row == 2 && col == 1) return ("TiltDown", speedPercent);
            if (row == 2 && col == 2) return ("TiltDownRight", speedPercent);

            return ("Stop", 0);
        }

        // 9. 游標變更輔助方法
        private Cursor GetCursorForDirection(string direction)
        {            
            switch (direction)
            {
                // --- 使用標準的雙向游標 ---
                case "TiltUp":
                case "TiltDown":
                    return Cursors.SizeNS; // 南北 (上下) 移動

                case "PanLeft":
                case "PanRight":
                    return Cursors.SizeWE; // 東西 (左右) 移動
                                           // ---

                case "TiltUpLeft":
                    return Cursors.SizeNWSE; // 左上 (西北)

                case "TiltUpRight":
                    return Cursors.SizeNESW; // 右上 (東北)

                case "TiltDownLeft":
                    return Cursors.SizeNESW; // 左下 (西南)

                case "TiltDownRight":
                    return Cursors.SizeNWSE; // 右下 (東南)

                case "Stop":
                    return Cursors.SizeAll; // 中心 (全方位移動)

                default:
                    return Cursors.Arrow; // 預設
            }
        }

        #endregion
    }
}