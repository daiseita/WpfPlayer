// VideoMatrixManager.cs
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media; // For FindVisualChild
using WpfPlayer.Data; // 引入 Data 命名空間
using WpfPlayer.Models; // 引入 Models 命名空間
using WpfPlayer.Vca;
using System.Threading.Tasks;


namespace WpfPlayer.ViewModels // 建議放入 ViewModels 資料夾
{
    public class VideoMatrixManager : ViewModelBase, IDisposable // 建議實作 IDisposable
    {
        private const int MaxCells = 16;
        private readonly ICameraRepository _cameraRepository;
        private readonly VcaCoordinator _vcaCoordinator;
        private readonly IBookmarkRepository _bookmarkRepository; // 2. 【新增】 書籤倉儲 (使用介面)
        private bool _isDisposed; // 用於 Dispose 模式


        #region Public Properties (供 UI 綁定)

        public ObservableCollection<CellViewModel> Cells { get; } = new ObservableCollection<CellViewModel>();
        // 【修改】將 Groups 改為 RootGroups，儲存樹狀結構的根節點
        public ObservableCollection<GroupTreeNodeViewModel> RootGroups { get; } = new ObservableCollection<GroupTreeNodeViewModel>();
        public ObservableCollection<CameraInfo> FilteredCameras { get; } = new ObservableCollection<CameraInfo>();

        private int _rows;
        public int Rows { get => _rows; set { _rows = value; OnPropertyChanged(); } }

        private int _columns;
        public int Columns { get => _columns; set { _columns = value; OnPropertyChanged(); } }

        private CellViewModel? _selectedCell;
        public CellViewModel? SelectedCell { get => _selectedCell; set { _selectedCell = value; OnPropertyChanged(); } }

        // 【修改】將 SelectedGroup 改為 SelectedGroupNode，指向樹節點
        private GroupTreeNodeViewModel? _selectedGroupNode;
        public GroupTreeNodeViewModel? SelectedGroupNode
        {
            get => _selectedGroupNode;
            set
            {
                if (_selectedGroupNode != value)
                {
                    // 更新舊節點的選中狀態 (如果需要雙向綁定 IsSelected)
                    // if (_selectedGroupNode != null) _selectedGroupNode.IsSelected = false;

                    _selectedGroupNode = value;
                    OnPropertyChanged();

                    // 更新新節點的選中狀態 (如果需要雙向綁定 IsSelected)
                    // if (_selectedGroupNode != null) _selectedGroupNode.IsSelected = true;

                    // 重新載入對應的攝影機列表
                    LoadCamerasForSelectedGroupNode();
                }
            }
        }

        private CameraInfo? _selectedCamera;
        public CameraInfo? SelectedCamera
        {
            get => _selectedCamera;
            set
            {
                if (_selectedCamera != value)
                {
                    _selectedCamera = value;
                    OnPropertyChanged();
                    // 觸發 CanExecuteChanged，更新 Play 按鈕的啟用狀態
                    ((RelayCommand)PlayInNextAvailableCellCommand).RaiseCanExecuteChanged();
                }
            }
        }

        #endregion

        #region Commands (供 UI 綁定)

        public ICommand ChangeLayoutCommand { get; }
        public ICommand PlayInNextAvailableCellCommand { get; }
        public ICommand CloseAllCommand { get; }
        public ICommand SaveBookmarkCommand { get; } // 3. 【新增】
        public ICommand LoadBookmarkCommand { get; } // 3. 【新增】

        #endregion
        // --- 【新增】全域控制操作區可見性 ---
        private bool _areControlBarsGloballyVisible = true; // 預設顯示
        public bool AreControlBarsGloballyVisible
        {
            get => _areControlBarsGloballyVisible;
            set { _areControlBarsGloballyVisible = value; OnPropertyChanged(); }
        }

        public ICommand ToggleControlBarsCommand { get; }


