// RelayCommand.cs
using System;
using System.Windows;
using System.Windows.Input;

namespace WpfPlayer // 或者 WpfPlayer.Commands
{
    public class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Predicate<object?>? _canExecute;

        // 【修改】將 event 改為標準的 .NET 事件模式
        private event EventHandler? _canExecuteChanged;
        public event EventHandler? CanExecuteChanged
        {
            add
            {
                CommandManager.RequerySuggested += value;
                _canExecuteChanged += value;
            }
            remove
            {
                CommandManager.RequerySuggested -= value;
                _canExecuteChanged -= value;
            }
        }

        public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter)
        {
            return _canExecute == null || _canExecute(parameter);
        }

        public void Execute(object? parameter)
        {
            _execute(parameter);
        }

        /// <summary>
        /// 【新增】手動觸發 CanExecuteChanged 事件的方法
        /// </summary>
        public void RaiseCanExecuteChanged()
        {
            // 在 UI 執行緒上觸發事件
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    _canExecuteChanged?.Invoke(this, EventArgs.Empty);
                });
            }
            else // Fallback for environments without Application.Current (e.g., tests)
            {
                _canExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}