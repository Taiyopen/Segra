using ObsKit.NET;
using ObsKit.NET.Encoders;
using ObsKit.NET.Native.Types;
using ObsKit.NET.Outputs;
using ObsKit.NET.Sources;
using Segra.Backend.App;
using Segra.Backend.Core;
using Segra.Backend.Core.Models;
using Segra.Backend.Games;
using Segra.Backend.Shared;
using Segra.Backend.Windows.Storage;
using Serilog;
using System.Diagnostics;
using System.Text.Json.Nodes;
using static Segra.Backend.App.MessageService;
#if WINDOWS
using Segra.Backend.Windows.Display;
#endif

namespace Segra.Backend.Recorder
{
    // Starting a recording: builds one slot's scene, encoders and outputs, then starts them.
    public static partial class OBSService
    {
        public static bool StartRecording(string name = "Manual Recording", string exePath = "Unknown", bool startManually = false, int? pid = null, int? reservedSlot = null)
        {
            // Wait for pending StopRecording to complete before starting. Prevents race conditions where a new recording starts before cleanup finishes.
            // Also stops the always-on buffer so this recording can take slot 0.
            _stopRecordingSemaphore.Wait();
            try
            {
                // Counted while still holding the semaphore, so the buffer can't slip back into slot 0 before this start owns it
                Interlocked.Increment(ref _recordingStartsInFlight);
                Task.Run(StopAlwaysOnBufferCoreAsync).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to stop the always-on replay buffer before recording");
            }
            finally
            {
                _stopRecordingSemaphore.Release();
            }

            bool started = false;
            try
            {
                started = StartRecordingCore(name, exePath, startManually, pid, reservedSlot, alwaysOn: false);
                return started;
            }
            finally
            {
                Interlocked.Decrement(ref _recordingStartsInFlight);
                if (!started)
                    SyncAlwaysOnBuffer();
            }
        }

        /// <summary>
        /// Builds and starts one slot. <paramref name="alwaysOn"/> starts the always-on display buffer in slot 0 instead of a
        /// recording: Buffer mode, no disk checks, sounds, modals, recording card or integrations. Caller holds
        /// <c>_stopRecordingSemaphore</c> for an always-on start.
        /// </summary>
        private static bool StartRecordingCore(string name, string exePath, bool startManually, int? pid, int? reservedSlot, bool alwaysOn)
        {
            bool started = StartRecordingCoreOnce(name, exePath, startManually, pid, reservedSlot, alwaysOn, out string? failedHdrEncoderId);
            if (started || failedHdrEncoderId == null)
                return started;

            // Some GPUs list an HDR-capable encoder but can't encode 10-bit, so retry the start in SDR
            Log.Warning($"Output failed to start with HDR encoder '{failedHdrEncoderId}'; retrying in SDR.");
            started = StartRecordingCoreOnce(name, exePath, startManually, pid, reservedSlot, alwaysOn, out _);
            if (!started)
            {
                // Failing in SDR as well means HDR wasn't the cause
                lock (_hdrStartFailedEncoders)
                    _hdrStartFailedEncoders.Remove(failedHdrEncoderId);
            }
            return started;
        }

