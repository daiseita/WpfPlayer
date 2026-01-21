// BookmarkModel.cs
using System.Collections.Generic;

namespace WpfPlayer.Models
{
    /// <summary>
    /// 用於序列化到 JSON 的單一格子狀態
    /// </summary>
    public class BookmarkCellState
    {
        public int CellIndex { get; set; } // 格子在 0-15 的索引
        public string CameraId { get; set; } = string.Empty; // 攝影機的唯一 ID
    }

    /// <summary>
    /// 代表一個完整的書籤
    /// </summary>
    public class BookmarkModel
    {
        public int Rows { get; set; } // 儲存的佈局，例如 3
        public int Columns { get; set; } // 儲存的佈局，例如 3
        public List<BookmarkCellState> ActiveCells { get; set; } = new List<BookmarkCellState>();
    }
}