using System.Net.WebSockets;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Serilog;
using System.Diagnostics;
using Segra.Backend.Auth;
using Segra.Backend.Core;
using Segra.Backend.Core.Models;
using Segra.Backend.Games;
using Segra.Backend.Media;
using Segra.Backend.Platform;
using Segra.Backend.Recorder;
using Segra.Backend.Services;
using Segra.Backend.Shared;
using Segra.Backend.Windows.Input;
using Segra.Backend.Windows.Storage;

namespace Segra.Backend.App
{
    public static class MessageService
    {
        private static readonly HashSet<WebSocket> activeWebSockets = new();
        private static readonly object webSocketsLock = new();
        private static readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public static async Task HandleMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                Log.Information("Received empty message.");
                return;
            }

            // Handle heartbeat ping (plain string, not JSON)
            if (message == "ping")
            {
                await SendFrontendMessage("pong", new { });
                return;
            }

            Log.Information("Websocket message received: " + GeneralUtils.RedactSensitiveInfo(message));

            try
            {
                var jsonDoc = JsonDocument.Parse(message);
                var root = jsonDoc.RootElement;

                if (root.TryGetProperty("Method", out JsonElement methodElement))
                {
                    string? method = methodElement.GetString();

                    if (method == null)
                    {
                        Log.Warning("Received message with null method.");
                        return;
                    }

                    switch (method)
                    {
                        case "ToggleFullscreen":
                            if (root.TryGetProperty("Parameters", out var fsParams) &&
                                fsParams.TryGetProperty("enabled", out var enabledEl))
                            {
                                bool enabled = enabledEl.GetBoolean();
                                try
                                {
                                    Program.SetFullscreen(enabled);
                                }
                                catch (Exception ex)
                                {
                                    Log.Error(ex, "Failed to toggle fullscreen");
                                }
                            }
                            break;
                        case "SetMonitoringWindowLayout":
                            if (root.TryGetProperty("Parameters", out var monitoringParams))
                            {
                                bool monitoringOpen = false;
                                if (monitoringParams.TryGetProperty("enabled", out var monitoringEnabledEl))
                                    monitoringOpen = monitoringEnabledEl.GetBoolean();
                                else if (monitoringParams.TryGetProperty("Enabled", out var monitoringEnabledElPascal))
                                    monitoringOpen = monitoringEnabledElPascal.GetBoolean();

                                Log.Information("SetMonitoringWindowLayout: enabled={Enabled}", monitoringOpen);
                                try
                                {
                                    Program.ApplyMonitoringWindowLayout(monitoringOpen);
                                }
                                catch (Exception ex)
                                {
                                    Log.Error(ex, "Failed to apply monitoring window layout");
                                }
                            }
                            else
                            {
                                Log.Warning("SetMonitoringWindowLayout missing Parameters");
                            }
                            break;
                        case "BeginMonitoringWindowDrag":
                            Program.BeginMonitoringWindowDrag();
                            break;
                        case "SetAlwaysOnReplayBuffer":
                            // From the PiP window: a dedicated message so its possibly stale settings copy can't overwrite others
                            if (root.TryGetProperty("Parameters", out var alwaysOnParams)
                                && alwaysOnParams.TryGetProperty("enabled", out var alwaysOnEnabledEl))
                            {
                                bool alwaysOnEnabled = alwaysOnEnabledEl.GetBoolean();
                                Log.Information("SetAlwaysOnReplayBuffer: enabled={Enabled}", alwaysOnEnabled);
                                Settings.Instance.AlwaysOnReplayBuffer = alwaysOnEnabled;
                                SettingsService.SaveSettings();
                                await SendSettingsToFrontend("Always-on replay buffer toggled");
                            }
                            else
                            {
                                Log.Warning("SetAlwaysOnReplayBuffer missing Parameters.enabled");
                            }
                            break;
                        case "SetMonitoringWindowTopMost":
                            if (root.TryGetProperty("Parameters", out var topMostParams))
                            {
                                bool topMost = true;
                                if (topMostParams.TryGetProperty("enabled", out var topMostEl))
                                    topMost = topMostEl.GetBoolean();
                                else if (topMostParams.TryGetProperty("Enabled", out var topMostElPascal))
                                    topMost = topMostElPascal.GetBoolean();
                                Program.SetMonitoringWindowTopMost(topMost);
                            }
                            break;
                        case "MainWindowCommand":
                            if (root.TryGetProperty("Parameters", out var windowCommandParams) &&
                                windowCommandParams.TryGetProperty("action", out var windowActionEl))
                                Program.HandleMainWindowCommand(windowActionEl.GetString() ?? "");
                            break;
                        case "FitMonitoringWindowHeight":
                            if (root.TryGetProperty("Parameters", out var fitParams) &&
                                fitParams.TryGetProperty("heightRatio", out var heightRatioEl))
                                Program.FitMonitoringWindowHeight(heightRatioEl.GetDouble());
                            break;
                        case "CreateRecordingBookmark":
                            if (RecordingHotkeyActions.TryCreateBookmark())
                                await SendFrontendMessage("BookmarkCreated", new { });
                            break;
                        case "SaveReplayBufferFromUi":
                            RecordingHotkeyActions.TrySaveReplayBuffer();
                            break;
                        case "Login":
                            root.TryGetProperty("Parameters", out JsonElement loginParameterElement);
                            string accessToken = loginParameterElement.GetProperty("accessToken").GetString()!;
                            string refreshToken = loginParameterElement.GetProperty("refreshToken").GetString()!;
                            _ = Task.Run(() =>
                            {
                                AuthService.Login(accessToken, refreshToken);
                                UploadService.CheckStaleUploads();
                            });
                            break;
                        case "Logout":
                            _ = Task.Run(AuthService.Logout);
                            break;
                        case "LoginWithDiscord":
                            _ = Task.Run(DiscordLoginService.Begin);
                            break;
                        case "CancelDiscordLogin":
                            DiscordLoginService.Cancel();
                            break;
                        case "CancelClip":
                            if (root.TryGetProperty("Parameters", out var cancelClipParams) &&
                                cancelClipParams.TryGetProperty("id", out var clipId))
                            {
                                ClipService.CancelClip(clipId.GetInt32());
                            }
                            break;
                        case "CreateClip":
                            root.TryGetProperty("Parameters", out JsonElement clipParameterElement);
                            _ = Task.Run(() => HandleCreateClip(clipParameterElement));
                            break;
                        case "MergeContent":
                            root.TryGetProperty("Parameters", out JsonElement mergeParameterElement);
                            _ = Task.Run(() => HandleMergeContent(mergeParameterElement));
                            break;
                        case "CheckMerge":
                            root.TryGetProperty("Parameters", out JsonElement checkMergeParameterElement);
                            _ = Task.Run(() => HandleCheckMerge(checkMergeParameterElement));
                            break;
                        case "CreateAiClip":
                            root.TryGetProperty("Parameters", out JsonElement aiClipParameterElement);
                            _ = Task.Run(() => HandleCreateAiClip(aiClipParameterElement));
                            break;
                        case "CompressVideo":
                            root.TryGetProperty("Parameters", out JsonElement compressParameterElement);
                            _ = Task.Run(() => HandleCompressVideo(compressParameterElement));
                            break;
                        case "ApplyUpdate":
                            // Off the UI thread: stopping OBS takes seconds and would freeze the window.
                            _ = Task.Run(() => UpdateService.ApplyUpdate());
                            break;
                        case "CheckForUpdates":
                            Log.Information("CheckForUpdates command received.");
                            _ = Task.Run(() => UpdateService.UpdateAppIfNecessary(forceCheck: true));
                            break;
#if WINDOWS
                        case "InstallHevcExtension":
                            _ = Task.Run(Segra.Backend.Windows.Codecs.HevcExtensionInstaller.InstallAsync);
                            break;
#endif
                        case "DeleteContent":
                            root.TryGetProperty("Parameters", out JsonElement deleteContentParameterElement);
                            _ = Task.Run(() => HandleDeleteContent(deleteContentParameterElement));
                            break;
                        case "DeleteMultipleContent":
                            root.TryGetProperty("Parameters", out JsonElement deleteMultipleContentParameterElement);
                            _ = Task.Run(() => HandleDeleteMultipleContent(deleteMultipleContentParameterElement));
                            break;
                        case "MoveToPendingEdit":
                            root.TryGetProperty("Parameters", out JsonElement movePendingParameterElement);
                            _ = Task.Run(() => ContentService.HandleMoveToPendingEdit(movePendingParameterElement));
                            break;
                        case "MoveOutOfPendingEdit":
                            root.TryGetProperty("Parameters", out JsonElement moveOutPendingParameterElement);
                            _ = Task.Run(() => ContentService.HandleMoveOutOfPendingEdit(moveOutPendingParameterElement));
                            break;
                        case "MoveOutOfReadyToDelete":
                            root.TryGetProperty("Parameters", out JsonElement moveOutReadyToDeleteParameterElement);
                            _ = Task.Run(() => ContentService.HandleMoveOutOfReadyToDelete(moveOutReadyToDeleteParameterElement));
                            break;
                        case "UploadContent":
                            root.TryGetProperty("Parameters", out JsonElement uploadContentParameterElement);
                            _ = Task.Run(() => UploadService.HandleUploadContent(uploadContentParameterElement));
                            break;
                        case "CancelUpload":
                            if (root.TryGetProperty("Parameters", out var cancelUploadParams) &&
                                cancelUploadParams.TryGetProperty("fileName", out var uploadFileName))
                            {
                                UploadService.CancelUpload(uploadFileName.GetString()!);
                            }
                            break;
                        case "OpenFileLocation":
                            if (root.TryGetProperty("Parameters", out JsonElement openFileLocationParameterElement) &&
                                openFileLocationParameterElement.TryGetProperty("FilePath", out JsonElement filePathElement) &&
                                filePathElement.ValueKind == JsonValueKind.String)
                            {
                                PlatformServices.Dialogs.OpenFileLocation(filePathElement.GetString()!);
                            }
                            else
                            {
                                Log.Warning("FilePath parameter not found in OpenFileLocation message");
                            }
                            break;
                        case "CopyFileToClipboard":
                            root.TryGetProperty("Parameters", out JsonElement copyFileParams);
                            if (copyFileParams.TryGetProperty("FilePath", out JsonElement copyFilePath))
                            {
                                string clipboardFilePath = copyFilePath.GetString()!;
                                if (File.Exists(clipboardFilePath))
                                {
                                    PlatformServices.Dialogs.CopyFileToClipboard(clipboardFilePath);
                                }
                                else
                                {
                                    Log.Warning($"File not found for clipboard copy: {clipboardFilePath}");
                                }
                            }
                            break;
                        case "OpenInBrowser":
                            root.TryGetProperty("Parameters", out JsonElement openInBrowserParameterElement);
                            if (openInBrowserParameterElement.TryGetProperty("Url", out JsonElement urlElement))
                            {
                                string url = urlElement.GetString()!;
                                // Shell-executing the raw string would also launch local programs; only hand web URLs to the browser.
                                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? webUri) &&
                                    (webUri.Scheme == Uri.UriSchemeHttps || webUri.Scheme == Uri.UriSchemeHttp))
                                {
                                    Log.Information($"Opening URL in browser: {url}");
                                    PlatformServices.Dialogs.OpenUrl(webUri.AbsoluteUri);
                                }
                                else
                                {
                                    Log.Warning("Refused to open non-web URL: {Url}", url);
                                }
                            }
                            else
                            {
                                Log.Error("URL parameter not found in OpenInBrowser message");
                            }
                            break;
                        case "OpenLogsLocation":
                            _ = Task.Run(() => DiagnosticsService.LogSnapshot());
                            string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Segra");
                            string? logFilePath = Directory.GetFiles(logDir, "*.log").FirstOrDefault();
                            if (!string.IsNullOrEmpty(logFilePath))
                            {
                                PlatformServices.Dialogs.OpenFileLocation(logFilePath);
                            }
                            else
                            {
                                Log.Warning("No log files found in the Segra directory");
                            }
                            break;
                        case "SelectGameExecutable":
                            await HandleSelectGameExecutable();
                            break;
                        case "StartRecording":
                            if (AppState.Instance.GetFreeSlot() == null)
                            {
                                Log.Information("No free recording slot. Skipping manual start...");
                                return;
                            }

                            _ = Task.Run(() => OBSService.StartRecording(startManually: true));
                            break;
                        case "StopRecording":
                            _ = Task.Run(() => OBSService.StopRecording(userRequested: true));
                            break;
                        case "StopRecordingSlot":
                            if (root.TryGetProperty("Parameters", out JsonElement stopSlotParams)
                                && stopSlotParams.TryGetProperty("slot", out JsonElement slotElement)
                                && slotElement.TryGetInt32(out int slotToStop))
                            {
                                _ = Task.Run(() => OBSService.StopRecordingSlot(slotToStop, userRequested: true));
                            }
                            else
                            {
                                Log.Warning("StopRecordingSlot missing or invalid slot parameter.");
                            }
                            break;
                        case "RefreshStorageStats":
                            StorageService.UpdateRecordingDriveSpaceInState();
                            break;
                        case "NewConnection":
                            Log.Information("NewConnection command received.");
                            await SendSettingsToFrontend("New connection");
                            await SendStateToFrontend("New connection");

                            await SendGameList();

                            // canSelfUpdate: false on Linux/Flatpak, where the package manager owns updates.
                            // Informational version, not GetName().Version: it keeps the -beta.N suffix,
                            // which the frontend's What's New check needs on Flatpak (no Velopack metadata).
                            string appVersion = UpdateService.UpdateManager.CurrentVersion?.ToString()
                                ?? Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                                ?? "0.0.0";

                            await SendFrontendMessage("AppVersion", new
                            {
                                version = appVersion,
#if WINDOWS
                                canSelfUpdate = true,
#else
                                canSelfUpdate = false,
#endif
                            });

                            await UpdateService.SendCurrentUpdateProgressToFrontend();
                            _ = Task.Run(() => UpdateService.GetReleaseNotes());
                            break;
                        case "SetVideoLocation":
                            await SetVideoLocationAsync();
                            Log.Information("SetVideoLocation command received.");
                            break;
                        case "SetCacheLocation":
                            await SetCacheLocationAsync();
                            Log.Information("SetCacheLocation command received.");
                            break;
                        case "UpdateSettings":
                            root.TryGetProperty("Parameters", out JsonElement settingsParameterElement);
                            Log.Information("UpdateSettings command received.");
                            await SettingsService.HandleUpdateSettings(settingsParameterElement);
                            break;
                        case "AddBookmark":
                            root.TryGetProperty("Parameters", out JsonElement bookmarkParameterElement);
                            await ContentService.HandleAddBookmark(bookmarkParameterElement);
                            Log.Information("AddBookmark command received.");
                            break;
                        case "DeleteBookmark":
                            root.TryGetProperty("Parameters", out JsonElement deleteBookmarkParameterElement);
                            await ContentService.HandleDeleteBookmark(deleteBookmarkParameterElement);
                            Log.Information("DeleteBookmark command received.");
                            break;
                        case "RenameContent":
                            root.TryGetProperty("Parameters", out JsonElement renameContentParameterElement);
                            await ContentService.HandleRenameContent(renameContentParameterElement);
                            Log.Information("RenameContent command received.");
                            break;
                        case "ImportFile":
                            root.TryGetProperty("Parameters", out JsonElement importParameterElement);
                            _ = Task.Run(() => ImportService.HandleImportFile(importParameterElement));
                            Log.Information("ImportFile command received.");
                            break;
                        case "BrowseListDirectory":
                            root.TryGetProperty("Parameters", out JsonElement browseListParameterElement);
                            _ = Task.Run(() => BrowseService.HandleListDirectory(browseListParameterElement));
                            break;
                        case "BrowseSelectFolder":
                            _ = Task.Run(() => BrowseService.HandleSelectFolder());
                            break;
                        case "MigrateContent":
                            _ = Task.Run(ContentMigrationService.HandleMigrateContent);
                            Log.Information("MigrateContent command received.");
                            break;
                        case "StorageWarningConfirm":
                            root.TryGetProperty("Parameters", out JsonElement storageWarningParameterElement);
                            _ = Task.Run(() => StorageWarningService.HandleStorageWarningConfirm(storageWarningParameterElement));
                            Log.Information("StorageWarningConfirm command received.");
                            break;
                        case "RecoveryConfirm":
                            root.TryGetProperty("Parameters", out JsonElement recoveryParameterElement);
                            _ = Task.Run(() => RecoveryService.HandleRecoveryConfirm(recoveryParameterElement));
                            Log.Information("RecoveryConfirm command received.");
                            break;
                        case "ApplyVideoPreset":
                            if (root.TryGetProperty("Parameters", out var videoPresetParams) &&
                                videoPresetParams.TryGetProperty("preset", out var videoPresetEl))
                            {
                                string? videoPreset = videoPresetEl.GetString();
                                if (!string.IsNullOrEmpty(videoPreset))
                                {
                                    await PresetsService.ApplyVideoPreset(videoPreset);
                                }
                            }
                            break;
                        case "ApplyClipPreset":
                            if (root.TryGetProperty("Parameters", out var clipPresetParams) &&
                                clipPresetParams.TryGetProperty("preset", out var clipPresetEl))
                            {
                                string? clipPreset = clipPresetEl.GetString();
                                if (!string.IsNullOrEmpty(clipPreset))
                                {
                                    await PresetsService.ApplyClipPreset(clipPreset);
                                }
                            }
                            break;
                        default:
                            Log.Information($"Unknown method: {method}");
                            break;
                    }
                }
                else
                {
                    Log.Information("Method property not found in message.");
                }
            }
            catch (JsonException ex)
            {
                Log.Error($"Failed to parse message as JSON: {ex.Message}");
            }
            catch (Exception ex)
            {
                Log.Error($"Unhandled exception in message handler: {ex.Message}");
                Log.Error($"Stack trace: {ex.StackTrace}");
            }
        }
        private static async Task HandleCreateAiClip(JsonElement message)
        {
            Log.Information($"{message}");
            message.TryGetProperty("FileName", out JsonElement fileNameElement);
            await AiService.CreateHighlight(fileNameElement.GetString()!);
        }

        private static async Task HandleCompressVideo(JsonElement message)
        {
            Log.Information($"CompressVideo: {message}");
            message.TryGetProperty("FilePath", out JsonElement filePathElement);
            await CompressionService.CompressVideo(filePathElement.GetString()!);
        }

        private static async Task HandleCreateClip(JsonElement message)
        {
            Log.Information($"{message}");

            if (message.TryGetProperty("Segments", out JsonElement segmentsElement))
            {
                var segments = new List<Segment>();
                foreach (var segmentElement in segmentsElement.EnumerateArray())
                {
                    if (segmentElement.TryGetProperty("id", out JsonElement idElement) &&
                        segmentElement.TryGetProperty("startTime", out JsonElement startTimeElement) &&
                        segmentElement.TryGetProperty("endTime", out JsonElement endTimeElement) &&
                        segmentElement.TryGetProperty("fileName", out JsonElement fileNameElement) &&
                        segmentElement.TryGetProperty("type", out JsonElement videoTypeElement) &&
                        segmentElement.TryGetProperty("game", out JsonElement gameElement) &&
                        segmentElement.TryGetProperty("title", out JsonElement titleElement))
                    {
                        long id = idElement.GetInt64();
                        double startTime = startTimeElement.GetDouble();
                        double endTime = endTimeElement.GetDouble();
                        string fileName = fileNameElement.GetString()!;
                        string type = videoTypeElement.GetString()!;
                        string game = gameElement.GetString()!;
                        string title = titleElement.GetString() ?? string.Empty;
                        int? igdbId = segmentElement.TryGetProperty("igdbId", out JsonElement igdbIdElement) && igdbIdElement.ValueKind == JsonValueKind.Number
                            ? igdbIdElement.GetInt32()
                            : null;
                        string? filePath = segmentElement.TryGetProperty("filePath", out JsonElement filePathElement)
                            ? filePathElement.GetString()
                            : null;
                        List<int>? mutedAudioTracks = null;
                        if (segmentElement.TryGetProperty("mutedAudioTracks", out JsonElement mutedEl)
                            && mutedEl.ValueKind == JsonValueKind.Array)
                        {
                            mutedAudioTracks = mutedEl.EnumerateArray().Select(e => e.GetInt32()).ToList();
                        }
                        Dictionary<int, double>? audioTrackVolumes = null;
                        if (segmentElement.TryGetProperty("audioTrackVolumes", out JsonElement volEl)
                            && volEl.ValueKind == JsonValueKind.Object)
                        {
                            audioTrackVolumes = new Dictionary<int, double>();
                            foreach (var prop in volEl.EnumerateObject())
                            {
                                if (int.TryParse(prop.Name, out int trackIdx) && prop.Value.TryGetDouble(out double vol))
                                    audioTrackVolumes[trackIdx] = vol;
                            }
                        }

                        // Create a new Segment instance with all required properties.
                        segments.Add(new Segment
                        {
                            Id = id,
                            Type = type,
                            StartTime = startTime,
                            EndTime = endTime,
                            FileName = fileName,
                            FilePath = filePath,
                            Game = game,
                            Title = title,
                            IgdbId = igdbId,
                            MutedAudioTracks = mutedAudioTracks,
                            AudioTrackVolumes = audioTrackVolumes
                        });
                    }
                }

                bool losslessOnly = message.TryGetProperty("lossless", out JsonElement losslessEl)
                    && losslessEl.ValueKind == JsonValueKind.True;

                bool createSeparateClips = message.TryGetProperty("OutputMode", out JsonElement outputModeElement)
                    && string.Equals(outputModeElement.GetString(), "separate", StringComparison.OrdinalIgnoreCase);

                await ClipService.CreateClips(segments, losslessOnly: losslessOnly, createSeparateClips: createSeparateClips);
            }
            else
            {
                Log.Information("Segments property not found in CreateClip message.");
            }
        }

        public static async Task HandleDeleteContent(JsonElement message)
        {
            Log.Information($"Handling DeleteContent with message: {message}");

            // Extract FileName and ContentType
            if (message.TryGetProperty("FileName", out JsonElement fileNameElement) &&
                message.TryGetProperty("ContentType", out JsonElement contentTypeElement))
            {
                string fileName = fileNameElement.GetString()!;
                string contentTypeStr = contentTypeElement.GetString()!;

                if (Enum.TryParse(contentTypeStr, true, out Content.ContentType contentType))
                {
                    Content? content = AppState.Instance.Content.FirstOrDefault(c =>
                        c.FileName == fileName && c.Type == contentType);

                    if (content != null && !string.IsNullOrEmpty(content.FilePath))
                    {
                        await ContentService.DeleteContent(content.FilePath, contentType);
                    }
                    else
                    {
                        Log.Warning($"Content not found in state for deletion: {fileName} ({contentTypeStr})");
                    }
                }
                else
                {
                    Log.Error($"Invalid ContentType provided: {contentTypeStr}");
                }
            }
            else
            {
                Log.Information("FileName or ContentType property not found in DeleteContent message.");
            }
        }

        public static async Task HandleDeleteMultipleContent(JsonElement message)
        {
            Log.Information($"Handling DeleteMultipleContent with message: {message}");

            if (!message.TryGetProperty("Items", out JsonElement itemsElement))
            {
                Log.Information("Items property not found in DeleteMultipleContent message.");
                return;
            }

            // Use bulk update to prevent multiple frontend updates
            Settings.Instance._isBulkUpdating = true;
            try
            {
                foreach (var item in itemsElement.EnumerateArray())
                {
                    if (item.TryGetProperty("FileName", out JsonElement fileNameElement) &&
                        item.TryGetProperty("ContentType", out JsonElement contentTypeElement))
                    {
                        string fileName = fileNameElement.GetString()!;
                        string contentTypeStr = contentTypeElement.GetString()!;

                        if (Enum.TryParse(contentTypeStr, true, out Content.ContentType contentType))
                        {
                            Content? content = AppState.Instance.Content.FirstOrDefault(c =>
                                c.FileName == fileName && c.Type == contentType);

                            if (content != null && !string.IsNullOrEmpty(content.FilePath))
                            {
                                await ContentService.DeleteContent(content.FilePath, contentType, reloadState: false);
                                Log.Information($"Deleted content: {fileName}");
                            }
                            else
                            {
                                Log.Warning($"Content not found in state for deletion: {fileName} ({contentTypeStr})");
                            }
                        }
                        else
                        {
                            Log.Error($"Invalid ContentType provided: {contentTypeStr}");
                        }
                    }
                }
            }
            finally
            {
                Settings.Instance._isBulkUpdating = false;
                // Reload content and send single update to frontend
                await SettingsService.LoadContentFromFolderIntoState(true);
            }
        }

        // Joins whole videos, in the given order, into a new session (sessions) or a new clip (the rest)
        private static async Task HandleMergeContent(JsonElement message)
        {
            Log.Information($"MergeContent: {message}");

            List<(string FileName, Content.ContentType Type)> items = ReadContentItems(message);
            List<Content> contents = FindContents(items);
            if (contents.Count != items.Count)
            {
                Log.Warning($"{items.Count - contents.Count} of the videos to merge were not found in state");
            }
            if (contents.Count < 2)
            {
                return;
            }

            if (contents.All(c => c.Type == Content.ContentType.Session))
            {
                await ClipService.MergeSessions(contents);
                return;
            }

            var segments = contents.Select((content, i) => new Segment
            {
                Id = i,
                Type = content.Type.ToString(),
                StartTime = 0,
                EndTime = content.Duration.TotalSeconds,
                FileName = content.FileName,
                FilePath = content.FilePath,
                Game = content.Game,
                IgdbId = content.IgdbId
            }).ToList();

            await ClipService.CreateClips(segments, copyMatchingVideo: true);
        }

        // Tells the frontend whether merging the selected videos would have to re-encode them
        private static async Task HandleCheckMerge(JsonElement message)
        {
            List<(string FileName, Content.ContentType Type)> items = ReadContentItems(message);
            List<Content> contents = FindContents(items);
            bool fast = contents.Count == items.Count && await ClipService.CanMergeWithoutReencoding(contents);
            await SendFrontendMessage("MergeCheck", new { fileNames = items.Select(i => i.FileName).ToList(), fast });
        }

        // Items: [{ FileName, ContentType }], the same shape DeleteMultipleContent takes
        private static List<(string FileName, Content.ContentType Type)> ReadContentItems(JsonElement message)
        {
            var items = new List<(string, Content.ContentType)>();
            if (message.ValueKind != JsonValueKind.Object ||
                !message.TryGetProperty("Items", out JsonElement itemsElement) ||
                itemsElement.ValueKind != JsonValueKind.Array)
            {
                return items;
            }

            foreach (var item in itemsElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object &&
                    item.TryGetProperty("FileName", out JsonElement fileNameElement) &&
                    item.TryGetProperty("ContentType", out JsonElement contentTypeElement) &&
                    fileNameElement.GetString() is string fileName &&
                    Enum.TryParse(contentTypeElement.GetString(), true, out Content.ContentType contentType))
                {
                    items.Add((fileName, contentType));
                }
            }
            return items;
        }

        private static List<Content> FindContents(List<(string FileName, Content.ContentType Type)> items) =>
            items.Select(item => AppState.Instance.Content.FirstOrDefault(c => c.FileName == item.FileName && c.Type == item.Type))
                .OfType<Content>()
                .ToList();

        private static async Task SetVideoLocationAsync()
        {
            string? picked = await PlatformServices.Dialogs.PickFolderAsync("選擇存放影片的資料夾");
            if (picked != null)
            {
                string selectedPath = Shared.PathUtils.Normalize(picked);
                Log.Information($"Selected Folder: {selectedPath}");

                // Check if the new folder would exceed storage limit
                bool shouldProceed = await StorageWarningService.CheckContentFolderChange(selectedPath);
                if (shouldProceed)
                {
                    Settings.Instance.ContentFolder = selectedPath;

                    // Push the updated path to the frontend so the settings UI reflects the change
                    await SendSettingsToFrontend("Content folder changed");
                }
                // If not proceeding, a warning modal was sent to the frontend
            }
            else
            {
                Log.Information("Folder selection was canceled.");
            }
        }

        private static async Task SetCacheLocationAsync()
        {
            string? picked = await PlatformServices.Dialogs.PickFolderAsync("選擇存放影片資料、縮圖與波形的資料夾");
            if (picked != null)
            {
                string selectedPath = Shared.PathUtils.Normalize(picked);
                string oldCacheFolder = Settings.Instance.CacheFolder;
                Log.Information($"Selected Cache Folder: {selectedPath}");

                Settings.Instance.CacheFolder = selectedPath;
                SettingsService.SaveSettings();

                await SettingsService.MigrateCacheFolder(oldCacheFolder, selectedPath);

                await SendSettingsToFrontend("Cache folder changed");
            }
            else
            {
                Log.Information("Cache folder selection was canceled.");
            }
        }

        public static async Task StartWebsocket()
        {
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:44030/");
            listener.Start();
            Log.Information("WebSocket server started at ws://localhost:44030/");

            try
            {
                while (true)
                {
                    HttpListenerContext context = await listener.GetContextAsync();

                    if (context.Request.IsWebSocketRequest && !IsLocalOrigin(context.Request))
                    {
                        Log.Warning("Rejected WebSocket connection from origin {Origin}", context.Request.Headers["Origin"]);
                        context.Response.StatusCode = 403;
                        context.Response.Close();
                    }
                    else if (context.Request.IsWebSocketRequest)
                    {
                        Log.Information("Received WebSocket connection request");

                        HttpListenerWebSocketContext wsContext = await context.AcceptWebSocketAsync(null);
                        WebSocket webSocket = wsContext.WebSocket;

                        lock (webSocketsLock)
                        {
                            activeWebSockets.Add(webSocket);
                        }

                        Log.Information("WebSocket connection established ({Count} active)", activeWebSockets.Count);
                        _ = HandleWebSocketAsync(webSocket);
                    }
                    else
                    {
                        Log.Information("Invalid request: Not a WebSocket request");
                        context.Response.StatusCode = 400;
                        context.Response.Close();
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Information($"Exception in StartWebsocket: {ex.Message}");
                if (ex.StackTrace != null)
                {
                    Log.Information(ex.StackTrace);
                }
            }
        }

        // Old frontends still target ws://localhost:5000/ from the previous port. Pushing AppVersion forces a reload via the version-mismatch path in WebSocketContext.tsx.
        public static async Task StartLegacyPortFallback()
        {
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:5000/");
            try
            {
                listener.Start();
            }
            catch (Exception ex)
            {
                Log.Warning($"Legacy port 5000 fallback could not start: {ex.Message}");
                return;
            }
            Log.Information("Legacy fallback listening on ws://localhost:5000/ (version-mismatch trigger only)");

            while (true)
            {
                try
                {
                    HttpListenerContext context = await listener.GetContextAsync();
                    if (!context.Request.IsWebSocketRequest)
                    {
                        context.Response.StatusCode = 400;
                        context.Response.Close();
                        continue;
                    }

                    HttpListenerWebSocketContext wsContext = await context.AcceptWebSocketAsync(null);
                    WebSocket socket = wsContext.WebSocket;

                    string version = UpdateService.UpdateManager.CurrentVersion?.ToString() ?? "0.0.0";
                    var payload = new { method = "AppVersion", content = new { version } };
                    byte[] buffer = JsonSerializer.SerializeToUtf8Bytes(payload, jsonOptions);

                    try
                    {
                        await socket.SendAsync(buffer, WebSocketMessageType.Text, true, CancellationToken.None);
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Port moved - reload", CancellationToken.None);
                        Log.Information("Legacy port: pushed AppVersion to old frontend and closed.");
                    }
                    catch (Exception ex)
                    {
                        Log.Warning($"Legacy port send failed: {ex.Message}");
                    }
                    finally
                    {
                        socket.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning($"Legacy port loop error: {ex.Message}");
                }
            }
        }

        private static async Task HandleWebSocketAsync(WebSocket webSocket)
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (webSocket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        Log.Information("Client initiated WebSocket closure.");
                        await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client initiated closure", CancellationToken.None);
                    }
                    else
                    {
                        // Commands arrive over Photino's web message channel; this socket only carries the heartbeat.
                        string receivedMessage = Encoding.UTF8.GetString(buffer, 0, result.Count);
                        if (receivedMessage == "ping")
                        {
                            await SendFrontendMessage("pong", new { });
                        }
                        else
                        {
                            Log.Warning("Ignored non-heartbeat WebSocket message ({Length} bytes)", result.Count);
                        }
                    }
                }
            }
            catch (WebSocketException wsEx)
            {
                Log.Information($"WebSocketException in HandleWebSocketAsync: {wsEx.Message}");
                Log.Information($"WebSocket state at exception: {webSocket.State}");
                if (wsEx.InnerException != null)
                {
                    Log.Information($"Inner exception: {wsEx.InnerException.Message}");
                }
            }
            catch (Exception ex)
            {
                Log.Information($"General exception in HandleWebSocketAsync: {ex.Message}");
            }
            finally
            {
                lock (webSocketsLock)
                {
                    activeWebSockets.Remove(webSocket);
                }

                if (webSocket.State != WebSocketState.Closed && webSocket.State != WebSocketState.Aborted)
                {
                    await webSocket.CloseAsync(WebSocketCloseStatus.InternalServerError, "Server-side error", CancellationToken.None);
                }
                Log.Information("WebSocket connection closed ({Count} active).", activeWebSockets.Count);
            }
        }

        // Browsers attach Origin to every WebSocket handshake, so a page on another site can't pass as the
        // app's own frontend (served from localhost: 44040+ in release, 2882 under Vite).
        internal static bool IsLocalOrigin(HttpListenerRequest request)
        {
            return Uri.TryCreate(request.Headers["Origin"], UriKind.Absolute, out Uri? origin) &&
                origin.Scheme == Uri.UriSchemeHttp &&
                (origin.Host == "localhost" || origin.Host == "127.0.0.1");
        }

        public static async Task SendFrontendMessage(string method, object content)
        {
            await sendLock.WaitAsync();
            try
            {
                var message = new { method, content };
                byte[] buffer = JsonSerializer.SerializeToUtf8Bytes(message, jsonOptions);

                List<WebSocket> sockets;
                lock (webSocketsLock)
                {
                    sockets = activeWebSockets.ToList();
                }

                foreach (var webSocket in sockets)
                {
                    if (webSocket.State != WebSocketState.Open)
                    {
                        lock (webSocketsLock)
                        {
                            activeWebSockets.Remove(webSocket);
                        }
                        continue;
                    }

                    try
                    {
                        await webSocket.SendAsync(
                            buffer,
                            WebSocketMessageType.Text,
                            endOfMessage: true,
                            cancellationToken: CancellationToken.None
                        );
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Error sending message to a WebSocket client");
                        lock (webSocketsLock)
                        {
                            activeWebSockets.Remove(webSocket);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Error sending message: {ex.Message}");
            }
            finally
            {
                sendLock.Release();
            }
        }

        public static async Task ShowModal(string title, string description, string type = "info", string? subtitle = null)
        {
            // Validate the modal type
            if (type != "info" && type != "warning" && type != "error")
            {
                Log.Warning($"Invalid modal type '{type}'. Defaulting to 'info'.");
                type = "info";
            }

            var modalContent = new
            {
                title,
                subtitle,
                description,
                type
            };

            await SendFrontendMessage("ShowModal", modalContent);
            Log.Information($"Sent modal to frontend: {title} ({type})");
        }

        // Settings a recording reads when it starts; the frontend compares these to show pending changes.
        // selectedDisplay is left out on purpose: switching displays applies to the running recording right away.
        internal static readonly string[] RecordingStartSettingKeys =
        [
            "recordingMode", "resolution", "frameRate", "rateControl", "bitrate", "minBitrate", "maxBitrate",
            "crfValue", "cqLevel", "encoder", "codec", "stretch4By3", "enableHdr", "replayBufferDuration",
            "replayBufferMaxSize", "inputDevices", "outputDevices", "forceMonoInputSources", "inputNoiseSuppression",
            "enableSeparateAudioTracks", "audioOutputMode", "gameIntegrations", "displayCaptureMethod",
            "recordingAudioBitrate", "recordingAudioTrackNames", "gameAudioTrackMask", "discordAudioTrackMask"
        ];

        // Serialized exactly like the Settings message so the frontend can compare values directly
        public static JsonObject GetRecordingStartSettings()
        {
            var settings = JsonSerializer.SerializeToNode(Settings.Instance, jsonOptions)!.AsObject();
            var snapshot = new JsonObject();
            foreach (var key in RecordingStartSettingKeys)
            {
                if (settings[key] is { } value)
                    snapshot[key] = value.DeepClone();
            }
            return snapshot;
        }

        public static async Task SendSettingsToFrontend(string cause)
        {
            if (!Program.hasLoadedInitialSettings || Settings.Instance._isBulkUpdating)
                return;

            Log.Information("Sending settings to frontend ({Cause})", cause);
            await SendFrontendMessage("Settings", Settings.Instance);
        }

        public static async Task SendStateToFrontend(string cause)
        {
            if (!Program.hasLoadedInitialSettings || Settings.Instance._isBulkUpdating)
                return;

            Log.Information("Sending state to frontend ({Cause})", cause);
            await SendFrontendMessage("State", AppState.Instance);
        }

        public static async Task SendGameList()
        {
            try
            {
                var gameList = GameUtils.GetGameList();
                await SendFrontendMessage("GameList", gameList);
                Log.Information("Sent game list to frontend ({Count} games)", gameList.Count);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error sending game list to frontend");
                await SendFrontendMessage("GameList", new List<object>());
            }
        }

        private static async Task HandleSelectGameExecutable()
        {
            try
            {
                string? pickedFile = await PlatformServices.Dialogs.PickFileAsync("選擇遊戲執行檔", "執行檔 (*.exe)", "exe");

                if (pickedFile != null)
                {
                    string filePath = Shared.PathUtils.Normalize(pickedFile);
                    string fileName = Path.GetFileNameWithoutExtension(filePath);

                    // If the selected exe is a known catalog game, link it (catalog name + igdb id + CDN
                    // icon) so it behaves exactly like adding from search; otherwise treat it as a custom
                    // game and extract the exe's own icon.
                    string? catalogName = GameUtils.GetGameNameFromExePath(pickedFile);
                    int? igdbId = GameUtils.GetIgdbIdFromExePath(pickedFile);
                    string? catalogIcon = GameUtils.GetIconFromExePath(pickedFile);
                    // Fall back to the exe's own icon whenever the catalog has no icon for it (even for a
                    // known game), so the entry always has the best icon available.
                    string? customIcon = catalogIcon == null
                        ? Shared.IconUtils.ExtractExeIconBase64(pickedFile)
                        : null;

                    var gameObject = new
                    {
                        name = catalogName ?? fileName,
                        paths = new[] { filePath },
                        igdbId,
                        icon = catalogIcon,
                        customIcon
                    };

                    await SendFrontendMessage("SelectedGameExecutable", gameObject);
                    Log.Information($"Selected game executable: {filePath}{(catalogName != null ? $" (matched catalog game '{catalogName}')" : "")}");
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Error selecting game executable: {ex.Message}");
                await ShowModal("錯誤", $"選擇遊戲執行檔失敗：{ex.Message}", "error");
            }
        }
    }
}
