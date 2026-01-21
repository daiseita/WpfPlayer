using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WpfPlayer.Models
{
    public class GroupInfo
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? UpperId { get; set; } // 上層ID可能為空
        public string Level { get; set; } = string.Empty; // 或 int Level

        // 為了方便 ListBox 顯示
        public override string ToString() => Name;
    }
}
