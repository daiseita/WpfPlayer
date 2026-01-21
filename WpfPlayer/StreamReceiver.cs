// StreamReceiver.cs
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace WpfPlayer
{
    public class StreamReceiver
    {
        public event Action<byte[]>? OnDataReceived;

        // 【修改】移除 TcpListener，改用 TcpClient
        private TcpClient _client;
        private Task? _receiverTask;
        private CancellationTokenSource _cts;
        private readonly string _ipAddress;
        private readonly int _port;

        public StreamReceiver(string ipAddress, int port)
        {
            _ipAddress = ipAddress;
            _port = port;
            _client = new TcpClient();
            _cts = new CancellationTokenSource();
        }

        public void Start()
        {
            if (_receiverTask != null && !_receiverTask.IsCompleted)
            {
                Debug.WriteLine("Receiver task already running.");
                return;
            }

            var token = _cts.Token;

            // 【修改】執行緒的工作從「監聽」改為「連線和接收」
            _receiverTask = Task.Run(async () =>
            {
                try
                {
                    // 1. 【修改】主動連線到 Server (VideoFeeder)
                    Debug.WriteLine($"[StreamReceiver] Connecting to {_ipAddress}:{_port}...");
                    await _client.ConnectAsync(_ipAddress, _port, token);
                    Debug.WriteLine("[StreamReceiver] Connected!" + DateTime.Now.ToString("HH:mm:ss fff"));

                    using (var stream = _client.GetStream())
                    {
                        var buffer = new byte[8192];
                        while (!token.IsCancellationRequested)
                        {
                            // 2. 讀取資料
                            int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, token);
                            if (bytesRead == 0)
                            {
                                Debug.WriteLine("[StreamReceiver] Server disconnected (read 0 bytes).");
                                break; // 伺服器關閉連線
                            }

                            // 3. 觸發事件
                            var dataChunk = new byte[bytesRead];
                            Array.Copy(buffer, 0, dataChunk, 0, bytesRead);
                            OnDataReceived?.Invoke(dataChunk);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    Debug.WriteLine("[StreamReceiver] Task canceled.");
                }
                catch (SocketException ex)
                {
                    Debug.WriteLine($"[StreamReceiver] Socket Error: {ex.Message}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[StreamReceiver] Receiver Error: {ex.Message}");
                }
                finally
                {
                    if (_client.Connected)
                    {
                        _client.Close();
                    }
                    Debug.WriteLine("[StreamReceiver] TCP Receiver stopped.");
                }
            }, token);
        }

        public void Dispose()
        {
            // 1. 先通知 Token 取消 (讓邏輯層知道)
            _cts.Cancel();

            // 2. 【關鍵】直接關閉 TcpClient
            // 這會導致 ReadAsync 立即拋出 IOException 或 ObjectDisposedException
            // 強制中斷任何等待中的 I/O
            try
            {
                _client?.Close(); // 使用 Close 或 Dispose 都可以
                _client?.Dispose();
            }
            catch { /* 忽略關閉時的錯誤 */ }

            // 3. 等待 Task 結束 (可選，但為了避免 Deadlock，建議不要在 UI 執行緒 Wait 太久)
            // _receiverTask?.Wait(500); // 建議移除或設很短的 timeout

            _cts.Dispose();
            Debug.WriteLine("[StreamReceiver] Disposed and Socket force closed.");
        }
    }
}