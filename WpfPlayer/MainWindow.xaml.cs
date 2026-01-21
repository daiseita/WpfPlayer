using System.ComponentModel;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using WpfPlayer.Vca;
using WpfPlayer.ViewModels;
namespace WpfPlayer
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private WindowState _previousWindowState;
        private WindowStyle _previousWindowStyle;
        private ResizeMode _previousResizeMode;
        private bool _isUserInitiatedStateChange = true; // 防止程式碼觸發的 StateChanged 無限迴圈
        VcdEventHub eventHub ;
        public MainWindow()
        {
            InitializeComponent();
            // 建立 ViewModel 並將其設定為視窗的資料上下文
            var vm = new VideoMatrixManager();
            this.DataContext = vm;

            // 監聽 ViewModel 的屬性變化
            vm.PropertyChanged += ViewModel_PropertyChanged;

            // 監聽視窗狀態變化 (用於在用戶手動退出全螢幕時通知 ViewModel)
            this.StateChanged += MainWindow_StateChanged;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VideoMatrixManager.IsFullScreen))
            {
                var vm = (VideoMatrixManager)DataContext;
                if (vm.IsFullScreen)
                {
                    // --- 進入全螢幕 ---
                    // 1. 儲存原始視窗狀態 (只在非最小化時儲存)
                    if (this.WindowState != WindowState.Minimized)
                    {
                        _previousWindowState = this.WindowState;
                    }
                    // 總是儲存樣式和 ResizeMode
                    _previousWindowStyle = this.WindowStyle;
                    _previousResizeMode = this.ResizeMode;

                    // 2. 應用全螢幕樣式
                    _isUserInitiatedStateChange = false; // 標記這是程式碼觸發的
                    this.WindowStyle = WindowStyle.None;
                    // 先恢復 Normal 再最大化，才能蓋住任務欄
                    this.WindowState = WindowState.Normal;
                    this.WindowState = WindowState.Maximized;
                    this.ResizeMode = ResizeMode.NoResize;
                    _isUserInitiatedStateChange = true;
                    // (可選) this.Topmost = true;
                }
                else
                {
                    // --- 退出全螢幕 ---
                    _isUserInitiatedStateChange = false; // 標記這是程式碼觸發的
                    // (可選) this.Topmost = false;
                    this.WindowStyle = _previousWindowStyle;
                    this.ResizeMode = _previousResizeMode;
                    this.WindowState = _previousWindowState; // 恢復之前的狀態
                    _isUserInitiatedStateChange = true;
                }
            }
        }

        // 當用戶手動改變視窗狀態時 (例如按 Esc 退出全螢幕)
        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (!_isUserInitiatedStateChange) return; // 如果是程式碼觸發的，則忽略

            var vm = (VideoMatrixManager)DataContext;
            // 如果當前是全螢幕狀態，但視窗不再是最大化無邊框，
            // 則認為使用者想退出全螢幕，通知 ViewModel 更新狀態
            if (vm.IsFullScreen && (this.WindowState != WindowState.Maximized || this.WindowStyle != WindowStyle.None))
            {
                // 將 FullScreenCell 設為 null 來退出全螢幕模式
                vm.FullScreenCell = null;
            }
        }


        //private void Window_Closing(object? sender, CancelEventArgs e)
        //{
        //    // 現在 ViewModel 管理所有狀態，我們只需要確保它被正確清理
        //    if (this.DataContext is VideoMatrixManager vm)
        //    {
        //        vm.CloseAll(); // 呼叫 CloseAll 來觸發所有 VCA 接收器的停止
        //    }
        //}
        // 【新增】TreeView 的 SelectedItemChanged 事件處理
        private void GroupTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // 檢查 DataContext 是否正確
            if (this.DataContext is VideoMatrixManager vm)
            {
                // TreeView 的 SelectedItem 直接就是我們的 ViewModel 物件
                if (e.NewValue is GroupTreeNodeViewModel selectedNode)
                {
                    // 將選中的節點更新到 ViewModel 中
                    vm.SelectedGroupNode = selectedNode;
                }
            }
        }
        private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (this.DataContext is IDisposable vm)
            {
                vm.Dispose(); // 調用 ViewModel 的 Dispose
            }
        }

     
    }
}