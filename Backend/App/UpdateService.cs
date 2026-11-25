using Serilog;
using Velopack;
using System.Text;
using System.Text.Json;
using Velopack.Sources;
using Segra.Backend.Shared;
using Segra.Backend.Recorder;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace Segra.Backend.App
{
    public static class UpdateService
    {
        public static UpdateInfo? LatestUpdateInfo { get; private set; } = null;

        // Fork 發布到 Taiyopen/Segra。官方安裝不會讀這個來源。
        private const string UpdateRepository = "Taiyopen/Segra";
        public static GithubSource Source = new($"https://github.com/{UpdateRepository}", null, false);
        public static GithubSource BetaSource = new($"https://github.com/{UpdateRepository}", null, true);
        public static UpdateManager UpdateManager { get; private set; } = new(Source);

        // Falls back to the assembly version when Velopack has no metadata (dev builds, Flatpak).
        public static NuGet.Versioning.SemanticVersion GetCurrentVersion()
        {
            string? version = UpdateManager.CurrentVersion?.ToString()
                ?? System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);

            if (!string.IsNullOrEmpty(version) &&
                NuGet.Versioning.SemanticVersion.TryParse(version, out var parsed))
            {
                return parsed;
            }

            // Neither source produced a version; treat it as a dev build so nothing is filtered out.
            Log.Warning("No Velopack or assembly version available; assuming a development build");
            return new NuGet.Versioning.SemanticVersion(9, 9, 9);
        }

        // Serializes Velopack operations that share the on-disk .velopack_lock.
        private static readonly SemaphoreSlim _updateGate = new(1, 1);

        // Automatic checks run at most this often. Manual checks and startup pass forceCheck=true to bypass.
        private static readonly TimeSpan UpdateCheckCacheTtl = TimeSpan.FromHours(6);
        // How often the periodic check wakes to see whether a check is due
        private static readonly TimeSpan PeriodicCheckInterval = TimeSpan.FromMinutes(10);
        private static bool _updateDownloaded;
        private static DateTime _lastUpdateCheckUtc = DateTime.MinValue;
        private static DateTime _lastReleaseNotesFetchUtc = DateTime.MinValue;
        private static List<object>? _cachedReleaseNotesList = null;
        private static readonly object _updateProgressLock = new();
        private static object? _currentUpdateProgress = null;

        // Passed on restart after an automatic install so the app comes back in the tray.
        public const string RestartMinimizedArg = "--restart-minimized";

        // Polls for an idle moment to install a downloaded update.
        private static readonly TimeSpan AutoInstallPollInterval = TimeSpan.FromMinutes(1);
        private static System.Threading.Timer? _autoInstallTimer;
        private static int _autoInstallStarted;

        private static object SetCurrentUpdateProgress(string version, int progress, string status, string message)
        {
            var updateProgress = new
            {
                version,
                progress,
                status,
                message
            };

            lock (_updateProgressLock)
            {
                _currentUpdateProgress = updateProgress;
            }

            return updateProgress;
        }

        public static async Task SendCurrentUpdateProgressToFrontend()
        {
            object? updateProgress;
            lock (_updateProgressLock)
            {
                updateProgress = _currentUpdateProgress;
            }

            if (updateProgress != null)
            {
                await MessageService.SendFrontendMessage("UpdateProgress", updateProgress);
            }
        }

        /// <summary>
        /// While the app runs, checks for updates every <see cref="UpdateCheckCacheTtl"/>. Waits while a game records
        /// (the download is large) and stops once an update is downloaded; the desktop replay buffer doesn't count.
        /// </summary>
        public static void StartPeriodicUpdateChecks()
        {
            _ = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(PeriodicCheckInterval);
                while (await timer.WaitForNextTickAsync())
                {
                    if (_updateDownloaded || IsAnySlotRecording())
                        continue;
                    await UpdateAppIfNecessary();
                }
            });
        }

        private static bool IsAnySlotRecording()
        {
            var state = Core.Models.AppState.Instance;
            for (int slot = 0; slot < Core.Models.RecordingSlots.Max; slot++)
            {
                if (state.GetRecording(slot) != null || state.GetPreRecording(slot) != null)
                    return true;
            }
            return false;
        }

        public static async Task<bool> UpdateAppIfNecessary(bool forceCheck = false)
        {
            if (!forceCheck && DateTime.UtcNow - _lastUpdateCheckUtc < UpdateCheckCacheTtl)
            {
                Log.Information($"Skipping update check: cached result from {_lastUpdateCheckUtc:O} is still valid (TTL {UpdateCheckCacheTtl.TotalHours}h)");
                return false;
            }

            DateTime waitStartedUtc = DateTime.UtcNow;
            await _updateGate.WaitAsync();
            try
            {
                // Reuse the result if another check finished while we were waiting on the gate.
                if (_lastUpdateCheckUtc >= waitStartedUtc)
                {
                    Log.Information("Skipping update check: another check completed while waiting for the update lock");
                    return false;
                }

                Core.Models.AppState.Instance.IsCheckingForUpdates = true;

                bool useBetaChannel = Core.Models.Settings.Instance.ReceiveBetaUpdates;
                if (useBetaChannel)
                {
                    UpdateManager = new UpdateManager(BetaSource);
                    Log.Information("Using beta update channel");
                }
                else
                {
                    UpdateManager = new UpdateManager(Source);
                    Log.Information("Using stable update channel");
                }

                if (!UpdateManager.IsInstalled)
                {
                    Log.Information("Skipping update check: app is not installed (running from dev/portable build)");
                    Core.Models.AppState.Instance.IsCheckingForUpdates = false;
                    return false;
                }

                Log.Information("Checking if update is necessary");
                UpdateInfo? newVersion = await UpdateManager.CheckForUpdatesAsync();
                _lastUpdateCheckUtc = DateTime.UtcNow;

                Core.Models.AppState.Instance.IsCheckingForUpdates = false;

                if (newVersion == null)
                {
                    Log.Information("No update available");
                    return false;
                }

                LatestUpdateInfo = newVersion;

                // Fetch latest release notes immediately so the UI has fresh data while showing the update
                _ = Task.Run(() => GetReleaseNotes(forceCheck: true));

                string targetVersion = newVersion.TargetFullRelease.Version.ToString();

                // Notify frontend that update download is starting
                await SendUpdateProgressToFrontend(
                    version: targetVersion,
                    progress: 0,
                    status: "downloading",
                    message: $"開始下載 {targetVersion} 版…");

                // Download and apply the update with progress reporting
                Log.Information($"Installing update to version {targetVersion}");
                await UpdateManager.DownloadUpdatesAsync(
                    newVersion,
                    progress => SendUpdateProgressToFrontend(targetVersion, progress)
                );

                _updateDownloaded = true;

                // Notify frontend that update is ready to install
                await SendUpdateProgressToFrontend(
                    version: targetVersion,
                    progress: 100,
                    status: "ready",
                    message: $"{targetVersion} 版已下載好，可以安裝");

                StartAutoInstallTimer();

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error during update check/installation");
                Core.Models.AppState.Instance.IsCheckingForUpdates = false;
                return false;
            }
            finally
            {
                _updateGate.Release();
            }
        }

        private static void StartAutoInstallTimer()
        {
            if (_autoInstallTimer != null)
                return;

            _autoInstallTimer = new System.Threading.Timer(_ => TryAutoInstallUpdate(), null, TimeSpan.Zero, AutoInstallPollInterval);
        }

        // Idle means the restart is invisible and loses nothing: no slot recording or finishing, the always-on
        // replay buffer off, no clip, upload, import, compression or migration running, no VRChat VVMW clip
        // waiting for its session, and both the main and the monitoring window closed.
        private static bool IsIdleForAutoInstall()
        {
            return Core.Models.AppState.Instance.HasLoadedObs
                && OBSService.IsRecorderIdle()
                && Program.Window == null
                && Program.MonitoringWindow == null
                && !BackgroundWork.IsBusy
                && !MigrationService.IsRunning
                && !Games.VrChat.VrChatVvmwIntegration.HasDeferredClips;
        }

        private static void TryAutoInstallUpdate()
        {
            try
            {
                if (LatestUpdateInfo == null || !IsIdleForAutoInstall())
                    return;

                if (Interlocked.Exchange(ref _autoInstallStarted, 1) == 1)
                    return;

                _autoInstallTimer?.Dispose();
                _autoInstallTimer = null;

                Log.Information($"Installing update to version {LatestUpdateInfo.TargetFullRelease.Version} automatically while idle; Segra will restart in the tray");
                _ = ApplyUpdate(restartMinimized: true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Automatic update install failed");
            }
        }

        /// <summary>
        /// Stops every recording slot so OBS finalizes the files, then shuts OBS down to unload
        /// graphics-hook64.dll from game processes. ApplyUpdatesAndRestart kills the process
        /// immediately, bypassing Program.Shutdown(), so every update path must call this first.
        /// </summary>
        private static async Task StopRecordingAndShutDownObsAsync()
        {
            // Mirrors Program.cs's shutdown path
            if (Core.Models.AppState.Instance.Recording != null || Core.Models.AppState.Instance.PreRecording != null)
            {
                Log.Information("Active recording detected while applying update; stopping it first.");
                try
                {
                    await OBSService.StopRecording();
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Error stopping recording before applying update");
                }
            }

            OBSService.Shutdown();
        }

        public static async Task ApplyUpdate(bool restartMinimized = false)
        {
            Log.Information("Applying update");
            if (UpdateManager == null || LatestUpdateInfo == null)
            {
                Log.Warning("UpdateManager or LatestUpdateInfo is null, cannot apply update");
                return;
            }

            string targetVersion = LatestUpdateInfo.TargetFullRelease.Version.ToString();
            await SendUpdateProgressToFrontend(
                version: targetVersion,
                progress: 100,
                status: "installing",
                message: "正在停止錄影並關閉錄影元件，完成後會自動關閉並安裝");

            try
            {
                await StopRecordingAndShutDownObsAsync();

                // Auto updates come back in the tray
                string[]? restartArgs = restartMinimized ? [RestartMinimizedArg] : null;
                UpdateManager.ApplyUpdatesAndRestart(LatestUpdateInfo, restartArgs);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error applying update");
                await SendUpdateProgressToFrontend(
                    version: targetVersion,
                    progress: 100,
                    status: "error",
                    message: "安裝更新失敗，請重新開啟 Segra 再試一次");
            }
        }

        private static async Task SendUpdateProgressToFrontend(string version, int progress, string status, string message)
        {
            object updateProgress = SetCurrentUpdateProgress(version, progress, status, message);
            await MessageService.SendFrontendMessage("UpdateProgress", updateProgress);
        }

        // Helper method to send progress updates to the frontend
        public static async void SendUpdateProgressToFrontend(string version, int progress)
        {
            try
            {
                string status = progress < 100 ? "downloading" : "downloaded";
                string message = progress < 100
                    ? $"下載更新中：{progress}%"
                    : "下載完成，準備安裝";

                await SendUpdateProgressToFrontend(version, progress, status, message);

                Log.Information($"Update progress: {progress}%");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error sending update progress to frontend");
            }
        }

        public static async Task<bool> ForceReinstallCurrentVersionAsync(CancellationToken ct = default)
        {
            await _updateGate.WaitAsync(ct);
            try
            {
                Core.Models.AppState.Instance.IsCheckingForUpdates = true;

                bool useBetaChannel = Core.Models.Settings.Instance.ReceiveBetaUpdates;
                UpdateManager = new UpdateManager(useBetaChannel ? BetaSource : Source);
                var current = UpdateManager.CurrentVersion;

                if (current == null || UpdateManager == null)
                {
                    Log.Warning("Force reinstall aborted: not an installed build (no CurrentVersion).");
                    return false;
                }

                string? appId = UpdateManager.AppId;
                string channel = VelopackRuntimeInfo.SystemOs.GetOsShortName();

                var updateSource = useBetaChannel ? BetaSource : Source;

#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type
                var feed = await updateSource.GetReleaseFeed(
                    logger: null,
                    appId: appId,
                    channel: channel,
                    stagingId: null);
#pragma warning restore CS8625

                var target = feed.Assets
                    .Where(a => a.PackageId == appId)
                    .Where(a => a.Version == current)
                    .OrderByDescending(a => a.Type)
                    .FirstOrDefault();

                if (target == null)
                {
                    Log.Error($"Force reinstall failed: version {current} not found in feed '{channel}'.");
                    return false;
                }

                string targetVersion = target.Version.ToString();

                var updateInfo = new UpdateInfo(target, isDowngrade: false);

                await UpdateManager.DownloadUpdatesAsync(
                    updateInfo,
                    progress => SendUpdateProgressToFrontend(targetVersion, progress),
                    ct);

                LatestUpdateInfo = updateInfo;

                // A version change must not kill an active recording
                await StopRecordingAndShutDownObsAsync();

                Log.Information($"Applying force reinstall of {targetVersion}");
                UpdateManager.ApplyUpdatesAndRestart(updateInfo.TargetFullRelease);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Force reinstall failed");
                return false;
            }
            finally
            {
                Core.Models.AppState.Instance.IsCheckingForUpdates = false;
                _updateGate.Release();
            }
        }

        public static async Task GetReleaseNotes(bool forceCheck = false)
        {
            if (!forceCheck && _cachedReleaseNotesList != null && DateTime.UtcNow - _lastReleaseNotesFetchUtc < UpdateCheckCacheTtl)
            {
                Log.Information($"Using cached release notes from {_lastReleaseNotesFetchUtc:O} (TTL {UpdateCheckCacheTtl.TotalHours}h), resending to frontend");
                await MessageService.SendFrontendMessage("ReleaseNotes", new
                {
                    releaseNotesList = _cachedReleaseNotesList
                });
                return;
            }

            try
            {
                Log.Information("Getting release notes from GitHub API");

                NuGet.Versioning.SemanticVersion currentVersion = GetCurrentVersion();

                Log.Information($"Current version: {currentVersion}");

                using var httpClient = new HttpClient();
                httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.v3+json"));
                httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Segra", currentVersion.ToString()));

                // Fetch releases from GitHub API
                var response = await httpClient.GetAsync($"https://api.github.com/repos/{UpdateRepository}/releases");
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var releases = JsonSerializer.Deserialize<List<GitHubRelease>>(content, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (releases == null || !releases.Any())
                {
                    Log.Information("No releases found on GitHub");
                    return;
                }

                var releaseNotesList = new List<object>();
                bool includeBeta = Core.Models.Settings.Instance.ReceiveBetaUpdates;

                foreach (var release in releases)
                {
                    if (!includeBeta && release.Prerelease)
                    {
                        continue;
                    }

                    // Try to parse the tag name as a version
                    string versionString = release.TagName;
                    if (versionString.StartsWith("v") || versionString.StartsWith("V"))
                    {
                        versionString = versionString.Substring(1);
                    }

                    // Skip releases whose tag is not a parseable version. Prerelease tags
                    // (release candidate / beta) are validated on their base version.
                    string versionToValidate = versionString.Contains("-rc.") || versionString.Contains("-beta.")
                        ? versionString.Split('-')[0]
                        : versionString;
                    if (!NuGet.Versioning.SemanticVersion.TryParse(versionToValidate, out _))
                    {
                        Log.Warning($"Could not parse version from tag: {release.TagName}");
                        continue;
                    }

                    string releaseNotes = !string.IsNullOrEmpty(release.Body)
                        ? release.Body
                        : $"{versionString} 版沒有更新說明";

                    string base64Markdown = Convert.ToBase64String(Encoding.UTF8.GetBytes(releaseNotes));

                    releaseNotesList.Add(new
                    {
                        version = versionString,
                        base64Markdown,
                        releaseDate = release.PublishedAt
                    });

                    // Limit to 20 releases (80 if beta is enabled)
                    if (releaseNotesList.Count >= (includeBeta ? 80 : 20))
                    {
                        break;
                    }
                }

                // Send release notes to frontend
                _ = MessageService.SendFrontendMessage("ReleaseNotes", new
                {
                    releaseNotesList
                });

                _cachedReleaseNotesList = releaseNotesList;
                _lastReleaseNotesFetchUtc = DateTime.UtcNow;
                Log.Information($"Sent {releaseNotesList.Count} release notes to frontend");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error getting release notes from GitHub API");
            }
        }

        // GitHub releases API response. Only the fields consumed by GetReleaseNotes are modelled;
        // deserialization is case-insensitive and ignores the remaining JSON fields.
        private class GitHubRelease
        {
            [JsonPropertyName("tag_name")]
            public required string TagName { get; set; }

            public bool Prerelease { get; set; }
            public string? Body { get; set; }

            [JsonPropertyName("published_at")]
            public DateTime? PublishedAt { get; set; }
        }
    }
}
