// Program.cs in VideoFeeder project
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

class Program
{
    // --- 設定 ---  @"C:\ffmpeg4-4-4\bin\output.h264";   131072
    // 請將這個路徑修改為你剛剛產生的 .h264 檔案的實際路徑
    //private const string VideoFilePath = @"C:\ffmpeg4-4-4\bin\output.h264";
    //private const string ServerIp = "127.0.0.1"; // 我們將在本地測試，所以是本機 IP
    //private const int ServerPort = 5555; // 我們約定好的通訊埠
    //private const int ChunkSize = 131072; // 每次讀取/傳送的 byte 數量
    //private const int SendDelayMs = 20; // 每次傳送後延遲毫秒，模擬真實流速
    // --- 設定結束 ---
    private const string VideoFilePath = @"C:\ffmpeg4-4-4\bin\output.h264";
    private const string ServerIp = "127.0.0.1";
    private const int ServerPort = 5555;
    private const int SendDelayMs = 33; // ~30 fps
    private const int ChunkSize = 131072; // 128KB buffer
    static async Task Main(string[] args)
    {

        TcpListener listener = null;

        try
        {
            listener = new TcpListener(IPAddress.Parse(ServerIp), ServerPort);
            listener.Start();
            Console.WriteLine($"VideoFeeder (Server) is listening on {ServerIp}:{ServerPort}...");
            Console.WriteLine("Ready to accept multiple clients...");

            // 【修改 1】主迴圈：持續監聽，永不停止
            while (true)
            {
                try
                {
                    // 等待連線 (主執行緒會在此等待，直到有 Client 連上)
                    TcpClient client = await listener.AcceptTcpClientAsync();
                    Console.WriteLine($"\n[Server] New connection from {client.Client.RemoteEndPoint} {DateTime.Now.ToString("HH:mm:ss fff")}");

                    // 【修改 2】Fire-and-forget：將客戶端交給背景任務處理
                    // 這樣主迴圈可以立刻回到上面 Accept 等待下一個連線
                    _ = Task.Run(() => HandleClientAsync(client));
                }
                catch (Exception acceptEx)
                {
                    Console.WriteLine($"[Server] Accept error: {acceptEx.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Server] Listener fatal error: {ex.Message}");
        }
        finally
        {
            listener?.Stop();
        }

    }

    // 【新增】獨立的客戶端處理邏輯
    private static async Task HandleClientAsync(TcpClient client)
    {
        try
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            // 【修改 3】加入 FileShare.Read 以允許同時多個 Client 讀取同一個檔案
            using (FileStream fs = new FileStream(VideoFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] buffer = new byte[ChunkSize];
                int bytesRead;

                Console.WriteLine($"[Client {client.Client.RemoteEndPoint}] Start streaming...");

                // 只要 Client 還連著，就持續讀檔發送
                while (client.Connected)
                {
                    bytesRead = fs.Read(buffer, 0, buffer.Length);

                    // 讀到檔尾，重置到開頭 (Loop 播放)
                    if (bytesRead == 0)
                    {
                        // Console.WriteLine($"[Client {client.Client.RemoteEndPoint}] End of file. Replaying...");
                        fs.Seek(0, SeekOrigin.Begin);
                        continue;
                    }

                    try
                    {
                        await stream.WriteAsync(buffer, 0, bytesRead);
                        // Console.Write("."); // 減少 Console I/O 以提升效能
                        Thread.Sleep(SendDelayMs); // 模擬幀率
                    }
                    catch
                    {
                        // 寫入失敗通常代表 Client 斷線了，跳出迴圈
                        break;
                    }
                }
            }
        }
        catch (IOException)
        {
            // 這是最常見的斷線例外，通常忽略即可
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Client Error] {ex.Message}");
        }
        finally
        {
            // 確保連線關閉
            Console.WriteLine($"[Server] Client disconnected.");
        }
    }
}