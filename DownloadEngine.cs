using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PyIDM
{
    public enum DownloadStatus
    {
        Pending,
        Downloading,
        Paused,
        Completed,
        Failed,
        Queued
    }

    public class DownloadInfo
    {
        public string Url { get; set; } = "";
        public string FileName { get; set; } = "";
        public string FilePath { get; set; } = "";
        public long FileSize { get; set; }
        public long Downloaded { get; set; }
        public DownloadStatus Status { get; set; } = DownloadStatus.Pending;
        public double Speed { get; set; }
        public double Progress { get; set; }
        public string ETA { get; set; } = "∞";
        public int Chunks { get; set; } = 1;
        public DateTime StartTime { get; set; }
        public string Category { get; set; } = "General";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public string ErrorMessage { get; set; } = "";
        public bool SupportsResume { get; set; } = true;
        public CancellationTokenSource? Cts { get; set; }
    }

    public class DownloadEngine
    {
        private readonly Dictionary<string, DownloadTask> _activeDownloads = new();
        private readonly object _lock = new();
        public int MaxThreads { get; set; } = 8;

        private static readonly HttpClient _client = new()
        {
            Timeout = TimeSpan.FromMinutes(30)
        };

        public event Action<DownloadInfo>? OnUpdate;

        public string StartDownload(DownloadInfo info)
        {
            var cts = new CancellationTokenSource();
            info.Cts = cts;

            var task = new DownloadTask(info, cts, MaxThreads, OnUpdate);
            lock (_lock)
            {
                _activeDownloads[info.Url] = task;
            }
            task.Start();
            return info.Url;
        }

        public void PauseDownload(string url)
        {
            lock (_lock)
            {
                if (_activeDownloads.TryGetValue(url, out var task))
                    task.Pause();
            }
        }

        public void ResumeDownload(string url, DownloadInfo info)
        {
            lock (_lock)
            {
                if (_activeDownloads.TryGetValue(url, out var task))
                {
                    task.Pause();
                    _activeDownloads.Remove(url);
                }
            }

            var cts = new CancellationTokenSource();
            info.Cts = cts;
            var newTask = new DownloadTask(info, cts, MaxThreads, OnUpdate);
            lock (_lock)
            {
                _activeDownloads[url] = newTask;
            }
            newTask.Start();
        }

        public void CancelDownload(string url)
        {
            lock (_lock)
            {
                if (_activeDownloads.TryGetValue(url, out var task))
                {
                    task.Cancel();
                    _activeDownloads.Remove(url);
                }
            }
        }

        public bool IsDownloading(string url)
        {
            lock (_lock)
            {
                return _activeDownloads.ContainsKey(url);
            }
        }
    }

    public class DownloadTask
    {
        private readonly DownloadInfo _info;
        private readonly CancellationTokenSource _cts;
        private readonly int _maxThreads;
        private readonly Action<DownloadInfo>? _onUpdate;
        private readonly SemaphoreSlim _updateThrottle = new(1, 1);
        private Task? _task;

        private static readonly HttpClient _http = new()
        {
            Timeout = TimeSpan.FromMinutes(30)
        };

        public DownloadTask(DownloadInfo info, CancellationTokenSource cts, int maxThreads, Action<DownloadInfo>? onUpdate)
        {
            _info = info;
            _cts = cts;
            _maxThreads = maxThreads;
            _onUpdate = onUpdate;
        }

        public void Start()
        {
            _task = Task.Run(() => DownloadAsync());
        }

        public void Pause()
        {
            _info.Status = DownloadStatus.Paused;
            _cts.Cancel();
        }

        public void Cancel()
        {
            _info.Status = DownloadStatus.Failed;
            _cts.Cancel();
        }

        private async Task DownloadAsync()
        {
            try
            {
                _info.StartTime = DateTime.Now;
                _info.Status = DownloadStatus.Downloading;
                NotifyUpdate();

                var request = new HttpRequestMessage(HttpMethod.Head, _info.Url);
                request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
                var headResp = await _http.SendAsync(request, _cts.Token);

                if (headResp.Content.Headers.ContentLength.HasValue)
                    _info.FileSize = headResp.Content.Headers.ContentLength.Value;

                if (headResp.Content.Headers.ContentDisposition?.FileName != null && string.IsNullOrEmpty(_info.FileName))
                    _info.FileName = headResp.Content.Headers.ContentDisposition.FileName.Trim('"');

                if (string.IsNullOrEmpty(_info.FileName))
                {
                    var uri = new Uri(_info.Url);
                    _info.FileName = Path.GetFileName(uri.LocalPath);
                    if (string.IsNullOrEmpty(_info.FileName))
                        _info.FileName = "download";
                }

                string downloadDir = string.IsNullOrEmpty(_info.FilePath)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                    : Path.GetDirectoryName(_info.FilePath)!;

                Directory.CreateDirectory(downloadDir);
                _info.FilePath = Path.Combine(downloadDir, _info.FileName);

                bool acceptRanges = headResp.Headers.Contains("Accept-Ranges") &&
                                    headResp.Headers.GetValues("Accept-Ranges").Contains("bytes");

                if (acceptRanges && _info.FileSize > 0 && _info.SupportsResume)
                    await MultiThreadDownloadAsync();
                else
                    await SingleThreadDownloadAsync();

                if (_info.Status != DownloadStatus.Failed)
                {
                    _info.Status = DownloadStatus.Completed;
                    _info.Progress = 100;
                    _info.Speed = 0;
                    _info.ETA = "0s";
                    NotifyUpdate();
                }
            }
            catch (OperationCanceledException)
            {
                if (_info.Status != DownloadStatus.Paused && _info.Status != DownloadStatus.Failed)
                    _info.Status = DownloadStatus.Failed;
            }
            catch (Exception ex)
            {
                _info.Status = DownloadStatus.Failed;
                _info.ErrorMessage = ex.Message;
                NotifyUpdate();
            }
        }

        private async Task SingleThreadDownloadAsync()
        {
            long existing = 0;
            if (File.Exists(_info.FilePath))
            {
                existing = new FileInfo(_info.FilePath).Length;
                _info.Downloaded = existing;
            }

            if (existing >= _info.FileSize && _info.FileSize > 0)
                return;

            var request = new HttpRequestMessage(HttpMethod.Get, _info.Url);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");

            if (existing > 0 && _info.SupportsResume)
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existing, null);

            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
            response.EnsureSuccessStatusCode();

            if (existing > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent)
                _info.Downloaded = existing;

            using var stream = await response.Content.ReadAsStreamAsync(_cts.Token);
            using var fs = new FileStream(_info.FilePath, existing > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

            var buffer = new byte[8192];
            int bytesRead;

            while ((bytesRead = await stream.ReadAsync(buffer, _cts.Token)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, bytesRead), _cts.Token);
                _info.Downloaded += bytesRead;
                await ThrottledUpdateAsync();
            }
        }

        private async Task MultiThreadDownloadAsync()
        {
            long total = _info.FileSize;
            long existing = 0;

            if (File.Exists(_info.FilePath))
            {
                existing = new FileInfo(_info.FilePath).Length;
                _info.Downloaded = existing;
            }

            if (existing >= total)
                return;

            long remaining = total - existing;
            int threads = Math.Min(_maxThreads, Math.Max(1, (int)(remaining / (1024 * 1024))));
            threads = Math.Min(threads, _maxThreads);
            long segSize = remaining / threads;

            if (!File.Exists(_info.FilePath))
            {
                using var fs = File.Create(_info.FilePath);
                fs.SetLength(total);
            }

            var lockObj = new object();
            var tasks = new List<Task>();

            for (int i = 0; i < threads; i++)
            {
                long start = existing + i * segSize;
                long end = (i == threads - 1) ? total - 1 : existing + (i + 1) * segSize - 1;
                int idx = i;

                tasks.Add(Task.Run(async () =>
                {
                    await DownloadSegmentAsync(start, end, lockObj);
                }));
            }

            await Task.WhenAll(tasks);

            if (_info.Status == DownloadStatus.Failed)
                throw new Exception("One or more segments failed");
        }

        private async Task DownloadSegmentAsync(long start, long end, object lockObj)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Get, _info.Url);
                request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(start, end);

                var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
                response.EnsureSuccessStatusCode();

                using var stream = await response.Content.ReadAsStreamAsync(_cts.Token);
                var buffer = new byte[8192];

                long currentOffset = start;
                int bytesRead;

                while ((bytesRead = await stream.ReadAsync(buffer, _cts.Token)) > 0)
                {
                    lock (lockObj)
                    {
                        using var fs = new FileStream(_info.FilePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                        fs.Seek(currentOffset, SeekOrigin.Begin);
                        fs.Write(buffer, 0, bytesRead);
                    }

                    currentOffset += bytesRead;

                    long downloaded;
                    lock (lockObj)
                    {
                        _info.Downloaded += bytesRead;
                        downloaded = _info.Downloaded;
                    }

                    await ThrottledUpdateAsync();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                _info.Status = DownloadStatus.Failed;
            }
        }

        private async Task ThrottledUpdateAsync()
        {
            if (await _updateThrottle.WaitAsync(0))
            {
                try
                {
                    var elapsed = (DateTime.Now - _info.StartTime).TotalSeconds;
                    if (elapsed > 0)
                        _info.Speed = _info.Downloaded / elapsed;

                    if (_info.FileSize > 0)
                    {
                        _info.Progress = Math.Min(100.0, (_info.Downloaded * 100.0) / _info.FileSize);
                        long remaining = _info.FileSize - _info.Downloaded;

                        if (_info.Speed > 0)
                        {
                            double secs = remaining / _info.Speed;
                            if (secs < 60)
                                _info.ETA = $"{(int)secs}s";
                            else if (secs < 3600)
                                _info.ETA = $"{(int)(secs / 60)}m {(int)(secs % 60)}s";
                            else
                                _info.ETA = $"{(int)(secs / 3600)}h {((int)(secs % 3600) / 60)}m";
                        }
                    }

                    NotifyUpdate();
                }
                finally
                {
                    _updateThrottle.Release();
                }
            }
        }

        private void NotifyUpdate()
        {
            try { _onUpdate?.Invoke(_info); } catch { }
        }
    }
}