        /// <param name="failedHdrEncoderId">Set when the outputs failed to start with an HDR encoder; the slot is cleaned up
        /// without an error so the caller can retry in SDR.</param>
        private static bool StartRecordingCoreOnce(string name, string exePath, bool startManually, int? pid, int? reservedSlot, bool alwaysOn, out string? failedHdrEncoderId)
        {
            failedHdrEncoderId = null;
            if (!IsOBSInstalled())
            {
                Log.Information("OBS is not installed. Skipping recording.");
                return false;
            }

            if (!IsInitialized)
            {
                Log.Information("OBS is not initialized. Skipping recording.");
                return false;
            }

            if (IsHeldForSleep)
            {
                Log.Information("The system is going to sleep or just woke up. Skipping recording.");
                if (reservedSlot is int heldSlot && !alwaysOn)
                    ClearPendingPreRecordingForSlot(heldSlot);
                return false;
            }

            EffectiveRecordingSettings eff = GameSettingsService.Resolve(exePath);
            if (alwaysOn)
                eff.RecordingMode = RecordingMode.Buffer;

            string fileName = Path.GetFileName(exePath);

            // Prevent starting if any of the system, recording or temp drives are almost full.
            // The always-on buffer lives in memory until a save, so it skips this check.
            List<StorageService.FullDrive> fullDrives = alwaysOn ? [] : StorageService.GetFullDrives();
            if (fullDrives.Count > 0)
            {
                string drivesText = string.Join(", ", fullDrives.Select(d => $"{d.Label} ({d.Root.TrimEnd('\\')}) is {d.UsedPercent:F1}% full"));
                Log.Error($"Cannot start recording, drive(s) over {StorageService.DriveFullThresholdPercent:F0}% full: {drivesText}");
                GameDetectionService.PreventRetryRecording = true;
                string drivesTextZh = string.Join("、", fullDrives.Select(d =>
                {
                    string label = d.Label switch
                    {
                        "System drive" => "系統磁碟",
                        "Recording drive" => "錄影磁碟",
                        "Temp drive" => "暫存磁碟",
                        _ => d.Label,
                    };
                    return $"{label}（{d.Root.TrimEnd('\\')}）已使用 {d.UsedPercent:F1}%";
                }));
                Task.Run(() => ShowModal("磁碟空間不足", $"無法開始錄影：{drivesTextZh}。請清出一些空間後再試一次。", "error"));
                Task.Run(() => PlaySound("error"));
                ClearAllPendingPreRecordings();
                return false;
            }

            int slot;
            if (reservedSlot.HasValue)
            {
                slot = reservedSlot.Value;
                if (slot < 0 || slot >= MaxSessionSlots)
                {
                    Log.Information("Cannot start recording: invalid reserved slot {Slot}.", slot);
                    ClearAllPendingPreRecordings();
                    return false;
                }
                if (AppState.Instance.GetRecording(slot) != null)
                {
                    Log.Information("Cannot start recording: slot {Slot} already has an active recording.", slot);
                    if (!alwaysOn)
                        ClearPendingPreRecordingForSlot(slot);
                    return false;
                }
            }
            else
            {
                slot = AllocateSessionSlotIndex(startManually);
                if (slot < 0)
                {
                    Log.Information("Cannot start recording: no free output slot or invalid mode.");
                    ClearAllPendingPreRecordings();
                    return false;
                }
            }

            _slotLifecycleLocks[slot].Wait();
            try
            {
                if (!startManually && reservedSlot.HasValue && AppState.Instance.GetPreRecording(slot) == null)
                {
                    Log.Information("Start recording for slot {Slot} was cancelled.", slot);
                    return false;
                }

                _isStoppingSlot[slot] = false;
                var pl = Pipeline(slot);
                pl.EffectiveSettings = eff;
                JsonObject? startSettings = alwaysOn ? null : MessageService.GetRecordingStartSettings();
                pl.AudioOutputMode = Settings.Instance.AudioOutputMode;
                pl.EnableSeparateAudioTracks = Settings.Instance.EnableSeparateAudioTracks;
                pl.UnexpectedStopHandled = 0;
                bool anotherSlotActive = IsAnotherSlotRecording(slot);
                bool usesDedicatedCanvas = RecordingSlots.UsesDedicatedCanvas(slot, anotherSlotActive);
                uint? dedicatedCanvasWidth = null;
                uint? dedicatedCanvasHeight = null;

                // OBS video settings are global; a slot on a dedicated canvas must not touch global video, and needs
                // its dimensions before the canvas is created.
                // Slot 0 HDR + ResetVideoSettings runs below once HDR is decided.
                if (usesDedicatedCanvas)
                {
                    Log.Information("Skipping global video settings change for slot {Slot}: uses dedicated canvas", slot);

                    uint windowWidth, windowHeight;
                    if (startManually)
                    {
                        if (GetSelectedDisplaySize() is { } selectedSize)
                            (windowWidth, windowHeight) = selectedSize;
                        else
                            SettingsService.GetPrimaryMonitorResolution(out windowWidth, out windowHeight);
                    }
                    else if (!WindowUtils.GetWindowDimensionsByPreRecordingExeOrPid(out windowWidth, out windowHeight, slot))
                    {
                        CleanupPartialSlot(slot);
                        return false;
                    }

                    // A dedicated canvas is encoded at its own size, so it has to fit the encoder too
                    (windowWidth, windowHeight) = CapForHardwareH264(windowWidth, windowHeight, eff.Codec?.InternalEncoderId);
                    (windowWidth, windowHeight) = EnsureEvenDimensions(windowWidth, windowHeight);
                    dedicatedCanvasWidth = windowWidth;
                    dedicatedCanvasHeight = windowHeight;
                    Log.Information(
                        "Using dedicated canvas dimensions for slot {Slot}: {Width}x{Height}",
                        slot, windowWidth, windowHeight);
                }

                // Decide HDR up front when this start owns the global canvas (slot 0, no other active).
                if (slot == 0 && !anotherSlotActive)
                {
                    DecideHdrForGlobalCanvas(eff, startManually);
                    var displaySize = startManually ? GetSelectedDisplaySize() : null;
                    ResetVideoSettings(out _, customFps: (uint)eff.FrameRate, customOutputWidth: displaySize?.Width,
                        customOutputHeight: displaySize?.Height, customResolution: eff.Resolution, encoderId: GlobalCanvasEncoderId(eff));
                }

                CreateRecordingScene(slot, pl, dedicatedCanvasWidth, dedicatedCanvasHeight);

                // The helpers below clean up the partial slot themselves before returning false.
                if (!AddCaptureSources(slot, pl, eff, fileName, startManually, anotherSlotActive, usesDedicatedCanvas, dedicatedCanvasWidth, dedicatedCanvasHeight, alwaysOn))
                    return false;

                // Stop was pressed (or the game closed) while this start waited for the game window
                if (!startManually && reservedSlot.HasValue && AppState.Instance.GetPreRecording(slot) == null)
                {
                    Log.Information("Start recording for slot {Slot} was cancelled while waiting for the game window.", slot);
                    CleanupPartialSlot(slot);
                    return false;
                }

                // Only the main canvas drives the main program mix. Other slots record from their own canvas.
                if (!usesDedicatedCanvas)
                    Obs.SetOutputSource(0, pl.MainScene);

                string encoderId = eff.Codec!.InternalEncoderId;
                string? hdrEncoderId = _isHdrRecording && slot == 0 && !anotherSlotActive ? _hdrEncoderId : null;
                if (hdrEncoderId != null)
                    encoderId = hdrEncoderId;
                Log.Information($"Using encoder: {encoderId}{(_isHdrRecording && slot == 0 && !anotherSlotActive ? " (HDR)" : "")}");

                using var videoEncoderSettings = new ObsKit.NET.Core.Settings();
                ConfigureVideoEncoderSettings(videoEncoderSettings, encoderId, eff, hdr: hdrEncoderId != null);
                pl.VideoEncoder = new VideoEncoder(encoderId, ObsName(slot, "Segra Recorder"), videoEncoderSettings);

                AddAudioSources(slot, pl, eff);

                var (recordingTracksMask, actualAudioTrackNames) = CreateAudioEncoders(slot, pl);

                string? videoOutputPath = CreateOutputs(slot, pl, eff, name, recordingTracksMask);

                fileName = pl.HookedExecutableFileName ?? fileName;

                if (!StartOutputs(slot, pl, alwaysOn, hdrEncoderId, out DateTime? startTime, out failedHdrEncoderId))
                    return false;

                // The always-on buffer is not a recording: no card, PiP, tray state, priority boost or integrations
                if (alwaysOn)
                {
                    MarkAlwaysOnBufferStarted(actualAudioTrackNames);
                    return true;
                }

                string? gameImage = GameIconUtils.ExtractIconAsBase64(exePath);

                var newRecording = new Recording()
                {
                    Slot = slot,
                    StartTime = startTime ?? DateTime.Now,
                    Game = name,
                    FilePath = videoOutputPath,
                    FileName = fileName,
                    Pid = pid,
                    IsUsingGameHook = IsSlotCaptureHooked(slot),
                    GameImage = gameImage,
                    ExePath = exePath,
                    CoverImageId = GameUtils.GetCoverImageIdFromExePath(exePath),
                    AudioTrackNames = actualAudioTrackNames,
                    StartSettings = startSettings,
                };
                AppState.Instance.SetRecording(slot, newRecording);

                ClearPendingPreRecordingForSlot(slot);
                Program.ShowMonitoringWindowIfClosed();
                uint previewFps = (uint)Math.Max(1, Settings.Instance.FrameRate);
                _ = Task.Run(async () =>
                {
                    await MessageService.SendSettingsToFrontend("OBS Start recording");
                    if (_isStoppingSlot[slot] || AppState.Instance.GetRecording(slot) == null)
                        return;
                    RecordingPreviewService.OnRecordingStarted(previewFps, slot);
                });

                Segra.Backend.App.NotifyIconService.SetNotifyIconStatus(Segra.Backend.App.NotifyIconState.Recording);

                Log.Information("Recording started: " + videoOutputPath);
                GeneralUtils.SetProcessPriority(ProcessPriorityClass.High);
                SetRecordingGpuPriority(true);
                // Replay buffer mode runs integrations too, so saved replays get their bookmarks.
                // The always-on desktop buffer has no game to integrate with.
                if (!alwaysOn)
                {
                    _ = GameIntegrationService.Start(GameUtils.GetIgdbIdFromExePath(exePath), name, exePath, slot: slot);
                }
                StartDiskSpaceMonitor();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "StartRecording failed for slot {Slot}", slot);
                if (!alwaysOn)
                    GameDetectionService.PreventRetryRecording = true;
                // A game may have reserved slot 0 while the always-on buffer was starting; leave its reservation alone
                CleanupPartialSlot(slot, clearPreRecording: !alwaysOn);
                return false;
            }
            finally
            {
                _slotLifecycleLocks[slot].Release();
            }
        }

