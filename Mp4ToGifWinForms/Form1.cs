using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;

namespace Mp4ToGifWinForms;

public partial class Form1 : Form
{
    private const string FfmpegDownloadUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    private const int ParallelChunkCount = 6;
    private const int StreamBufferSize = 131072; // 128 KB

    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxConnectionsPerServer = 16,
        AutomaticDecompression = DecompressionMethods.None
    });

  
    private string FfmpegExePath => Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");

    private sealed record RangeProbeResult(bool SupportsRanges, long? TotalBytes, byte[]? InitialFirstByte);

    public Form1()
    {
        Text = "MP4 to GIF Converter (FFmpeg)";
        Size = new Size(560, 285);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        InitializeComponent();
        BuildControls();

        Load += (_, _) =>
        {
            _cmbQuality.Items.AddRange(
            [
                "Low (Small File)",
                "Medium (Balanced)",
                "High (Sharp & Smooth)",
                "Extra High (4fbs)",
                "Extra High (15fbs)"
            ]);
            _cmbQuality.SelectedIndex = 1;
            UpdateConvertButtonState();
        };

        Shown += Form1_Shown;
    }

    private async void Form1_Shown(object? sender, EventArgs e)
    {
        if (File.Exists(FfmpegExePath))
        {
            _lblStatus.Text = "Ready (ffmpeg.exe found in app folder).";
            UpdateConvertButtonState();
            return;
        }

        UpdateConvertButtonState();

        DialogResult choice = MessageBox.Show(
            this,
            "ffmpeg.exe was not found in the application folder.\n\nWould you like to download FFmpeg now?",
            "FFmpeg Required",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (choice != DialogResult.Yes)
        {
            _lblStatus.Text = "ffmpeg.exe missing. Place ffmpeg.exe in the app folder to convert videos.";
            return;
        }

        await DownloadAndInstallFfmpegAsync();
    }

    private async Task DownloadAndInstallFfmpegAsync()
    {
        SetUiBusy(true, "Checking server range support & file size...", showProgress: true, marquee: true);

        string tempDir = Path.Combine(Path.GetTempPath(), "Mp4ToGif_FFmpeg_" + Guid.NewGuid().ToString("N"));
        string archivePath = Path.Combine(tempDir, "ffmpeg_download.zip");
        Directory.CreateDirectory(tempDir);

        try
        {
            RangeProbeResult probe = await ProbeRangeSupportAsync(FfmpegDownloadUrl);
            long finalDownloadedBytes;

            if (probe.SupportsRanges && probe.TotalBytes is > 1)
            {
                string initialMsg = $"Downloading FFmpeg ({FormatBytes(probe.TotalBytes.Value)}) via {ParallelChunkCount} connections...";
                SetUiBusy(true, initialMsg, showProgress: true, marquee: false, progressValue: 0);

                finalDownloadedBytes = await DownloadParallelRangesAsync(
                    FfmpegDownloadUrl,
                    archivePath,
                    probe.TotalBytes.Value,
                    probe.InitialFirstByte);
            }
            else
            {
                string fallbackMsg = probe.TotalBytes is > 0
                    ? $"Downloading FFmpeg ({FormatBytes(probe.TotalBytes.Value)}) via curl (single stream)..."
                    : "Downloading FFmpeg via curl (single stream)...";

                SetUiBusy(true, fallbackMsg, showProgress: true, marquee: !probe.TotalBytes.HasValue, progressValue: 0);

                string curlArgs = $"-L --fail --silent --show-error \"{FfmpegDownloadUrl}\" -o \"{archivePath}\"";
                var curlResult = await RunCurlWithByteProgressAsync(curlArgs, archivePath, probe.TotalBytes);

                if (curlResult.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        $"curl exited with code {curlResult.ExitCode}: {GetLastLines(curlResult.StandardError, 5)}");
                }

                finalDownloadedBytes = GetFileLengthSafe(archivePath);
            }

            string totalLabel = probe.TotalBytes is > 0
                ? FormatBytes(probe.TotalBytes.Value)
                : FormatBytes(finalDownloadedBytes);

            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Value = 100;
            _lblStatus.Text = $"Downloaded {FormatBytes(finalDownloadedBytes)} / {totalLabel} (100%). Extracting ffmpeg.exe...";

            string extractDir = Path.Combine(tempDir, "extracted");
            ZipFile.ExtractToDirectory(archivePath, extractDir, overwriteFiles: true);

            string? extractedExe = Directory
                .GetFiles(extractDir, "ffmpeg.exe", SearchOption.AllDirectories)
                .FirstOrDefault();

            if (string.IsNullOrEmpty(extractedExe))
            {
                throw new FileNotFoundException("ffmpeg.exe was not found inside the downloaded archive.");
            }

            File.Copy(extractedExe, FfmpegExePath, overwrite: true);

            SetUiBusy(false, $"Ready ({FormatBytes(finalDownloadedBytes)} downloaded; ffmpeg.exe installed).", showProgress: false);
            MessageBox.Show(
                this,
                "ffmpeg.exe has been downloaded and placed in the application folder.",
                "Download Complete",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            SetUiBusy(false, "FFmpeg download failed.", showProgress: false);
            MessageBox.Show(
                this,
                $"Could not download or extract FFmpeg.\n\n{ex.Message}",
                "Download Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch
            {
                // Ignore temp cleanup issues
            }

            UpdateConvertButtonState();
        }
    }

    private static async Task<RangeProbeResult> ProbeRangeSupportAsync(string url)
    {
        try
        {
            using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, url);
            rangeRequest.Headers.Range = new RangeHeaderValue(0, 0);

            using var rangeResponse = await SharedHttpClient.SendAsync(
                rangeRequest,
                HttpCompletionOption.ResponseHeadersRead);

            if (rangeResponse.StatusCode == HttpStatusCode.PartialContent)
            {
                long? totalFromContentRange = rangeResponse.Content.Headers.ContentRange?.Length;
                long? totalLen = totalFromContentRange;

                byte[]? firstByte = null;
                byte[] rawBytes = await rangeResponse.Content.ReadAsByteArrayAsync();
                if (rawBytes.Length == 1)
                {
                    firstByte = rawBytes;
                }

                if (totalLen is > 0)
                {
                    return new RangeProbeResult(true, totalLen.Value, firstByte);
                }
            }

            // If server returned 200 OK instead of 206, try to still read Content-Length for progress display
            long? contentLength = rangeResponse.Content.Headers.ContentLength;
            if (contentLength is null or <= 0)
            {
                using var headRequest = new HttpRequestMessage(HttpMethod.Head, url);
                using var headResponse = await SharedHttpClient.SendAsync(
                    headRequest,
                    HttpCompletionOption.ResponseHeadersRead);
                contentLength = headResponse.Content.Headers.ContentLength;
            }

            return new RangeProbeResult(false, contentLength is > 0 ? contentLength : null, null);
        }
        catch
        {
            return new RangeProbeResult(false, null, null);
        }
    }

    private async Task<long> DownloadParallelRangesAsync(
        string url,
        string destinationFilePath,
        long totalBytes,
        byte[]? initialFirstByte)
    {
        // Pre-allocate target file so parallel workers can write to non-overlapping offsets safely
        await using (var preallocStream = new FileStream(
            destinationFilePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.ReadWrite,
            bufferSize: 4096,
            useAsync: true))
        {
            preallocStream.SetLength(totalBytes);
        }

        long downloadedBytes = 0;

        // If we already fetched byte 0 during the probe, write it now
        if (initialFirstByte is { Length: 1 })
        {
            using var handle = File.OpenHandle(destinationFilePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            await RandomAccess.WriteAsync(handle, initialFirstByte, 0);
            Interlocked.Add(ref downloadedBytes, 1);
        }

        long startOffset = initialFirstByte is { Length: 1 } ? 1 : 0;
        long remainingToFetch = totalBytes - startOffset;
        int effectiveChunks = (int)Math.Min(ParallelChunkCount, Math.Max(1, remainingToFetch));
        long baseChunkSize = remainingToFetch / effectiveChunks;
        long remainder = remainingToFetch % effectiveChunks;

        var ranges = new List<(long Start, long End)>(effectiveChunks);
        long cursor = startOffset;

        for (int i = 0; i < effectiveChunks; i++)
        {
            long size = baseChunkSize + (i < remainder ? 1 : 0);
            if (size <= 0) continue;

            long end = cursor + size - 1;
            ranges.Add((cursor, end));
            cursor = end + 1;
        }

        using var progressCts = new CancellationTokenSource();
        Task progressTask = MonitorParallelProgressAsync(
            () => Interlocked.Read(ref downloadedBytes),
            totalBytes,
            progressCts.Token);

        try
        {
            var chunkTasks = ranges.Select(range => DownloadSingleRangeAsync(
                url,
                destinationFilePath,
                range.Start,
                range.End,
                bytes => Interlocked.Add(ref downloadedBytes, bytes)));

            await Task.WhenAll(chunkTasks);
        }
        finally
        {
            await progressCts.CancelAsync();
            try
            {
                await progressTask;
            }
            catch (OperationCanceledException)
            {
                // Expected on cancellation
            }
        }

        long finalBytes = Interlocked.Read(ref downloadedBytes);
        UpdateDownloadProgressUi(finalBytes, totalBytes, 0);
        return finalBytes;
    }

    private static async Task DownloadSingleRangeAsync(
        string url,
        string destinationFilePath,
        long startByte,
        long endByte,
        Action<long> onBytesRead)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(startByte, endByte);

        using var response = await SharedHttpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead);

        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new HttpRequestException(
                $"Server did not honor byte range {startByte}-{endByte} (status {(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        await using Stream contentStream = await response.Content.ReadAsStreamAsync();
        using var fileHandle = File.OpenHandle(destinationFilePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        byte[] buffer = new byte[StreamBufferSize];
        long currentFileOffset = startByte;

        while (true)
        {
            int bytesRead = await contentStream.ReadAsync(buffer.AsMemory(0, buffer.Length));
            if (bytesRead <= 0)
            {
                break;
            }

            await RandomAccess.WriteAsync(fileHandle, buffer.AsMemory(0, bytesRead), currentFileOffset);
            currentFileOffset += bytesRead;
            onBytesRead(bytesRead);
        }
    }

    private async Task MonitorParallelProgressAsync(
        Func<long> getDownloadedBytes,
        long totalBytes,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        long previousBytes = getDownloadedBytes();
        double previousElapsedSec = 0;
        double smoothedBytesPerSec = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            long currentBytes = getDownloadedBytes();
            double elapsedSec = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
            double deltaSec = Math.Max(elapsedSec - previousElapsedSec, 0.05);
            double instantSpeed = Math.Max(0, (currentBytes - previousBytes) / deltaSec);

            if (instantSpeed > 0)
            {
                smoothedBytesPerSec = smoothedBytesPerSec == 0
                    ? instantSpeed
                    : (smoothedBytesPerSec * 0.7) + (instantSpeed * 0.3);
            }

            previousBytes = currentBytes;
            previousElapsedSec = elapsedSec;

            UpdateDownloadProgressUi(currentBytes, totalBytes, smoothedBytesPerSec);

            await Task.Delay(250, cancellationToken);
        }
    }

    private async Task<(int ExitCode, string StandardError)> RunCurlWithByteProgressAsync(
        string arguments,
        string destinationFilePath,
        long? totalBytes)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "curl.exe",
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        using var process = new Process { StartInfo = psi };
        var stdErrBuilder = new StringBuilder();

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                stdErrBuilder.AppendLine(e.Data);
            }
        };

        process.Start();
        process.BeginErrorReadLine();
        Task readStdOutTask = process.StandardOutput.ReadToEndAsync();

        var stopwatch = Stopwatch.StartNew();
        long previousBytes = 0;
        double previousElapsedSec = 0;
        double smoothedBytesPerSec = 0;

        while (!process.HasExited)
        {
            long currentBytes = GetFileLengthSafe(destinationFilePath);
            double elapsedSec = Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001);
            double deltaSec = Math.Max(elapsedSec - previousElapsedSec, 0.05);
            double instantSpeed = Math.Max(0, (currentBytes - previousBytes) / deltaSec);

            if (instantSpeed > 0)
            {
                smoothedBytesPerSec = smoothedBytesPerSec == 0
                    ? instantSpeed
                    : (smoothedBytesPerSec * 0.7) + (instantSpeed * 0.3);
            }

            previousBytes = currentBytes;
            previousElapsedSec = elapsedSec;

            UpdateDownloadProgressUi(currentBytes, totalBytes, smoothedBytesPerSec);

            await Task.Delay(250);
        }

        await Task.WhenAll(process.WaitForExitAsync(), readStdOutTask);

        long finalBytes = GetFileLengthSafe(destinationFilePath);
        UpdateDownloadProgressUi(finalBytes, totalBytes, smoothedBytesPerSec);

        return (process.ExitCode, stdErrBuilder.ToString());
    }

    private void UpdateDownloadProgressUi(long downloadedBytes, long? totalBytes, double bytesPerSec)
    {
        if (IsDisposed) return;

        void Apply()
        {
            if (totalBytes is > 0)
            {
                double rawPercent = (downloadedBytes * 100.0) / totalBytes.Value;
                int clampedPercent = Math.Clamp((int)Math.Round(rawPercent), 0, 100);

                _progressBar.Style = ProgressBarStyle.Continuous;
                _progressBar.Value = clampedPercent;

                string etaText = bytesPerSec > 1024 && downloadedBytes < totalBytes.Value
                    ? FormatDuration(TimeSpan.FromSeconds((totalBytes.Value - downloadedBytes) / bytesPerSec))
                    : (downloadedBytes >= totalBytes.Value ? "00:00" : "Calculating...");

                string speedText = bytesPerSec > 0 ? $"{FormatBytes((long)bytesPerSec)}/s" : "--";

                _lblStatus.Text =
                    $"Downloaded: {FormatBytes(downloadedBytes)} / {FormatBytes(totalBytes.Value)} ({clampedPercent}%) " +
                    $"• Speed: {speedText} • ETA: {etaText}";
            }
            else
            {
                _progressBar.Style = ProgressBarStyle.Marquee;
                string speedText = bytesPerSec > 0 ? $" • Speed: {FormatBytes((long)bytesPerSec)}/s" : string.Empty;
                _lblStatus.Text = $"Downloaded: {FormatBytes(downloadedBytes)} (Total size unknown){speedText} • ETA: --";
            }
        }

        if (InvokeRequired)
        {
            BeginInvoke(Apply);
        }
        else
        {
            Apply();
        }
    }

    private static long GetFileLengthSafe(string path)
    {
        try
        {
            if (!File.Exists(path)) return 0;
            return new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        double value = Math.Max(0, bytes);
        int order = 0;

        while (value >= 1024 && order < suffixes.Length - 1)
        {
            order++;
            value /= 1024;
        }

        return order == 0
            ? $"{value:0} {suffixes[order]}"
            : $"{value.ToString("0.0", CultureInfo.InvariantCulture)} {suffixes[order]}";
    }

    //private static string FormatDuration(TimeSpan duration)
    //{
    //    if (duration.TotalHours >= 1)
    //    {
    //        return $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
    //    }

    //    return $"{duration.Minutes:00}:{duration.Seconds:00}";
    //}

    private void BuildControls()
    {
        _txtSource.ReadOnly = true;
        _txtDestination.ReadOnly = true;

        _btnBrowseSource.Text = "Browse...";
        _btnBrowseSource.Click += BtnBrowseSource_Click;


        _btnBrowseDest.Text = "Save As...";
        _btnBrowseDest.Click += BtnBrowseDest_Click;

        _cmbQuality.DropDownStyle = ComboBoxStyle.DropDownList;

        _btnConvert.Click += BtnConvert_Click;

        //_progressBar.SetBounds(16, 145, 514, 22);
        _progressBar.Minimum = 0;
        _progressBar.Maximum = 100;
        _progressBar.Value = 0;
        _progressBar.Visible = false;


       
    }

    private void BtnBrowseSource_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select an MP4 Video",
            Filter = "MP4 Video (*.mp4)|*.mp4|All Video Files (*.mp4;*.mkv;*.mov;*.avi)|*.mp4;*.mkv;*.mov;*.avi"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _txtSource.Text = dialog.FileName;

            if (string.IsNullOrWhiteSpace(_txtDestination.Text))
            {
                _txtDestination.Text = Path.ChangeExtension(dialog.FileName, ".gif");
            }
        }
    }

    private void BtnBrowseDest_Click(object? sender, EventArgs e)
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save GIF As",
            Filter = "GIF Image (*.gif)|*.gif",
            DefaultExt = "gif",
            FileName = string.IsNullOrWhiteSpace(_txtSource.Text)
                ? "output.gif"
                : Path.GetFileNameWithoutExtension(_txtSource.Text) + ".gif"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _txtDestination.Text = dialog.FileName;
        }
    }

   

