// BookmarkRepository.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using WpfPlayer.Models;

namespace WpfPlayer.Data
{
    // (可選，但推薦) 定義一個介面，以符合擴充性
    public interface IBookmarkRepository
    {
        void Save(BookmarkModel bookmark);
        BookmarkModel? Load();
    }

    public class BookmarkRepository : IBookmarkRepository
    {
        private readonly string _filePath;

        public BookmarkRepository(string filePath = "bookmark.json")
        {
            // 將檔案路徑設定為程式執行檔所在的目錄
            _filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, filePath);
            Debug.WriteLine($"[BookmarkRepo] Using bookmark file at: {_filePath}");
        }

        public void Save(BookmarkModel bookmark)
        {
            try
            {
                // 設定 JSON 格式化選項（使其易讀）
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(bookmark, options);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                // 在實際應用中，這裡應該彈出一個錯誤提示給使用者
                Debug.WriteLine($"[BookmarkRepo] Error saving bookmark: {ex.Message}");
            }
        }

        public BookmarkModel? Load()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    Debug.WriteLine("[BookmarkRepo] Bookmark file not found.");
                    return null;
                }

                string json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<BookmarkModel>(json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[BookmarkRepo] Error loading bookmark: {ex.Message}");
                return null;
            }
        }
    }
}