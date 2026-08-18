using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PyIDM
{
    // ── Download status ───────────────────────────────────────────────
    public enum DownloadStatus
    {
        Pending, Queued, Downloading, Paused, Completed, Failed, Cancelled
    }

    // ── Download info ─────────────────────────────────────────────────
    public class DownloadInfo
    {
        public string Url { get; set; } = "";
        public string FileName { get; set; } = "";
        public string FilePath { get; set; } = "";
        public string Category { get; set; } = "General";
        public long FileSize { get; set; }
        public long DownloadedBytes { get; set; }
        public double Progress => FileSize > 0 ? (double)DownloadedBytes / FileSize * 100 : 0;
        public double Speed { get; set; }
        public string ETA { get; set; } = "\u221E";
        public DownloadStatus Status { get; set; } = DownloadStatus.Pending;
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // For multi-part download
        public int TotalParts { get; set; } = 1;
        public int CompletedParts { get; set; }

        // Internal fields used by DownloadEngine
        public long ContentLength { get; set; } = -1;
        public bool SupportsResume { get; set; }
        public DateTime LastSpeedCalcTime { get; set; }
        public long LastSpeedCalcBytes { get; set; }
        public CancellationTokenSource? Cts { get; set; }
    }

    // ── Download engine ───────────────────────────────────────────────
    public class DownloadEngine
    {
        private readonly ConcurrentDictionary<string, DownloadInfo> _activeDownloads = new();
        private readonly ConcurrentDictionary<string, List<Task>> _partTasks = new();
        private readonly HttpClient _httpClient;
        private HttpListener? _apiListener;
        private CancellationTokenSource? _apiCts;

        public event Action<DownloadInfo>? OnUpdate;
        public int MaxConcurrentParts { get; set; } = 8;
        public string DownloadDirectory { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        public DownloadEngine()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(30)
            };
        }

        // ── Public API ─────────────────────────────────────────────────

        public void StartDownload(DownloadInfo info)
        {
            if (_activeDownloads.ContainsKey(info.Url)) return;
            info.Status = DownloadStatus.Pending;
            _activeDownloads[info.Url] = info;
            OnUpdate?.Invoke(info);
            Task.Run(() => DownloadAsync(info));
        }

        public void PauseDownload(string url)
        {
            if (_activeDownloads.TryGetValue(url, out var info))
            {
                info.Cts?.Cancel();
                info.Status = DownloadStatus.Paused;
                OnUpdate?.Invoke(info);
            }
        }

        public void ResumeDownload(string url, DownloadInfo info)
        {
            info.Cts = new CancellationTokenSource();
            info.Status = DownloadStatus.Pending;
            OnUpdate?.Invoke(info);
            Task.Run(() => DownloadAsync(info));
        }

        public void CancelDownload(string url)
        {
            if (_activeDownloads.TryGetValue(url, out var info))
            {
                info.Cts?.Cancel();
                info.Status = DownloadStatus.Cancelled;
                OnUpdate?.Invoke(info);
                _activeDownloads.TryRemove(url, out _);
            }
        }

        // ── Core download logic ────────────────────────────────────────

        private async Task DownloadAsync(DownloadInfo info)
        {
            info.Cts = new CancellationTokenSource();
            var ct = info.Cts.Token;

            try
            {
                // Probe the URL to get content length and resume support
                if (info.ContentLength <= 0)
                {
                    var headReq = new HttpRequestMessage(HttpMethod.Head, info.Url);
                    var headResp = await _httpClient.SendAsync(headReq, ct);
                    info.ContentLength = headResp.Content.Headers.ContentLength ?? -1;
                    info.SupportsResume = headResp.Headers.AcceptRanges.Contains("bytes");
                }

                // If file already fully downloaded, mark complete
                if (info.ContentLength > 0 && File.Exists(info.FilePath))
                {
                    var fi = new FileInfo(info.FilePath);
                    if (fi.Length >= info.ContentLength)
                    {
                        info.DownloadedBytes = info.ContentLength;
                        info.Status = DownloadStatus.Completed;
                        info.ETA = "\u2014";
                        OnUpdate?.Invoke(info);
                        return;
                    }
                }

                info.Status = DownloadStatus.Downloading;
                info.LastSpeedCalcTime = DateTime.Now;
                info.LastSpeedCalcBytes = info.DownloadedBytes;
                OnUpdate?.Invoke(info);

                if (info.SupportsResume && info.ContentLength > 2 * 1024 * 1024)
                {
                    // Multi-part download
                    await MultiPartDownloadAsync(info, ct);
                }
                else
                {
                    // Single-part download
                    await SinglePartDownloadAsync(info, ct);
                }

                if (ct.IsCancellationRequested) return;

                // Check file size matches
                if (info.ContentLength > 0 && File.Exists(info.FilePath))
                {
                    var fi = new FileInfo(info.FilePath);
                    if (fi.Length < info.ContentLength)
                    {
                        info.Status = DownloadStatus.Failed;
                        info.ETA = "Incomplete";
                        OnUpdate?.Invoke(info);
                        return;
                    }
                }

                if (info.Status != DownloadStatus.Cancelled)
                {
                    info.Status = DownloadStatus.Completed;
                    info.Speed = 0;
                    info.ETA = "\u2014";
                    OnUpdate?.Invoke(info);
                }
            }
            catch (OperationCanceledException)
            {
                if (info.Status != DownloadStatus.Cancelled && info.Status != DownloadStatus.Paused)
                {
                    info.Status = DownloadStatus.Failed;
                    info.ETA = "Cancelled";
                    OnUpdate?.Invoke(info);
                }
            }
            catch (Exception ex)
            {
                info.Status = DownloadStatus.Failed;
                info.ETA = ex.Message.Length > 40 ? ex.Message[..40] : ex.Message;
                OnUpdate?.Invoke(info);
            }
        }

        private async Task SinglePartDownloadAsync(DownloadInfo info, CancellationToken ct)
        {
            using var response = await _httpClient.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength.HasValue)
                info.ContentLength = response.Content.Headers.ContentLength.Value;

            string tempPath = info.FilePath + ".pyidm";
            long existing = 0;

            if (File.Exists(tempPath))
            {
                existing = new FileInfo(tempPath).Length;
                info.DownloadedBytes = existing;
            }

            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var fs = new FileStream(tempPath,
                existing > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.Read, 81920);

            var buffer = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                info.DownloadedBytes += read;
                UpdateSpeedAndETA(info);
                OnUpdate?.Invoke(info);
            }

            await fs.FlushAsync(ct);
            fs.Close();

            if (info.Status != DownloadStatus.Cancelled)
                File.Move(tempPath, info.FilePath, true);
        }

        private async Task MultiPartDownloadAsync(DownloadInfo info, CancellationToken ct)
        {
            int parts = Math.Min(MaxConcurrentParts, Math.Max(2, (int)(info.ContentLength / (512 * 1024))));
            info.TotalParts = parts;
            info.CompletedParts = 0;

            long partSize = info.ContentLength / parts;
            var tasks = new List<Task>();

            string tempDir = info.FilePath + ".parts";
            Directory.CreateDirectory(tempDir);

            for (int i = 0; i < parts; i++)
            {
                long start = i * partSize;
                long end = (i == parts - 1) ? info.ContentLength - 1 : start + partSize - 1;
                int partIndex = i;
                tasks.Add(DownloadPartAsync(info, tempDir, partIndex, start, end, ct));
            }

            await Task.WhenAll(tasks);

            if (ct.IsCancellationRequested) return;

            // Merge parts into final file
            string tempPath = info.FilePath + ".pyidm";
            using (var finalStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read, 65536))
            {
                for (int i = 0; i < parts; i++)
                {
                    string partFile = Path.Combine(tempDir, $"part_{i}");
                    if (File.Exists(partFile))
                    {
                        using var partStream = new FileStream(partFile, FileMode.Open, FileAccess.Read, FileShare.Read);
                        await partStream.CopyToAsync(finalStream, ct);
                    }
                }
            }

            // Cleanup parts
            try { Directory.Delete(tempDir, true); } catch { }

            if (File.Exists(tempPath))
                File.Move(tempPath, info.FilePath, true);
        }

        private readonly object _bytesLock = new();

        private async Task DownloadPartAsync(DownloadInfo info, string tempDir, int partIndex, long start, long end, CancellationToken ct)
        {
            string partFile = Path.Combine(tempDir, $"part_{partIndex}");

            long existing = 0;
            if (File.Exists(partFile))
            {
                existing = new FileInfo(partFile).Length;
                lock (_bytesLock) { info.DownloadedBytes += existing; }
            }

            long currentStart = start + existing;
            if (currentStart > end) return;

            var req = new HttpRequestMessage(HttpMethod.Get, info.Url);
            req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(currentStart, end);

            using var response = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var fs = new FileStream(partFile,
                existing > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.Read, 81920);

            var buffer = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                lock (_bytesLock) { info.DownloadedBytes += read; }
                UpdateSpeedAndETA(info);
                OnUpdate?.Invoke(info);
            }

            lock (_bytesLock) { info.CompletedParts++; }
        }

        private void UpdateSpeedAndETA(DownloadInfo info)
        {
            var now = DateTime.Now;
            var elapsed = (now - info.LastSpeedCalcTime).TotalSeconds;
            if (elapsed < 0.5) return;

            double bytesSince = info.DownloadedBytes - info.LastSpeedCalcBytes;
            info.Speed = bytesSince / elapsed;
            info.LastSpeedCalcTime = now;
            info.LastSpeedCalcBytes = info.DownloadedBytes;

            if (info.Speed > 0 && info.ContentLength > 0)
            {
                double remaining = info.ContentLength - info.DownloadedBytes;
                double secs = remaining / info.Speed;
                info.ETA = FormatTimeSpan(TimeSpan.FromSeconds(secs));
            }
        }

        // ── Local HTTP server for Chrome extension ─────────────────────

        public void StartApiServer(int port = 19530)
        {
            _apiCts = new CancellationTokenSource();
            _apiListener = new HttpListener();
            _apiListener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _apiListener.Start();

            Task.Run(() => ApiServerLoop(_apiCts.Token));
        }

        public void StopApiServer()
        {
            _apiCts?.Cancel();
            _apiListener?.Stop();
            _apiListener?.Close();
        }

        private async Task ApiServerLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var ctx = await _apiListener!.GetContextAsync().WaitAsync(ct);
                    _ = Task.Run(() => HandleApiRequest(ctx), ct);
                }
                catch (OperationCanceledException) { break; }
                catch { /* listener may have been stopped */ }
            }
        }

        private void HandleApiRequest(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var resp = ctx.Response;

            // CORS headers for Chrome extension
            resp.Headers.Add("Access-Control-Allow-Origin", "*");
            resp.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
            resp.Headers.Add("Access-Control-Allow-Headers", "Content-Type");

            if (req.HttpMethod == "OPTIONS")
            {
                resp.StatusCode = 200;
                resp.Close();
                return;
            }

            try
            {
                if (req.Url?.AbsolutePath == "/download" && req.HttpMethod == "POST")
                {
                    HandleDownloadRequest(ctx);
                }
                else if (req.Url?.AbsolutePath == "/status" && req.HttpMethod == "GET")
                {
                    HandleStatusRequest(ctx);
                }
                else if (req.Url?.AbsolutePath == "/pause" && req.HttpMethod == "POST")
                {
                    HandlePauseRequest(ctx);
                }
                else if (req.Url?.AbsolutePath == "/resume" && req.HttpMethod == "POST")
                {
                    HandleResumeRequest(ctx);
                }
                else if (req.Url?.AbsolutePath == "/cancel" && req.HttpMethod == "POST")
                {
                    HandleCancelRequest(ctx);
                }
                else
                {
                    SendJson(resp, 404, new { error = "Not found" });
                }
            }
            catch (Exception ex)
            {
                SendJson(resp, 500, new { error = ex.Message });
            }
        }

        private void HandleDownloadRequest(HttpListenerContext ctx)
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding))
                body = reader.ReadToEnd();

            var json = JsonDocument.Parse(body);
            string url = json.RootElement.GetProperty("url").GetString() ?? "";
            string? fileName = json.RootElement.TryGetProperty("filename", out var fn) ? fn.GetString() : null;

            if (string.IsNullOrWhiteSpace(url))
            {
                SendJson(ctx.Response, 400, new { error = "URL is required" });
                return;
            }

            string resolvedName = fileName ?? Path.GetFileName(new Uri(url).AbsolutePath);
            if (string.IsNullOrEmpty(resolvedName)) resolvedName = "download";

            string filePath = Path.Combine(DownloadDirectory, resolvedName);
            // Deduplicate filename
            int counter = 1;
            while (File.Exists(filePath))
            {
                string nameNoExt = Path.GetFileNameWithoutExtension(resolvedName);
                string ext = Path.GetExtension(resolvedName);
                filePath = Path.Combine(DownloadDirectory, $"{nameNoExt} ({counter}){ext}");
                counter++;
            }

            var info = new DownloadInfo
            {
                Url = url,
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                Category = "General",
                CreatedAt = DateTime.Now
            };

            StartDownload(info);

            SendJson(ctx.Response, 200, new
            {
                success = true,
                message = $"Download started: {info.FileName}",
                fileName = info.FileName
            });
        }

        private void HandleStatusRequest(HttpListenerContext ctx)
        {
            var downloads = new List<object>();
            foreach (var kvp in _activeDownloads)
            {
                var info = kvp.Value;
                downloads.Add(new
                {
                    url = info.Url,
                    fileName = info.FileName,
                    status = info.Status.ToString(),
                    progress = Math.Round(info.Progress, 1),
                    speed = Math.Round(info.Speed, 0),
                    downloaded = info.DownloadedBytes,
                    total = info.ContentLength,
                    eta = info.ETA
                });
            }

            SendJson(ctx.Response, 200, new { downloads, count = downloads.Count });
        }

        private void HandlePauseRequest(HttpListenerContext ctx)
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding))
                body = reader.ReadToEnd();

            var json = JsonDocument.Parse(body);
            string url = json.RootElement.GetProperty("url").GetString() ?? "";

            if (_activeDownloads.ContainsKey(url))
            {
                PauseDownload(url);
                SendJson(ctx.Response, 200, new { success = true, message = "Paused" });
            }
            else
            {
                SendJson(ctx.Response, 404, new { error = "Download not found" });
            }
        }

        private void HandleResumeRequest(HttpListenerContext ctx)
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding))
                body = reader.ReadToEnd();

            var json = JsonDocument.Parse(body);
            string url = json.RootElement.GetProperty("url").GetString() ?? "";

            if (_activeDownloads.TryGetValue(url, out var info) && info.Status == DownloadStatus.Paused)
            {
                ResumeDownload(url, info);
                SendJson(ctx.Response, 200, new { success = true, message = "Resumed" });
            }
            else
            {
                SendJson(ctx.Response, 404, new { error = "Download not found or not paused" });
            }
        }

        private void HandleCancelRequest(HttpListenerContext ctx)
        {
            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding))
                body = reader.ReadToEnd();

            var json = JsonDocument.Parse(body);
            string url = json.RootElement.GetProperty("url").GetString() ?? "";

            if (_activeDownloads.ContainsKey(url))
            {
                CancelDownload(url);
                SendJson(ctx.Response, 200, new { success = true, message = "Cancelled" });
            }
            else
            {
                SendJson(ctx.Response, 404, new { error = "Download not found" });
            }
        }

        private static void SendJson(HttpListenerResponse resp, int statusCode, object data)
        {
            resp.StatusCode = statusCode;
            resp.ContentType = "application/json";
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            var bytes = Encoding.UTF8.GetBytes(json);
            resp.ContentLength64 = bytes.Length;
            resp.OutputStream.Write(bytes, 0, bytes.Length);
            resp.Close();
        }

        // ── Helpers ─────────────────────────────────────────────────────

        private static string FormatTimeSpan(TimeSpan ts)
        {
            if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
            if (ts.TotalMinutes >= 1) return $"{(int)ts.TotalMinutes}m {ts.Seconds}s";
            return $"{(int)ts.TotalSeconds}s";
        }
    }
}
