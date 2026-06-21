using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HtmlToUgui.Converter;

/// <summary>
/// Minimal loopback static-file HTTP server (raw TcpListener, no admin/URL-ACL).
/// Local HTML inputs are served over http:// instead of file:// so that pages
/// which fetch relative resources (e.g. React/Babel loading .jsx via XHR) work —
/// browsers block such fetches under file://.
/// </summary>
public sealed class LocalServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly string _root;
    private volatile bool _running = true;

    public int Port { get; }

    public LocalServer(string rootDir)
    {
        _root = Path.GetFullPath(rootDir);
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoopAsync);
    }

    public string Url(string fileName) => $"http://127.0.0.1:{Port}/{Uri.EscapeDataString(fileName)}";

    private async Task AcceptLoopAsync()
    {
        while (_running)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch { break; } // listener stopped
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                // Read the request line ("GET /path HTTP/1.1"); ignore headers/body.
                string? requestLine = await ReadLineAsync(stream);
                if (string.IsNullOrEmpty(requestLine)) return;
                var parts = requestLine.Split(' ');
                if (parts.Length < 2) { await WriteStatusAsync(stream, 400, "Bad Request"); return; }

                // Drain the rest of the request headers (until the blank line) before
                // responding/closing — closing on unread data triggers a TCP reset that
                // makes the browser treat the response as failed.
                string? hdr;
                do { hdr = await ReadLineAsync(stream); } while (!string.IsNullOrEmpty(hdr));

                var rawPath = parts[1];
                var q = rawPath.IndexOf('?');
                if (q >= 0) rawPath = rawPath[..q];
                var rel = Uri.UnescapeDataString(rawPath.TrimStart('/'));
                if (rel.Length == 0) rel = "index.html";

                var full = Path.GetFullPath(Path.Combine(_root, rel));
                if (!full.StartsWith(_root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                {
                    await WriteStatusAsync(stream, 404, "Not Found");
                    return;
                }

                var bytes = await File.ReadAllBytesAsync(full);
                var header = $"HTTP/1.1 200 OK\r\nContent-Type: {MimeOf(full)}\r\nContent-Length: {bytes.Length}\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n";
                var headerBytes = Encoding.ASCII.GetBytes(header);
                await stream.WriteAsync(headerBytes);
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            }
        }
        catch { /* client went away */ }
    }

    private static async Task<string?> ReadLineAsync(NetworkStream stream)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        while (true)
        {
            int n = await stream.ReadAsync(one.AsMemory(0, 1));
            if (n == 0) break;
            if (one[0] == (byte)'\n') break;
            if (one[0] != (byte)'\r') sb.Append((char)one[0]);
            if (sb.Length > 8192) break;
        }
        return sb.ToString();
    }

    private static async Task WriteStatusAsync(NetworkStream stream, int code, string text)
    {
        var bytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {text}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(bytes);
    }

    private static string MimeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".js" or ".jsx" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".avif" => "image/avif",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        _ => "application/octet-stream",
    };

    public void Dispose()
    {
        _running = false;
        try { _listener.Stop(); } catch { /* ignore */ }
    }
}