        // The encoder a start that owns the global canvas records with, after the HDR decision
        private static string? GlobalCanvasEncoderId(EffectiveRecordingSettings eff) =>
            _isHdrRecording && _hdrEncoderId != null ? _hdrEncoderId : eff.Codec?.InternalEncoderId;

        /// <summary>Picks HDR or SDR for a start that owns the global canvas (slot 0 with no other slot recording).</summary>
        private static void DecideHdrForGlobalCanvas(EffectiveRecordingSettings eff, bool startManually)
        {
            _isHdrRecording = false;
            _hdrEncoderId = null;
#if WINDOWS
            _isHdrDisplay = false;
            try
            {
                // The game's monitor decides even with HDR recording off: game capture then
                // tone-maps the game's HDR output to SDR instead of recording it washed out
                string? hdrTargetDeviceId = startManually
                    ? GetCaptureTargetDeviceId()
                    : ResolveGameHdrTargetDeviceId();
                _isHdrDisplay = DisplayConfigService.IsDisplayHdrActive(hdrTargetDeviceId);

                if (_isHdrDisplay)
                {
                    if (!eff.EnableHdr)
                    {
                        Log.Information("HDR recording is disabled in settings; tone-mapping HDR to SDR.");
                    }
                    else
                    {
                        string userEncoderId = eff.Codec?.InternalEncoderId ?? string.Empty;
                        string? hdrEncoderId = EncoderInfo.FindHdrCapable(userEncoderId)?.Id;
                        bool hdrEncoderFailedBefore;
                        lock (_hdrStartFailedEncoders)
                            hdrEncoderFailedBefore = hdrEncoderId != null && _hdrStartFailedEncoders.Contains(hdrEncoderId);
                        if (hdrEncoderFailedBefore)
                        {
                            Log.Warning($"HDR encoder '{hdrEncoderId}' failed to start earlier; recording in SDR.");
                        }
                        else if (hdrEncoderId != null)
                        {
                            _isHdrRecording = true;
                            _hdrEncoderId = hdrEncoderId;
                            if (!string.Equals(hdrEncoderId, userEncoderId, StringComparison.OrdinalIgnoreCase))
                                Log.Information($"HDR display detected; using HDR-capable encoder '{hdrEncoderId}' instead of '{userEncoderId}'");
                            Log.Information("Recording in HDR (Rec.2100 PQ, 10-bit P010)");
                        }
                        else
                        {
                            Log.Warning("HDR display detected but no HDR-capable (HEVC/AV1) encoder is available; tone-mapping HDR to SDR.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"HDR detection failed, recording in SDR: {ex.Message}");
                _isHdrRecording = false;
                _hdrEncoderId = null;
                _isHdrDisplay = false;
            }
#endif
        }

        /// <summary>
        /// Adds display capture (plus game capture unless manual) to the slot's scene and fits them to the canvas.
        /// Returns false, after cleaning up the slot, when the game window's size can't be found.
        /// </summary>
        private static bool AddCaptureSources(
            int slot,
            SessionPipeline pl,
            EffectiveRecordingSettings eff,
            string fileName,
            bool startManually,
            bool anotherSlotActive,
            bool usesDedicatedCanvas,
            uint? dedicatedCanvasWidth,
            uint? dedicatedCanvasHeight,
            bool alwaysOn = false)
        {
            // For manual recording, use display capture directly without game hooking
            if (startManually)
            {
                Log.Information(alwaysOn ? "Always-on replay buffer - using display capture" : "Manual recording started - using display capture");
                // The always-on buffer restarts often; a missing display shouldn't raise a modal each time
                AddMonitorCapture(slot, warnIfNotFound: !alwaysOn);
                pl.DisplayItem?.SetBounds(
                    ObsBoundsType.ScaleInner,
                    dedicatedCanvasWidth ?? _currentBaseWidth,
                    dedicatedCanvasHeight ?? _currentBaseHeight).SetPosition(0, 0);
                return true;
            }

            AddMonitorCapture(slot);

            try
            {
                pl.GameCapture = new GameCapture($"gameplay_{slot}", GameCapture.CaptureMode.SpecificWindow);
                pl.GameCapture.SetWindow($"*:*:{fileName}");
                SetSourceVolume(pl.GameCapture, Settings.Instance.GameAudioVolume * eff.VolumeMultiplier);

#if WINDOWS
                bool ownsGlobalCanvas = slot == 0 && !anotherSlotActive;
                ApplyGameCaptureHdrColorSpace(slot, pl,
                    gameOnHdrDisplay: ownsGlobalCanvas ? _isHdrDisplay : IsSlotGameOnHdrDisplay(slot),
                    hdrCanvas: ownsGlobalCanvas && _isHdrRecording);
#endif

                if (pl.AudioOutputMode != AudioOutputMode.All)
                {
                    pl.GameCapture.Update(s => s.Set("capture_audio", true));
                    Log.Information($"Game capture audio enabled (mode: {pl.AudioOutputMode})");
                }

                Log.Information($"Game capture configured for: {fileName}");

                pl.GameCaptureItem = pl.MainScene!.AddSource(pl.GameCapture);

                StartGameCaptureHookTimeoutTimer(slot);

                pl.HookedSubscription = c => OnGameCaptureHookedEvent(c, slot);
                pl.UnhookedSubscription = c => OnGameCaptureUnhookedEvent(c, slot);
                pl.GameCapture.Hooked += pl.HookedSubscription;
                pl.GameCapture.Unhooked += pl.UnhookedSubscription;
            }
            catch (Exception ex)
            {
                Log.Warning($"Game Capture source not available: {ex.Message}. Using Display Capture only.");
                pl.GameCapture = null;
            }

            if (dedicatedCanvasWidth.HasValue && dedicatedCanvasHeight.HasValue)
            {
                pl.GameCaptureItem?.SetBounds(
                    ObsBoundsType.ScaleInner,
                    dedicatedCanvasWidth.Value,
                    dedicatedCanvasHeight.Value).SetPosition(0, 0);
                pl.DisplayItem?.SetBounds(
                    ObsBoundsType.ScaleInner,
                    dedicatedCanvasWidth.Value,
                    dedicatedCanvasHeight.Value).SetPosition(0, 0);
            }
            else if (WindowUtils.GetWindowDimensionsByPreRecordingExeOrPid(out uint windowWidth, out uint windowHeight, slot))
            {
                if (slot == 0 && !anotherSlotActive)
                {
                    ResetVideoSettings(
                        out bool is4by3,
                        customFps: (uint)eff.FrameRate,
                        customOutputWidth: windowWidth,
                        customOutputHeight: windowHeight,
                        customResolution: eff.Resolution,
                        encoderId: GlobalCanvasEncoderId(eff)
                    );

                    var boundsType = is4by3 ? ObsBoundsType.Stretch : ObsBoundsType.ScaleInner;
                    pl.GameCaptureItem?.SetBounds(boundsType, _currentBaseWidth, _currentBaseHeight).SetPosition(0, 0);
                    pl.DisplayItem?.SetBounds(boundsType, _currentBaseWidth, _currentBaseHeight).SetPosition(0, 0);
                }
                else if (usesDedicatedCanvas)
                {
                    (windowWidth, windowHeight) = EnsureEvenDimensions(windowWidth, windowHeight);
                    Log.Information(
                        "Applying dedicated canvas bounds for slot {Slot} ({Width}x{Height})",
                        slot, windowWidth, windowHeight);
                    pl.GameCaptureItem?.SetBounds(ObsBoundsType.ScaleInner, windowWidth, windowHeight).SetPosition(0, 0);
                    pl.DisplayItem?.SetBounds(ObsBoundsType.ScaleInner, windowWidth, windowHeight).SetPosition(0, 0);
                }
            }
            else
            {
                CleanupPartialSlot(slot);
                return false;
            }

            return true;
        }

        private static void ConfigureVideoEncoderSettings(ObsKit.NET.Core.Settings videoEncoderSettings, string encoderId, EffectiveRecordingSettings eff, bool hdr = false)
        {
            videoEncoderSettings.Set("keyint_sec", 1);

            if (IsVaapiEncoder(encoderId))
            {
                ConfigureVaapiVideoEncoder(videoEncoderSettings, encoderId, eff);
                return;
            }

            // Only AMF has a preset by this name, the other encoders keep their default preset
            if (encoderId.Contains("amf", StringComparison.OrdinalIgnoreCase))
                videoEncoderSettings.Set("preset", "Quality");
            // HEVC needs the Main 10 profile for 10-bit HDR; AV1 derives bit depth from the P010 input.
            videoEncoderSettings.Set("profile", hdr && EncoderInfo.Get(encoderId)?.Codec == "hevc" ? "main10" : "high");
            videoEncoderSettings.Set("use_bufsize", true);
            videoEncoderSettings.Set("rate_control", eff.RateControl);

            switch (eff.RateControl)
            {
                case "CBR":
                    int targetBitrateKbps = eff.Bitrate * 1000;
                    videoEncoderSettings.Set("bitrate", targetBitrateKbps);
                    videoEncoderSettings.Set("max_bitrate", targetBitrateKbps);
                    videoEncoderSettings.Set("bufsize", targetBitrateKbps);
                    break;

                case "VBR":
                    int minBitrateKbps = eff.MinBitrate * 1000;
                    int maxBitrateKbps = eff.MaxBitrate * 1000;
                    videoEncoderSettings.Set("bitrate", minBitrateKbps);
                    videoEncoderSettings.Set("max_bitrate", maxBitrateKbps);
                    videoEncoderSettings.Set("bufsize", maxBitrateKbps);
                    break;

                case "CRF":
                    videoEncoderSettings.Set("crf", eff.CrfValue);
                    break;

                case "CQP":
                    videoEncoderSettings.Set("cqp", eff.CqLevel);
                    videoEncoderSettings.Set("qp", eff.CqLevel);
                    break;

                case "CQVBR":
                    if (!encoderId.Contains("nvenc", StringComparison.OrdinalIgnoreCase))
                    {
                        ClearAllPendingPreRecordings();
                        throw new Exception("CQVBR is only supported with NVIDIA NVENC encoders (OBS 31+).");
                    }

                    int cqvbrMaxKbps = eff.MaxBitrate * 1000;
                    videoEncoderSettings.Set("max_bitrate", cqvbrMaxKbps);
                    int maxTq = encoderId.Contains("av1", StringComparison.OrdinalIgnoreCase) ? 63 : 51;
                    int targetQ = Math.Clamp(eff.CqLevel, 1, maxTq);
                    videoEncoderSettings.Set("target_quality", targetQ);
                    break;

                default:
                    ClearAllPendingPreRecordings();
                    throw new Exception("Unsupported Rate Control method.");
            }

            ApplyNvencBFrameLimit(videoEncoderSettings, encoderId);

            if (encoderId.Contains("nvenc", StringComparison.OrdinalIgnoreCase))
            {
                // Two-pass, adaptive quantization and look-ahead add GPU work that a GPU-bound game starves until the encoder falls behind
                videoEncoderSettings.Set("multipass", "disabled");
                videoEncoderSettings.Set("adaptive_quantization", false);
                videoEncoderSettings.Set("lookahead", false);
                // Same switch on the OBS 30 jim_nvenc encoder, still used when an older OBS is selected
                videoEncoderSettings.Set("psycho_aq", false);
            }
            else if (encoderId.Contains("qsv", StringComparison.OrdinalIgnoreCase) && (eff.RateControl is "CBR" or "VBR"))
            {
                // Look-ahead adds GPU work and has failed to start on some Intel GPUs; "ultra-low" is the only QSV latency that turns it off
                videoEncoderSettings.Set("latency", "ultra-low");
            }
        }

        /// <summary>Adds mic, desktop and voice-chat audio, reusing the other slot's sources when it already has them.</summary>
        private static void AddAudioSources(int slot, SessionPipeline pl, EffectiveRecordingSettings eff)
        {
            var audioOutputMode = pl.AudioOutputMode;

            // Mic/desktop WASAPI + Discord must be created once across dual slots (game capture_audio may duplicate).
            lock (_sharedAudioLock)
            {
                var existingSharedAudio = FindSharedAudioOwner(excludeSlot: slot);
                if (existingSharedAudio != null)
                {
                    Log.Information(
                        "Skipping new WASAPI/Discord audio sources for slot {Slot}: reusing sources from the other recording slot",
                        slot);

                    foreach (var micSource in existingSharedAudio.MicSources)
                        AttachSharedAudioSourceToScene(pl.MainScene!, micSource, "microphone");
                    foreach (var desktopSource in existingSharedAudio.DesktopSources)
                        AttachSharedAudioSourceToScene(pl.MainScene!, desktopSource, "desktop");
                    foreach (var (voiceName, _, voiceSource) in existingSharedAudio.VoiceChatSources)
                        AttachSharedAudioSourceToScene(pl.MainScene!, voiceSource, voiceName);
                    return;
                }

                // Create audio sources and add to scene
                if (Settings.Instance.InputDevices != null && Settings.Instance.InputDevices.Count > 0)
                {
                    foreach (var deviceSetting in Settings.Instance.InputDevices)
                    {
                        if (!string.IsNullOrEmpty(deviceSetting.Id))
                        {
                            string sourceName = ObsName(slot, $"Microphone_{pl.MicSources.Count + 1}");
                            var micSource = deviceSetting.Id == "default"
                                ? AudioInputCapture.FromDefault(sourceName)
                                : AudioInputCapture.FromDevice(deviceSetting.Id, sourceName);

                            SetForceMono(micSource, Settings.Instance.ForceMonoInputSources);

                            SetSourceVolume(micSource, deviceSetting.Volume * eff.VolumeMultiplier);

                            pl.MainScene!.AddSource(micSource);
                            pl.MicSources.Add(micSource);

                            if (Settings.Instance.InputNoiseSuppression)
                            {
                                try
                                {
                                    var noiseSuppression = new Source("noise_suppress_filter", $"{sourceName}_NoiseSuppression");
                                    noiseSuppression.Update(s =>
                                    {
                                        s.Set("method", "rnnoise");
                                        s.Set("suppress_level", -30L);
                                    });
                                    micSource.AddFilter(noiseSuppression);
                                    Log.Information($"Added RNNoise noise suppression filter to {sourceName}");
                                }
                                catch (Exception ex)
                                {
                                    Log.Warning($"Failed to add noise suppression filter to {sourceName}: {ex.Message}");
                                }
                            }

                            Log.Information($"Added input device: {deviceSetting.Id} as {sourceName} with volume {deviceSetting.Volume}");
                        }
                    }
                }

                // Always add desktop audio sources - they serve as fallback until game hooks in GameOnly/GameAndDiscord modes
                if (Settings.Instance.OutputDevices != null && Settings.Instance.OutputDevices.Count > 0)
                {
                    foreach (var deviceSetting in Settings.Instance.OutputDevices)
                    {
                        if (!string.IsNullOrEmpty(deviceSetting.Id))
                        {
                            string sourceName = ObsName(slot, $"DesktopAudio_{pl.DesktopSources.Count + 1}");
                            var desktopSource = deviceSetting.Id == "default"
                                ? AudioOutputCapture.FromDefault(sourceName)
                                : AudioOutputCapture.FromDevice(deviceSetting.Id, sourceName);

                            SetSourceVolume(desktopSource, deviceSetting.Volume * eff.VolumeMultiplier);

                            // The game may already have hooked before this source existed; mute it as the hook would
                            if (audioOutputMode != AudioOutputMode.All && !pl.EnableSeparateAudioTracks &&
                                pl.GameCapture?.IsHooked == true)
                                desktopSource.IsMuted = true;

                            pl.MainScene!.AddSource(desktopSource);
                            pl.DesktopSources.Add(desktopSource);

                            Log.Information($"Added output device: {deviceSetting.Name} ({deviceSetting.Id}) as {sourceName} with volume {deviceSetting.Volume}");
                        }
                    }
                }

                // In GameAndDiscord mode, capture voice-chat apps (see ShouldMuteVoiceChat for when they're muted).
                // On separate tracks they record even without a game (e.g. the always-on buffer); in one shared mix
                // they only make sense once a game can hook. Apps launched mid-recording come via OnVoiceChatAppStarted.
                if (audioOutputMode == AudioOutputMode.GameAndDiscord && (pl.GameCapture != null || pl.EnableSeparateAudioTracks))
                {
                    bool muted = ShouldMuteVoiceChat(pl, pl.GameCapture?.IsHooked == true);
                    foreach (var app in VoiceChatApps)
                        TryAddVoiceChatSource(pl, app, muted);
                }
            }
        }

        /// <summary>
        /// Sets a source's volume multiplier. ObsKit's <c>Volume</c> setter clamps to 0–1, so boosts above 100% are set in dB.
        /// </summary>
        private static void SetSourceVolume(Source source, float multiplier) =>
            source.VolumeDb = multiplier > 0 ? 20f * MathF.Log10(multiplier) : float.NegativeInfinity;

        /// <summary>
        /// Routes every audio source to its mixer tracks and creates one AAC encoder per recorded track.
        /// Returns the output's track mask and the track names shown in the editor.
        /// </summary>
        private static (uint TracksMask, List<string> TrackNames) CreateAudioEncoders(int slot, SessionPipeline pl)
        {
            bool separateTracks = pl.EnableSeparateAudioTracks;
            pl.AudioEncoders.Clear();
            var actualAudioTrackNames = new List<string>();
            int recordingAudioKbps = GetRecordingAudioBitrateKbps();

            if (!separateTracks)
            {
                const uint singleTrackMask = 1u;
                ApplyAudioTrackMask(pl.MicSources, singleTrackMask, "microphone");
                ApplyAudioTrackMask(pl.DesktopSources, singleTrackMask, "desktop");
                if (pl.GameCapture != null)
                    ApplyAudioTrackMask(pl.GameCapture, singleTrackMask, "game");
                foreach (var (voiceName, _, voiceSource) in EnumerateVoiceChatSources())
                    ApplyAudioTrackMask(voiceSource, singleTrackMask, voiceName);

                actualAudioTrackNames.Add("Full Mix");
                pl.AudioEncoders.Add(AudioEncoder.CreateAac(ObsName(slot, "Full Mix"), recordingAudioKbps, 0));
                return (1u, actualAudioTrackNames);
            }

            var inputDevices = Settings.Instance.InputDevices ?? new List<DeviceSetting>();
            for (int i = 0; i < pl.MicSources.Count; i++)
            {
                uint mask = i < inputDevices.Count
                    ? SanitizeAudioTrackMask(inputDevices[i].AudioTrackMask)
                    : 1u;
                ApplyAudioTrackMask(pl.MicSources[i], mask, $"microphone {i + 1}");
            }

            var outputDevices = Settings.Instance.OutputDevices ?? new List<DeviceSetting>();
            for (int i = 0; i < pl.DesktopSources.Count; i++)
            {
                uint mask = i < outputDevices.Count
                    ? SanitizeAudioTrackMask(outputDevices[i].AudioTrackMask)
                    : 1u;
                ApplyAudioTrackMask(pl.DesktopSources[i], mask, $"desktop {i + 1}");
            }

            if (pl.GameCapture != null)
            {
                ApplyAudioTrackMask(
                    pl.GameCapture,
                    SanitizeAudioTrackMask(Settings.Instance.GameAudioTrackMask),
                    "game");
            }

            uint voiceMask = SanitizeAudioTrackMask(Settings.Instance.DiscordAudioTrackMask);
            pl.VoiceChatMixerMask = voiceMask;
            foreach (var (voiceName, _, voiceSource) in EnumerateVoiceChatSources())
                ApplyAudioTrackMask(voiceSource, voiceMask, voiceName);

            uint recordingTracksMask = AudioTrackLayout.ComputeTracksMask(
                inputDevices,
                outputDevices,
                gameMask: pl.GameCapture != null ? Settings.Instance.GameAudioTrackMask : null,
                voiceMask: EnumerateVoiceChatSources().Any() ? voiceMask : null);

            foreach (string trackName in AudioTrackLayout.ResolveTrackNames(Settings.Instance.RecordingAudioTrackNames))
            {
                pl.AudioEncoders.Add(AudioEncoder.CreateAac(ObsName(slot, trackName), recordingAudioKbps, actualAudioTrackNames.Count));
                actualAudioTrackNames.Add(trackName);
            }

            Log.Information(
                $"Multi-track recording: output mask 0x{recordingTracksMask:X}, {AudioTrackLayout.MaxTracks} encoder(s).");

            return (recordingTracksMask, actualAudioTrackNames);
        }

        /// <summary>Creates the replay buffer and/or session output for the recording mode. Returns the session file path, if any.</summary>
        private static string? CreateOutputs(int slot, SessionPipeline pl, EffectiveRecordingSettings eff, string name, uint recordingTracksMask)
        {
            bool isReplayBufferMode = eff.RecordingMode == RecordingMode.Buffer;
            bool isSessionMode = eff.RecordingMode == RecordingMode.Session;
            bool isHybridMode = eff.RecordingMode == RecordingMode.Hybrid;

            // Paths for session recordings and buffer, organized by game
            string sanitizedGameName = StorageService.SanitizeGameNameForFolder(name);
            string sessionDir = Path.Combine(Settings.Instance.ContentFolder, FolderNames.Sessions, sanitizedGameName);
            string bufferDir = Path.Combine(Settings.Instance.ContentFolder, FolderNames.Buffers, sanitizedGameName);
            if (!Directory.Exists(sessionDir)) Directory.CreateDirectory(sessionDir);
            if (!Directory.Exists(bufferDir)) Directory.CreateDirectory(bufferDir);

            string? videoOutputPath = null; // only set for session/hybrid session output

            // Configure outputs depending on mode
            if (isReplayBufferMode || isHybridMode)
            {
                uint bufferTracksMask = recordingTracksMask;

                pl.BufferOutput = new ReplayBuffer(ObsName(slot, "replay_buffer"), eff.ReplayBufferDuration, eff.ReplayBufferMaxSize);
                pl.BufferOutput.SetDirectory(bufferDir);
                pl.BufferOutput.SetFilenameFormat("%CCYY-%MM-%DD_%hh-%mm-%ss");
                pl.BufferOutput.Update(s => s.Set("extension", "mp4").Set("tracks", (long)bufferTracksMask));

                if (pl.RecordingCanvas != null)
                    pl.BufferOutput.WithVideoEncoder(pl.VideoEncoder!, pl.RecordingCanvas);
                else
                    pl.BufferOutput.WithVideoEncoder(pl.VideoEncoder!);

                for (int t = 0; t < pl.AudioEncoders.Count; t++)
                {
                    pl.BufferOutput.WithAudioEncoder(pl.AudioEncoders[t], track: t);
                }

                int bufferSlot = slot;
                pl.ReplaySavedHandler = (sender, e) => OnReplaySaved(bufferSlot, sender, e);
                pl.BufferStoppedHandler = (sender, e) => OnOutputStopped(bufferSlot, sender, e);
                pl.BufferOutput.Saved += pl.ReplaySavedHandler;
                pl.BufferOutput.Stopped += pl.BufferStoppedHandler;
            }

            if (isSessionMode || isHybridMode)
            {
                videoOutputPath = $"{sessionDir}/{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.mp4";

                uint recordTracksMask = recordingTracksMask;

                bool useHybridMp4 = true;
                pl.SessionOutput = new RecordingOutput($"simple_output_{slot}", videoOutputPath);
                try
                {
                    pl.SessionOutput.SetFormat(RecordingFormat.HybridMp4);
                }
                catch (NotSupportedException)
                {
                    useHybridMp4 = false;
                }
                Log.Information($"Using recording output type: {(useHybridMp4 ? "mp4_output" : "ffmpeg_muxer")} (Hybrid MP4: {useHybridMp4})");
                pl.SessionOutput.Update(s => s.Set("tracks", (long)recordTracksMask));

                if (pl.RecordingCanvas != null)
                    pl.SessionOutput.WithVideoEncoder(pl.VideoEncoder!, pl.RecordingCanvas);
                else
                    pl.SessionOutput.WithVideoEncoder(pl.VideoEncoder!);

                for (int t = 0; t < pl.AudioEncoders.Count; t++)
                {
                    pl.SessionOutput.WithAudioEncoder(pl.AudioEncoders[t], track: t);
                }

                int sessionSlot = slot;
                pl.SessionStoppedHandler = (sender, e) => OnOutputStopped(sessionSlot, sender, e);
                pl.SessionOutput.Stopped += pl.SessionStoppedHandler;
            }

            return videoOutputPath;
        }

        /// <summary>
        /// Starts the session output, then the replay buffer, playing the start sound once.
        /// Returns false, after showing an error and cleaning up the slot, if either fails to start.
        /// </summary>
        private static bool StartOutputs(int slot, SessionPipeline pl, bool alwaysOn, string? hdrEncoderId, out DateTime? startTime, out string? failedHdrEncoderId)
        {
            startTime = null;
            failedHdrEncoderId = null;
            bool hasPlayedStartSound = false;

            // An HDR start that fails is retried in SDR by the caller, so it shows no error and keeps the reservation
            bool DeferToSdrRetry(out string? failedEncoderId)
            {
                failedEncoderId = null;
                if (hdrEncoderId == null)
                    return false;
                lock (_hdrStartFailedEncoders)
                    _hdrStartFailedEncoders.Add(hdrEncoderId);
                failedEncoderId = hdrEncoderId;
                CleanupPartialSlot(slot, clearPreRecording: false);
                return true;
            }

            if (pl.SessionOutput != null)
            {
                if (!pl.SessionOutput.Start())
                {
                    string error = pl.SessionOutput.LastError ?? "Unknown error";
                    Log.Error($"Failed to start recording: {error}");
                    if (DeferToSdrRetry(out failedHdrEncoderId))
                        return false;
                    // Stop game detection from retrying every poll until the user switches foreground window
                    GameDetectionService.PreventRetryRecording = true;
                    Task.Run(() => ShowModal("錄影失敗", "無法開始錄影，詳細原因請查看日誌。", "error"));
                    Task.Run(() => PlaySound("error", 500));
                    ClearPendingPreRecordingForSlot(slot);
                    CleanupPartialSlot(slot);
                    return false;
                }

                // Set the exact start time for session recording (Full Session has bookmarks)
                startTime = DateTime.Now;
                _ = Task.Run(() => PlaySound("start"));
                hasPlayedStartSound = true;

                Log.Information("Session recording started successfully");
            }

            if (pl.BufferOutput != null)
            {
                if (!pl.BufferOutput.Start())
                {
                    string error = pl.BufferOutput.LastError ?? "Unknown error";
                    Log.Error($"Failed to start replay buffer (slot {slot}): {error}");
                    // A session output that already started means the encoder works, so HDR isn't the cause
                    if (pl.SessionOutput == null && DeferToSdrRetry(out failedHdrEncoderId))
                        return false;
                    if (!alwaysOn)
                    {
                        GameDetectionService.PreventRetryRecording = true;
                        Task.Run(() => ShowModal("重播緩衝失敗", "無法啟動重播緩衝，詳細原因請查看日誌。", "error"));
                        Task.Run(() => PlaySound("error", 500));
                        ClearPendingPreRecordingForSlot(slot);
                    }
                    CleanupPartialSlot(slot, clearPreRecording: !alwaysOn);
                    return false;
                }

                if (!hasPlayedStartSound && !alwaysOn)
                {
                    _ = Task.Run(() => PlaySound("start"));
                    hasPlayedStartSound = true;
                }

                Log.Information("Replay buffer started successfully (slot {Slot})", slot);
            }

            return true;
        }
    }
}
