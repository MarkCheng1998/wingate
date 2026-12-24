using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace WinGate.Gateway;

/// <summary>
/// Bidirectional tunnel between a browser WebSocket (Guacamole JS client)
/// and a guacd TCP connection (Guacamole daemon).
/// </summary>
public class GuacTunnel
{
    private readonly WebSocket _browser;
    private readonly TcpClient _guacd;
    private readonly NetworkStream _guacdStream;
    private readonly ILogger<GuacTunnel> _logger;
    private readonly string _connectionId;
    private long _bytesFromBrowser;
    private long _bytesToBrowser;

    /// <summary>浏览器→guacd 累计上行字节数。</summary>
    public long BytesFromBrowser => Volatile.Read(ref _bytesFromBrowser);

    /// <summary>guacd→浏览器累计下行字节数。</summary>
    public long BytesToBrowser => Volatile.Read(ref _bytesToBrowser);

    public GuacTunnel(
        WebSocket browser,
        TcpClient guacd,
        ILogger<GuacTunnel> logger,
        string? connectionId = null)
    {
        _browser = browser;
        _guacd = guacd;
        _guacdStream = guacd.GetStream();
        _logger = logger;
        // 使用 Web 下发的 connectionId，便于强制关闭与日志定位；
        // 旧客户端未传时回退为短随机 id。
        _connectionId = string.IsNullOrWhiteSpace(connectionId)
            ? Guid.NewGuid().ToString("N")[..8]
            : connectionId;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("[{Id}] Tunnel established", _connectionId);

        // 任一方向断开时，必须主动取消另一方向并等待两个 task 都退出。
        // 旧实现只 Task.WhenAny 就 Cleanup：残留的 relay 仍持有 WebSocket/TCP，
        // 在长连接高并发下会累积泄漏 task 与 socket。
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var browserToGuacd = RelayBrowserToGuacd(cts.Token);
        var guacdToBrowser = RelayGuacdToBrowser(cts.Token);

        try
        {
            await Task.WhenAny(browserToGuacd, guacdToBrowser);
        }
        finally
        {
            // 取消仍在阻塞的读/写（ReceiveAsync / ReadAsync 都接收 ct），
            // 再等待两者收尾，确保没有孤儿 task。
            cts.Cancel();
            try
            {
                await Task.WhenAll(browserToGuacd, guacdToBrowser);
            }
            catch (OperationCanceledException) { /* 取消导致的退出属预期 */ }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "[{Id}] Relay faulted during shutdown", _connectionId);
            }

            await CleanupAsync();
        }

        _logger.LogInformation("[{Id}] Tunnel closed", _connectionId);
    }

    private async Task RelayBrowserToGuacd(CancellationToken ct)
    {
        var buffer = new byte[8192];
        try
        {
            while (_browser.State == WebSocketState.Open && _guacd.Connected)
            {
                var result = await _browser.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                await _guacdStream.WriteAsync(buffer.AsMemory(0, result.Count), ct);
                await _guacdStream.FlushAsync(ct);
                Interlocked.Add(ref _bytesFromBrowser, result.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[{Id}] Browser→guacd relay ended", _connectionId);
        }
    }

    private async Task RelayGuacdToBrowser(CancellationToken ct)
    {
        var buffer = new byte[8192];
        try
        {
            while (_browser.State == WebSocketState.Open && _guacd.Connected)
            {
                var bytesRead = await _guacdStream.ReadAsync(buffer, ct);
                if (bytesRead == 0) break;

                await _browser.SendAsync(
                    buffer.AsMemory(0, bytesRead),
                    WebSocketMessageType.Binary,
                    endOfMessage: true,
                    ct);
                Interlocked.Add(ref _bytesToBrowser, bytesRead);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[{Id}] guacd→browser relay ended", _connectionId);
        }
    }

    private async Task CleanupAsync()
    {
        // browser 侧也需主动关闭：旧实现只 Dispose guacd，
        // WebSocket 要等客户端/超时才释放，异常断开时会长时间占用连接。
        try
        {
            if (_browser.State == WebSocketState.Open)
            {
                await _browser.CloseAsync(WebSocketCloseStatus.NormalClosure,
                    "tunnel closed", CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[{Id}] Browser WebSocket close failed", _connectionId);
        }

        try { _guacdStream.Close(); } catch { }
        try { _guacd.Close(); } catch { }
        try { _guacd.Dispose(); } catch { }
    }
}