private async void BtnConvert_Click(object? sender, EventArgs e)
{
        double volumeMultiplier = Convert.ToDouble(VoiceLevel.Value);
        int index = _cmbQuality.SelectedIndex;
       await Task.Run(async () =>
        {
            if (!File.Exists(FfmpegExePath))
            {
                MessageBox.Show(this, "ffmpeg.exe is missing from the application folder.", "Missing FFmpeg",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string inputPath = _txtSource.Text.Trim();
            string outputPath = _txtDestination.Text.Trim();

            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                MessageBox.Show(this, "Please select a valid source video file.", "Missing Source",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(outputPath))
            {
                MessageBox.Show(this, "Please select a destination MP4 path.", "Missing Destination",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!outputPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                outputPath += ".mp4";
                BeginInvoke(() => _txtDestination.Text = outputPath);
            }

            string arguments = "";
            string encodingArgs = "";
                encodingArgs = BuildVideoEncodingArgs(index);

                string audioArgs = BuildAudioArgs(volumeMultiplier);
                // -progress pipe:1 streams machine-readable progress on stdout; -nostats keeps stderr clean
                arguments = $"-y -nostats -progress pipe:1 -i \"{inputPath}\" {encodingArgs} {audioArgs} \"{outputPath}\"";
            SetUiBusy(true, "Preparing conversion...", showProgress: true);
            ResetProgressUi();

            try
            {
                var result = await RunFfmpegWithProgressAsync(FfmpegExePath, arguments, progress =>
                {
                    // Marshal UI updates back to the WinForms UI thread
                    if (IsDisposed || Disposing) return;
                    if (InvokeRequired)
                    {
                        BeginInvoke(() => UpdateConversionProgressUi(progress));
                    }
                    else
                    {
                        UpdateConversionProgressUi(progress);
                    }
                });

                if (result.ExitCode == 0)
                {
                    UpdateConversionProgressUi(new ConversionProgress(
                        Percent: 100,
                        Elapsed: result.Elapsed,
                        Remaining: TimeSpan.Zero));
                    SetUiBusy(false, $"Done! Saved to: {outputPath}", showProgress: false);
                    BeginInvoke(() => MessageBox.Show(this, "Video conversion completed successfully!", "Success",
                        MessageBoxButtons.OK, MessageBoxIcon.Information));
                }
                else
                {
                    SetUiBusy(false, "Conversion failed.", showProgress: false);
                    string errorTail = GetLastLines(result.StandardError, 6);
                    BeginInvoke(() => MessageBox.Show(this, $"FFmpeg exited with code {result.ExitCode}.\n\n{errorTail}",
                        "FFmpeg Error", MessageBoxButtons.OK, MessageBoxIcon.Error));
                }
            }
            catch (Exception ex)
            {
                SetUiBusy(false, "Error running FFmpeg.", showProgress: false);
                BeginInvoke(() => MessageBox.Show(this, $"Failed to run ffmpeg.exe.\n\nDetails: {ex.Message}",
                    "Execution Error", MessageBoxButtons.OK, MessageBoxIcon.Error));
            }
            finally
            {
                UpdateConvertButtonState();
            }
        });
}

private readonly record struct ConversionProgress(double Percent, TimeSpan Elapsed, TimeSpan? Remaining);

private readonly record struct FfmpegRunResult(int ExitCode, string StandardError, TimeSpan Elapsed);

private static async Task<FfmpegRunResult> RunFfmpegWithProgressAsync(
    string exePath,
    string arguments,
    Action<ConversionProgress> onProgress)
{
    var psi = new ProcessStartInfo
    {
        FileName = exePath,
        Arguments = arguments,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };

    using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
    var stderrBuilder = new StringBuilder();
    TimeSpan? totalDuration = null;
    var stopwatch = Stopwatch.StartNew();

    process.ErrorDataReceived += (_, args) =>
    {
        if (args.Data is null) return;
        stderrBuilder.AppendLine(args.Data);

        if (totalDuration is null)
        {
            totalDuration = TryParseDuration(args.Data);
        }
    };

    process.Start();
    process.BeginErrorReadLine();

    while (!process.StandardOutput.EndOfStream)
    {
        string? line = await process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
        if (line is null) break;

        if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
        {
            string rawVal = line["out_time_us=".Length..].Trim();
            if (long.TryParse(rawVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out long micros) && micros >= 0)
            {
                TimeSpan currentPos = TimeSpan.FromTicks(micros * 10); // 1 tick = 100 ns = 0.1 us
                TimeSpan elapsed = stopwatch.Elapsed;

                if (totalDuration.HasValue && totalDuration.Value.TotalSeconds > 0)
                {
                    double rawPercent = (currentPos.TotalSeconds / totalDuration.Value.TotalSeconds) * 100.0;
                    double percent = Math.Clamp(rawPercent, 0.0, 100.0);

                    TimeSpan? remaining = null;
                    if (percent >= 0.5 && percent < 100.0)
                    {
                        double totalEstimatedSec = elapsed.TotalSeconds * (100.0 / percent);
                        double remSec = Math.Max(0.0, totalEstimatedSec - elapsed.TotalSeconds);
                        remaining = TimeSpan.FromSeconds(remSec);
                    }
                    else if (percent >= 100.0)
                    {
                        remaining = TimeSpan.Zero;
                    }

                    onProgress(new ConversionProgress(percent, elapsed, remaining));
                }
                else
                {
                    onProgress(new ConversionProgress(0, elapsed, null));
                }
            }
        }
    }

    await process.WaitForExitAsync().ConfigureAwait(false);
    stopwatch.Stop();

    return new FfmpegRunResult(process.ExitCode, stderrBuilder.ToString(), stopwatch.Elapsed);
}

private static TimeSpan? TryParseDuration(string line)
{
    // Matches lines like: "  Duration: 00:02:34.56, start: 0.000000, bitrate: 1500 kb/s"
    var match = Regex.Match(line, @"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.CultureInvariant);
    if (!match.Success) return null;

    if (int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours) &&
        int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) &&
        double.TryParse(match.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
    {
        return TimeSpan.FromHours(hours) + TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
    }

    return null;
}

private void ResetProgressUi()
{
        // Replace control names (_progressBar, _lblProgressTime) with your form's actual controls
        BeginInvoke(() =>
        {
            _progressBar.Minimum = 0;
            _progressBar.Maximum = 100;
            _progressBar.Value = 0;
            _lblStatus.Text = "0% | Elapsed: 00:00 | Remaining: Calculating...";
        });
}

private void UpdateConversionProgressUi(ConversionProgress p)
{
        BeginInvoke(() =>
        {
            int barVal = Math.Clamp((int)Math.Round(p.Percent), _progressBar.Minimum, _progressBar.Maximum);
            _progressBar.Value = barVal;

            string elapsedStr = FormatDuration(p.Elapsed);
            string remainingStr = p.Remaining.HasValue ? FormatDuration(p.Remaining.Value) : "Calculating...";

            _lblStatus.Text = $"{p.Percent:0.0}% | Elapsed: {elapsedStr} | Remaining: {remainingStr}";
        });
}

private static string FormatDuration(TimeSpan ts)
{
    if (ts.TotalHours >= 1)
        return $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";
    return $"{ts.Minutes:00}:{ts.Seconds:00}";
}

    private static string BuildAudioArgs(double volumeMultiplier = 2.0, bool useAutoLeveling = true)
    {
        double clamped = Math.Clamp(volumeMultiplier, 0.0, 20.0);
        //Debug.WriteLine("volumeMultiplier: " + clamped);
        string vol = clamped.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        // Boosts gain, prevents harsh clipping with alimiter, and optionally levels quiet vs. loud parts
        string filter = useAutoLeveling
            ? $"volume={vol},dynaudnorm=f=150:g=15,alimiter=limit=0.95"
            : $"volume={vol},alimiter=limit=0.95";

        return $"-af \"{filter}\" -c:a aac -b:a 192k";
    }
    // Alternative: Normalize quiet audio without manual guesswork:
    // private static string BuildNormalizedAudioArgs() =>
    //     "-af \"loudnorm=I=-16:TP=-1.5:LRA=11\" -c:a aac -b:a 192k";

    private static string BuildVideoEncodingArgs(int qualityIndex) => qualityIndex switch
    {
        0 => "-vf \"scale=480:-2\" -c:v libx264 -crf 32 -preset fast -movflags +faststart",
        2 => "-vf \"scale=1280:-2\" -c:v libx264 -crf 26 -preset medium -movflags +faststart",
        3 => "-vf \"scale=1920:-2\" -c:v libx264 -crf 20 -preset slow -movflags +faststart",
        4 => "-c:v libx264 -crf 17 -preset slow -movflags +faststart",
        _ => "-c:v libx264 -crf 23 -preset medium -movflags +faststart"
    };
    private static async Task<(int ExitCode, string StandardError)> RunProcessAsync(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        using var process = new Process { StartInfo = psi };
        var stdErrBuilder = new StringBuilder();

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                stdErrBuilder.AppendLine(e.Data);
            }
        };

        process.Start();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        return (process.ExitCode, stdErrBuilder.ToString());
    }

    private void SetUiBusy(bool busy, string statusText, bool showProgress, bool marquee = false, int progressValue = 0)
    {
        BeginInvoke(() =>
        {
            _btnConvert.Enabled = !busy && File.Exists(FfmpegExePath);
            _btnBrowseSource.Enabled = !busy;
            _btnBrowseDest.Enabled = !busy;
            _cmbQuality.Enabled = !busy;
            _progressBar.Visible = showProgress;

            if (showProgress)
            {
                _progressBar.Style = marquee ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
                if (!marquee)
                {
                    _progressBar.Value = Math.Clamp(progressValue, 0, 100);
                }
            }

            //_lblStatus.Text = statusText;
        });
    }

    private void UpdateConvertButtonState()
    {
        BeginInvoke(() => _btnConvert.Enabled = File.Exists(FfmpegExePath));
    }

    private static string GetLastLines(string text, int lineCount)
    {
        if (string.IsNullOrWhiteSpace(text)) return "No error output captured.";
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(Environment.NewLine, lines.TakeLast(lineCount));
    }
}