        private CellViewModel? _fullScreenCell;
        public CellViewModel? FullScreenCell
        {
            get => _fullScreenCell;
            set { _fullScreenCell = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsFullScreen)); } // 同時通知 IsFullScreen 變化
        }
        // 一個輔助屬性，方便 XAML 綁定判斷是否處於全螢幕模式
        public bool IsFullScreen => FullScreenCell != null;

        public VideoMatrixManager()
        {
            _cameraRepository = new JsonCameraRepository(); // 建立 Repository 實例
            _vcaCoordinator = new VcaCoordinator(this); // 建立 VCA 協調器
            _bookmarkRepository = new BookmarkRepository(); // 4. 【新增】 建立實例

            // 初始化格子
            for (int i = 0; i < MaxCells; i++)
            {
                Cells.Add(new CellViewModel(this));
            }

            // 初始化命令
            ChangeLayoutCommand = new RelayCommand(ExecuteChangeLayout);
            PlayInNextAvailableCellCommand = new RelayCommand(ExecutePlayInNextAvailableCell, CanExecutePlay);
            CloseAllCommand = new RelayCommand(ExecuteCloseAll);
            ToggleControlBarsCommand = new RelayCommand(ExecuteToggleControlBars);
            SaveBookmarkCommand = new RelayCommand(ExecuteSaveBookmark); // 5. 【新增】 初始化命令
            LoadBookmarkCommand = new RelayCommand(ExecuteLoadBookmark); // 5. 【新增】 初始化命令

            // 載入資料
            BuildGroupTree();
            ExecuteChangeLayout("3x3"); // 設定預設佈局

            // 6. 【新增】(可選) 程式啟動時自動載入書籤
            // ExecuteLoadBookmark(null);
        }

        #region Command Implementations & Logic

        // 【修改】建立群組的樹狀結構
        private void BuildGroupTree()
        {
            RootGroups.Clear();
            var allGroups = _cameraRepository.GetAllGroups();
            var nodeLookup = new Dictionary<string, GroupTreeNodeViewModel>();

            // 第一次遍歷：為每個 GroupInfo 建立對應的 ViewModel 節點
            foreach (var groupInfo in allGroups)
            {
                var node = new GroupTreeNodeViewModel(groupInfo);
                nodeLookup[groupInfo.Id] = node;
            }

            // 第二次遍歷：建立父子關係
            foreach (var node in nodeLookup.Values)
            {
                if (!string.IsNullOrEmpty(node.GroupData.UpperId) && nodeLookup.TryGetValue(node.GroupData.UpperId, out var parentNode))
                {
                    // 如果找到了父節點，將自己加入父節點的 Children 集合
                    parentNode.Children.Add(node);
                }
                else
                {
                    // 如果沒有父節點，自己就是根節點
                    RootGroups.Add(node);
                }
            }

            // 預設選中第一個根節點
            SelectedGroupNode = RootGroups.FirstOrDefault();
        }

        // 【修改】根據選中的樹節點及其所有子節點載入攝影機
        private void LoadCamerasForSelectedGroupNode()
        {
            FilteredCameras.Clear();
            if (SelectedGroupNode != null)
            {
                try
                {
                    // 1. 取得選中節點及其所有後代節點的 ID
                    var groupIds = GetAllDescendantGroupIds(SelectedGroupNode);

                    // 2. 從 Repository 獲取【所有】攝影機 (利用快取)
                    var allCameras = _cameraRepository.GetAllCameras();

                    // 3. 篩選出屬於這些群組的攝影機
                    var camerasInGroup = allCameras.Where(cam => groupIds.Contains(cam.Group));

                    // 4. 依照名稱排序
                    var sortedCameras = camerasInGroup.OrderBy(cam => cam.Name).ToList();

                    // 5. 更新 UI 集合
                    foreach (var cam in sortedCameras) { FilteredCameras.Add(cam); }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[MatrixManager] Error loading cameras for group node {SelectedGroupNode.Name}: {ex.Message}");
                }
            }
            // 預設選中列表中的第一個攝影機
            SelectedCamera = FilteredCameras.FirstOrDefault();
        }

        // 遞迴輔助函式：獲取一個節點及其所有後代節點的 Group ID
        private HashSet<string> GetAllDescendantGroupIds(GroupTreeNodeViewModel node)
        {
            var ids = new HashSet<string> { node.GroupData.Id };
            foreach (var child in node.Children)
            {
                ids.UnionWith(GetAllDescendantGroupIds(child));
            }
            return ids;
        }

        // Play 指令的啟用條件
        private bool CanExecutePlay(object? parameter) => SelectedCamera != null;

        // 智慧播放邏輯
        private async void ExecutePlayInNextAvailableCell(object? parameter)
        {
            // 優先使用子碼流進行多畫面預覽 (如果可用)
            var sourceToPlay = SelectedCamera?.SubPlaybackSource ?? SelectedCamera?.MainPlaybackSource;
            if (sourceToPlay == null)
            {
                Debug.WriteLine($"[MatrixManager] No playable stream found for camera {SelectedCamera?.Name}.");
                return;
            }

            CellViewModel? targetCell = null;
            bool wasAutoFound = false;

            if (SelectedCell != null)
            {
                targetCell = SelectedCell;
            }
            else
            {
                targetCell = Cells.FirstOrDefault(c => !c.IsPlaying);
                wasAutoFound = true;
            }

            if (targetCell != null)
            {
                // 1. 檢查目標格子是否正在播放
                if (targetCell.IsPlaying)
                {
                    Debug.WriteLine($"[MatrixManager] Cell {Cells.IndexOf(targetCell)} is busy. Awaiting CloseAsync...");

                    // 2. 找到這個格子對應的 VideoHost UI 元件
                    var videoHost = FindVideoHostForCell(targetCell);
                    if (videoHost != null)
                    {
                        // 3. 【等待】其 C++ 核心完全關閉
                        await videoHost.CloseAsync();

                        
                    }

                    // 4. 在關閉後，停止 VCA
                    if (targetCell.CurrentCamera != null)
                    {
                        _vcaCoordinator.StopVcaForCamera(targetCell.CurrentCamera);
                    }
                }

                // 5. 到達這裡時，我們 100% 確保舊的影像已經被關閉
                // 現在可以安全地開始播放新的影像
                Debug.WriteLine($"[MatrixManager] Starting new stream in cell {Cells.IndexOf(targetCell)}.");

                // 設定新攝影機並觸發播放
                targetCell.CurrentCamera = SelectedCamera; // 賦值 CameraInfo
                targetCell.IsPlaying = true; // 觸發 VideoHost 的 UpdatePlaybackState

                // 啟動 VCA (如果需要)
                if (targetCell.CurrentCamera != null)
                {
                    _vcaCoordinator.StartVcaForCamera(targetCell.CurrentCamera);
                }


                if (wasAutoFound)
                {
                    // 自動尋找空格播放後，清除選中狀態
                    if (SelectedCell != null)
                    {
                        SelectedCell.IsSelected = false;
                        SelectedCell = null;
                    }
                }
                else
                {
                    // 如果是覆蓋選中格子，保持選中
                    SelectCell(targetCell);
                }
            }
            else
            {
                Debug.WriteLine("[MatrixManager] No available cell to play in.");
                // 可以在此處彈出提示
            }
        }

        // 選取/取消選取格子
        public void SelectCell(CellViewModel cell)
        {
            if (cell == null) return;
            if (SelectedCell == cell)
            {
                cell.IsSelected = false;
                SelectedCell = null;
                Debug.WriteLine($"[MatrixManager] Cell deselected.");
            }
            else
            {
                if (SelectedCell != null)
                {
                    SelectedCell.IsSelected = false;
                }
                cell.IsSelected = true;
                SelectedCell = cell;
                Debug.WriteLine($"[MatrixManager] New cell selected.");
            }
        }

        // 關閉單一格子
        public void CloseCell(CellViewModel cell)
        {
            if (cell == null || !cell.IsPlaying) return;

            var cameraToClose = cell.CurrentCamera;

            // 1. 觸發 VideoHost.UpdatePlaybackState -> Close()
            cell.IsPlaying = false;
            cell.IsPtzMode = false;

            // 2. 立即清除 CurrentCamera，這樣格子就「空」了
            //    (注意：CloseAsync 裡也會清除，這裡重複是為了 UI 立即響應)
            cell.CurrentCamera = null;

            // 3. 檢查是否需要停止 VCA
            if (cameraToClose != null)
            {
                // (檢查邏輯不變)
                bool isCameraStillActive = Cells.Any(c => c.IsPlaying && c.CurrentCamera?.Id == cameraToClose.Id);
                if (!isCameraStillActive)
                {
                    _vcaCoordinator.StopVcaForCamera(cameraToClose);
                }
            }
        }

        // 關閉所有格子
        private void ExecuteCloseAll(object? parameter)
        {
            CloseAll();
        }

        public void CloseAll()
        {
            Debug.WriteLine("[MatrixManager] Closing all channels...");
            foreach (var cell in Cells.ToList()) // 使用 ToList() 避免在迭代時修改集合
            {
                if (cell.IsPlaying) CloseCell(cell);
            }
        }

        // 矩陣切換
        private void ExecuteChangeLayout(object? parameter)
        {
            string? layout = parameter as string;
            switch (layout)
            {
                case "1x1": Rows = 1; Columns = 1; break;
                case "2x2": Rows = 2; Columns = 2; break;
                case "3x3": Rows = 3; Columns = 3; break;
                case "4x4": Rows = 4; Columns = 4; break;
                default: Rows = 3; Columns = 3; break;
            }
            Debug.WriteLine($"[MatrixManager] Layout changed to {Rows}x{Columns}");
        }


        private void ExecuteSaveBookmark(object? parameter)
        {
            var bookmark = new BookmarkModel
            {
                Rows = this.Rows,
                Columns = this.Columns
            };

            for (int i = 0; i < Cells.Count; i++)
            {
                var cell = Cells[i];
                if (cell.IsPlaying && cell.CurrentCamera != null)
                {
                    bookmark.ActiveCells.Add(new BookmarkCellState
                    {
                        CellIndex = i,
                        CameraId = cell.CurrentCamera.Id
                    });
                }
            }

            _bookmarkRepository.Save(bookmark);
            Debug.WriteLine("[MatrixManager] Bookmark saved.");
            // (可選) 可以在這裡加入一個 "儲存成功" 的提示
        }

        private async void ExecuteLoadBookmark(object? parameter)
        {
            var bookmark = _bookmarkRepository.Load();
            if (bookmark == null)
            {
                Debug.WriteLine("[MatrixManager] No bookmark file found.");
                return;
            }

            Debug.WriteLine("[MatrixManager] Loading bookmark...");

            // 1. 關閉所有當前播放的影像
            CloseAll();

            // 2. 恢復佈局
            Rows = bookmark.Rows;
            Columns = bookmark.Columns;

            // 3. 異步重新載入攝影機
            // 確保攝影機列表已從 Repository 載入
            var allCameras = _cameraRepository.GetAllCameras();
            var tasks = new List<Task>();

            foreach (var cellState in bookmark.ActiveCells)
            {
                if (cellState.CellIndex < 0 || cellState.CellIndex >= Cells.Count) continue;

                var cameraToPlay = allCameras.FirstOrDefault(c => c.Id == cellState.CameraId);
                if (cameraToPlay == null) continue;

                var targetCell = Cells[cellState.CellIndex];

                // 設定狀態
                targetCell.CurrentCamera = cameraToPlay;

                // 【關鍵】直接觸發 IsPlaying = true，
                // 這會自動啟動 VideoHost 的 UpdatePlaybackState 邏輯
                targetCell.IsPlaying = true;

                // 啟動 VCA
                _vcaCoordinator.StartVcaForCamera(targetCell.CurrentCamera);
            }

            // 雖然播放是異步開始的，但我們已觸發所有操作
            Debug.WriteLine("[MatrixManager] Bookmark loaded and playback initiated.");
        }

        #endregion

        #region Helper Methods (供 VcaCoordinator 使用)
        // 【新增】根據 CellViewModel 找到其對應的 VideoHost UI 實例
        private VideoHost? FindVideoHostForCell(CellViewModel cell)
        {
            if (cell == null || Application.Current?.MainWindow == null) return null;

            // 1. 獲取主視窗
            var mainWindow = Application.Current.MainWindow as MainWindow;
            if (mainWindow == null) return null;

            // 2. 找到 MainWindow 中的 ItemsControl (VideoGrid)
            var itemsControl = mainWindow.FindName("VideoGrid") as ItemsControl;
            if (itemsControl == null)
            {
                Debug.WriteLine("[MatrixManager] ERROR: Could not find 'VideoGrid' ItemsControl in MainWindow.");
                return null;
            }

            // 3. 使用 ItemContainerGenerator 從 ViewModel 找到 UI 容器 (ContentPresenter)
            var container = itemsControl.ItemContainerGenerator.ContainerFromItem(cell) as FrameworkElement;
            if (container == null)
            {
                // 如果 container 為 null，可能是因為 UI 還在虛擬化或尚未完全渲染
                // 我們可以嘗試強制更新佈局
                itemsControl.UpdateLayout();
                container = itemsControl.ItemContainerGenerator.ContainerFromItem(cell) as FrameworkElement;
                if (container == null)
                {
                    Debug.WriteLine($"[MatrixManager] ERROR: Could not find UI container for cell.");
                    return null;
                }
            }

            // 4. 在 UI 容器的視覺樹中，遞迴尋找 VideoHost
            return FindVisualChild<VideoHost>(container);
        }

        // 根據攝影機名稱查找【所有】正在播放的 CellViewModel
        public IEnumerable<CellViewModel> FindCellsByCameraName(string cameraName)
        {
            return Cells.Where(c => c.IsPlaying && c.CurrentCamera?.Name == cameraName);
        }

        // 獲取指定攝影機的視訊解析度 (需要更完善的實現)
        public (int Width, int Height) GetVideoResolutionForCamera(string cameraName)
        {
            // TODO: 需要一個機制從 VideoHost 或 C++ 核心獲取真實解析度並緩存
            // 暫時返回硬編碼值
            var cam = _cameraRepository.GetAllCameras().FirstOrDefault(c => c.Name == cameraName);
            if (cam != null && cam.MainPlaybackSource is SocketPlaybackSource sock)
                return (sock.Width, sock.Height);
            if (cam != null && cam.MainPlaybackSource is RtspPlaybackSource)
                return (1920, 1080); // 假設 RTSP 都是 1080p

            return (0, 0);
        }

        // 將 VCA 繪圖指令發送到指定的 Cell
        public void DrawVcaOnCell(CellViewModel cell, VcaFrameWrapper vcaFrame)
        {
            // 確保在 UI 執行緒上呼叫 VideoHost 的方法
            Application.Current?.Dispatcher?.InvokeAsync(() =>
            {
                // 在 MainWindow 的視覺樹中找到對應的 VideoHost 實例
                // 注意：這個查找方法效率不高，如果格子數量巨大，需要優化
                var mainWindow = Application.Current?.MainWindow as MainWindow;
                var itemsControl = mainWindow?.FindName("VideoGrid") as ItemsControl; // 假設 ItemsControl 名為 VideoGrid
                if (itemsControl == null) return;

                var container = itemsControl.ItemContainerGenerator.ContainerFromItem(cell) as FrameworkElement;
                var videoHost = FindVisualChild<VideoHost>(container);
                videoHost?.DrawVcaFrame(vcaFrame);
            });
        }

        // 在視覺樹中查找子元素的幫助方法
        private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t) return t;
                var childOfChild = FindVisualChild<T>(child);
                if (childOfChild != null) return childOfChild;
            }
            return null;
        }

        #endregion

        #region IDisposable Implementation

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
                // 釋放託管資源 (例如停止 VCA 接收器)
                CloseAll();
                _vcaCoordinator?.Dispose();
            }
            _isDisposed = true;
        }

        #endregion

        public void ToggleFullScreen(CellViewModel cell)
        {
            if (FullScreenCell == cell)
            {
                // 如果雙擊的是當前已全螢幕的格子，則退出全螢幕
                FullScreenCell = null;
            }
            else
            {
                // 否則，將點擊的格子設為全螢幕
                FullScreenCell = cell;
            }
        }
        // --- 【新增】新命令的執行邏輯 ---
        private void ExecuteToggleControlBars(object? parameter)
        {
            AreControlBarsGloballyVisible = !AreControlBarsGloballyVisible;
        }

    }
}