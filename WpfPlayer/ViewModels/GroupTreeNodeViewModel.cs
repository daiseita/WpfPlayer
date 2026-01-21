// GroupTreeNodeViewModel.cs
using System.Collections.ObjectModel;
using WpfPlayer.Models;

namespace WpfPlayer.ViewModels
{
    public class GroupTreeNodeViewModel : ViewModelBase
    {
        public GroupInfo GroupData { get; }
        public ObservableCollection<GroupTreeNodeViewModel> Children { get; } = new ObservableCollection<GroupTreeNodeViewModel>();

        // 為了方便 TreeView 綁定顯示名稱
        public string Name => GroupData.Name;

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            // 當節點被選中時，通知 Manager
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                    // 我們稍後會加入通知 Manager 的邏輯
                }
            }
        }

        private bool _isExpanded = true; // 預設展開
        public bool IsExpanded
        {
            get => _isExpanded;
            set { _isExpanded = value; OnPropertyChanged(); }
        }

        public GroupTreeNodeViewModel(GroupInfo groupData)
        {
            GroupData = groupData;
        }
    }
}