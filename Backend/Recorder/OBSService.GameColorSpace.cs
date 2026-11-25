#if WINDOWS
using ObsKit.NET.Sources;
using Segra.Backend.Windows.Display;
using Serilog;
#endif

namespace Segra.Backend.Recorder
{
    // How game capture reads a 10-bit swapchain on an HDR monitor. OBS can't tell HDR from 10-bit SDR there and
    // defaults to sRGB, which records HDR games washed out. Port of upstream d796abf for the fork's slots.
    public static partial class OBSService
    {
        // Held while disposing a slot's game capture or reference capture, so the check never screenshots a freed source
        private static readonly object _colorSpaceCheckLock = new();

#if WINDOWS
        /// <summary>
        /// HDR state of the monitor a slot's game is on, for slots that don't own the global canvas (whose
        /// decision comes from <see cref="DecideHdrForGlobalCanvas"/>).
        /// </summary>
        private static bool IsSlotGameOnHdrDisplay(int slot)
        {
            try
            {
                string? deviceId = DisplayService.GetDeviceIdForWindow(WindowUtils.TryGetPreRecordingWindowHandle(slot: slot))
                    ?? GetCaptureTargetDeviceId();
                return DisplayConfigService.IsDisplayHdrActive(deviceId);
            }
            catch (Exception ex)
            {
                Log.Warning($"HDR display check for slot {slot} failed, treating the game as SDR: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// On an HDR monitor, reads the game's 10-bit output as Rec.2100 PQ: kept as HDR on an HDR canvas,
        /// tone-mapped by OBS on an SDR one. The check after hooking switches 10-bit SDR games back to sRGB.
        /// </summary>
        private static void ApplyGameCaptureHdrColorSpace(int slot, SessionPipeline pl, bool gameOnHdrDisplay, bool hdrCanvas)
        {
            pl.GameOnHdrDisplay = gameOnHdrDisplay;
            pl.ColorSpaceCheckStarted = false;
            if (!gameOnHdrDisplay || pl.GameCapture == null)
                return;

            pl.GameCapture.SetRgb10A2ColorSpace(GameCapture.Rgb10A2ColorSpace.Pq2100);
            Log.Information(hdrCanvas
                ? "Game capture color space set to Rec.2100 PQ (HDR)"
                : $"Game capture color space set to Rec.2100 PQ for slot {slot}; tone-mapped to SDR");
        }

        /// <summary>
        /// Once per game capture, on its first hook: game capture can't tell 10-bit HDR from 10-bit SDR, but
        /// window capture gets the frame from DWM with the real color space applied. A temporary window capture,
        /// placed off-canvas so it never shows in the video, is the reference.
        /// </summary>
        private static void StartGameColorSpaceCheck(int slot, GameCapture capture)
        {
            var pl = Pipeline(slot);
            if (!pl.GameOnHdrDisplay || pl.ColorSpaceCheckStarted || pl.GameCapture != capture)
                return;
            pl.ColorSpaceCheckStarted = true;

            string? exe = Path.GetFileName(capture.HookedExecutable?.Trim());
            if (string.IsNullOrEmpty(exe))
            {
                Log.Information("Game capture color space not checked: hooked executable unknown; keeping Rec.2100 PQ");
                return;
            }

            // Not from the hook signal's thread: creating a source there can stall OBS's tick
            _ = Task.Run(() => CheckGameColorSpace(slot, pl, capture, $"*:*:{exe}"));
        }

        private static void CheckGameColorSpace(int slot, SessionPipeline pl, GameCapture capture, string windowSpec)
        {
            const int delayMs = 250;
            const double minContrast = 6;
            const double matchDiff = 5;
            string? lastDiffs = null;

            try
            {
                if (!AddColorCheckSource(slot, pl, capture, windowSpec))
                    return;

                for (var deadline = DateTime.UtcNow.AddSeconds(60); DateTime.UtcNow < deadline;)
                {
                    Thread.Sleep(delayMs);
                    var pq = SampleCaptures(pl, capture);
                    if (pq == null) return;
                    if (pq.Value.Contrast < minContrast) continue;

                    double hdrDiff = GridDiff(LumaGrid(pq.Value.Game, 1, null), pq.Value.Window);
                    if (hdrDiff <= matchDiff)
                    {
                        Log.Information($"Slot {slot}: game capture color space matches window capture (difference {hdrDiff:F1})");
                        return;
                    }

                    // Motion can offset the captures by a frame, so only test sRGB when the image looks SDR
                    double sdrDiff = SdrDiff(pq.Value.Game, pq.Value.Window);
                    lastDiffs = $" (difference {hdrDiff:F1} as HDR, {sdrDiff:F1} as SDR)";
                    if (sdrDiff >= hdrDiff) continue;

                    if (!SetCheckedColorSpace(pl, capture, GameCapture.Rgb10A2ColorSpace.Srgb)) return;
                    Thread.Sleep(delayMs);
                    var srgb = SampleCaptures(pl, capture);
                    if (srgb == null) return;
                    double srgbDiff = SdrDiff(srgb.Value.Game, srgb.Value.Window);
                    if (srgbDiff <= matchDiff && srgbDiff < sdrDiff / 2)
                    {
                        Log.Information($"Slot {slot}: game output is 10-bit SDR; game capture color space set to sRGB (difference {srgbDiff:F1}, {sdrDiff:F1} as PQ)");
                        return;
                    }
                    if (!SetCheckedColorSpace(pl, capture, GameCapture.Rgb10A2ColorSpace.Pq2100)) return;

                    if (sdrDiff <= matchDiff)
                    {
                        Log.Information($"Slot {slot}: game output is SDR; game capture color space matches window capture (difference {sdrDiff:F1})");
                        return;
                    }
                }
                Log.Information($"Slot {slot}: game capture color space could not be checked against window capture{lastDiffs}; keeping Rec.2100 PQ");
            }
            catch (Exception ex)
            {
                Log.Warning($"Game capture color space check failed for slot {slot}: {ex.Message}");
            }
            finally
            {
                // Also how an unhook ends the check: the next sample sees it and returns. Unhook handlers don't
                // dispose this themselves, since they can run on OBS's graphics thread while a screenshot waits for it.
                DisposeColorCheckSource(pl);
            }
        }

        private static bool AddColorCheckSource(int slot, SessionPipeline pl, GameCapture capture, string windowSpec)
        {
            lock (_colorSpaceCheckLock)
            {
                if (pl.GameCapture != capture || !capture.IsHooked || pl.MainScene == null)
                    return false;

                var source = new WindowCapture(ObsName(slot, "colorcheck"), windowSpec);
                // Auto picks BitBlt for game window classes (black frames); force WGC and match by exe
                source.Update(s => s.Set("method", 2).Set("priority", 2).Set("cursor", false));
                pl.ColorCheckSource = source;
                // Window capture only delivers frames while it's shown, so it goes in the scene, outside the canvas
                pl.ColorCheckItem = pl.MainScene.AddSource(source);
                pl.ColorCheckItem.SetPosition(65536, 65536);
                Log.Information($"Window capture (WGC) added off-canvas to check the game capture color space: {windowSpec}");
                return true;
            }
        }

        private static void DisposeColorCheckSource(SessionPipeline pl)
        {
            lock (_colorSpaceCheckLock)
            {
                var item = pl.ColorCheckItem;
                var source = pl.ColorCheckSource;
                pl.ColorCheckItem = null;
                pl.ColorCheckSource = null;

                if (item != null)
                {
                    try
                    {
                        item.Remove();
                        item.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Log.Warning($"Failed to remove color check window capture item: {ex.Message}");
                    }
                }

                if (source != null)
                {
                    try
                    {
                        source.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Log.Warning($"Failed to dispose color check window capture: {ex.Message}");
                    }
                }
            }
        }

        private static bool SetCheckedColorSpace(SessionPipeline pl, GameCapture capture, GameCapture.Rgb10A2ColorSpace colorSpace)
        {
            lock (_colorSpaceCheckLock)
            {
                if (pl.GameCapture != capture)
                    return false;
                capture.SetRgb10A2ColorSpace(colorSpace);
                return true;
            }
        }

        // Frames are downsampled to 128x72 pixels and compared as 32x18 cell averages, so the cursor and small motion don't count
        private const int SampleW = 128, SampleH = 72, GridW = 32, GridH = 18;

        private static (byte[] Game, double[] Window, double Contrast)? SampleCaptures(SessionPipeline pl, GameCapture capture)
        {
            ScreenshotData? game, window;
            lock (_colorSpaceCheckLock)
            {
                if (pl.GameCapture != capture || !capture.IsHooked || pl.ColorCheckSource is not { } windowSource)
                    return null;
                game = capture.TakeScreenshot();
                window = windowSource.TakeScreenshot();
            }

            var gameSamples = SamplePixels(game);
            var windowSamples = SamplePixels(window);
            if (gameSamples == null || windowSamples == null)
                return (Array.Empty<byte>(), Array.Empty<double>(), 0);

            var windowGrid = LumaGrid(windowSamples, 1, null);
            double mean = windowGrid.Average();
            double contrast = Math.Sqrt(windowGrid.Average(v => (v - mean) * (v - mean)));
            return (gameSamples, windowGrid, contrast);
        }

        // DWM puts SDR white at the Windows SDR brightness, so fit that ratio
        private static double SdrDiff(byte[] game, double[] window)
        {
            double best = double.MaxValue;
            for (double k = 0.2; k <= 4; k *= 1.05)
                best = Math.Min(best, GridDiff(LumaGrid(game, k, SdrThroughWindowCapture), window));
            return best;
        }

        // OBS's Reinhard tone map, applied in Rec.2020
        private static void SdrThroughWindowCapture(ref double r, ref double g, ref double b, double k)
        {
            r = SrgbToLinear(r) * k;
            g = SrgbToLinear(g) * k;
            b = SrgbToLinear(b) * k;
            double r2 = Tonemap(0.627403895934699 * r + 0.329283038377884 * g + 0.0433130656874172 * b);
            double g2 = Tonemap(0.0690972893582321 * r + 0.919540395075459 * g + 0.0113623155663092 * b);
            double b2 = Tonemap(0.0163914388751503 * r + 0.0880133078772257 * g + 0.895595253247624 * b);
            r = LinearToSrgb(1.66049100210843 * r2 - 0.58764113878855 * g2 - 0.0728498633198849 * b2);
            g = LinearToSrgb(-0.124550474521591 * r2 + 1.13289989712596 * g2 - 0.00834942260436948 * b2);
            b = LinearToSrgb(-0.0181507633549053 * r2 - 0.100578898008007 * g2 + 1.11872966136291 * b2);

            static double Tonemap(double x)
            {
                x = Math.Clamp(x / (x + 1), 0, 1);
                return SrgbToLinear(Math.Pow(x, 1 / 2.4));
            }
        }

        private static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        private static double LinearToSrgb(double c)
        {
            c = Math.Clamp(c, 0, 1);
            return c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
        }

        private delegate void PixelTransform(ref double r, ref double g, ref double b, double k);

        private static double GridDiff(double[] a, double[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; i++)
                sum += Math.Abs(a[i] - b[i]);
            return sum / a.Length;
        }

        private static byte[]? SamplePixels(ScreenshotData? shot)
        {
            if (shot == null || shot.Width == 0 || shot.Height == 0)
                return null;

            var samples = new byte[SampleW * SampleH * 3];
            for (int sy = 0; sy < SampleH; sy++)
            {
                int y = (int)((sy + 0.5) * shot.Height / SampleH);
                for (int sx = 0; sx < SampleW; sx++)
                {
                    int x = (int)((sx + 0.5) * shot.Width / SampleW);
                    int i = (y * (int)shot.Width + x) * 4;
                    int o = (sy * SampleW + sx) * 3;
                    samples[o] = shot.Pixels[i + 2];
                    samples[o + 1] = shot.Pixels[i + 1];
                    samples[o + 2] = shot.Pixels[i];
                }
            }
            return samples;
        }

        private static double[] LumaGrid(byte[] samples, double k, PixelTransform? transform)
        {
            var grid = new double[GridW * GridH];
            for (int sy = 0; sy < SampleH; sy++)
            {
                int row = sy * GridH / SampleH * GridW;
                for (int sx = 0; sx < SampleW; sx++)
                {
                    int o = (sy * SampleW + sx) * 3;
                    double r = samples[o] / 255.0, g = samples[o + 1] / 255.0, b = samples[o + 2] / 255.0;
                    transform?.Invoke(ref r, ref g, ref b, k);
                    grid[row + sx * GridW / SampleW] += (r * 0.2126 + g * 0.7152 + b * 0.0722) * 255;
                }
            }
            double perCell = SampleW / GridW * (SampleH / GridH);
            for (int i = 0; i < grid.Length; i++)
                grid[i] /= perCell;
            return grid;
        }
#endif
    }
}
