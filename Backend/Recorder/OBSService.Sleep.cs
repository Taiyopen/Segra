using Serilog;

namespace Segra.Backend.Recorder
{
    // Recording around a system sleep: every slot and the always-on buffer stop before the PC sleeps,
    // and nothing starts until a short while after it wakes.
    public static partial class OBSService
    {
        // On wake libobs would encode every frame interval it slept through.
        // An Environment.TickCount64 deadline, which counts time asleep, so a lost wake notice can't hold it for long.
        private static long _sleepHoldUntil;
        private const int SleepHoldMs = 60000;
        // Windows waits about two seconds for a suspend notification
        private const int SuspendStopTimeoutMs = 1500;
        // Lets audio devices and the graphics driver come back before the always-on buffer restarts
        private const int ResumeSettleMs = 10000;

        private static bool IsHeldForSleep => Environment.TickCount64 < Volatile.Read(ref _sleepHoldUntil);

        public static void OnSystemSuspend()
        {
            Volatile.Write(ref _sleepHoldUntil, Environment.TickCount64 + SleepHoldMs);
            Task.Run(() => StopForSleepAsync(resumed: false)).Wait(SuspendStopTimeoutMs);
        }

        public static void OnSystemResume()
        {
            long hold = Environment.TickCount64 + SleepHoldMs;
            Volatile.Write(ref _sleepHoldUntil, hold);
            _ = Task.Run(async () =>
            {
                await StopForSleepAsync(resumed: true);
                await Task.Delay(ResumeSettleMs);

                // Unless the system went to sleep again meanwhile
                if (Interlocked.CompareExchange(ref _sleepHoldUntil, 0, hold) == hold)
                    SyncAlwaysOnBuffer();
            });
        }

        // Force-stopped: after a sleep a normal stop first encodes every frame it skipped
        private static async Task StopForSleepAsync(bool resumed)
        {
            try
            {
                await _stopRecordingSemaphore.WaitAsync();
                try
                {
                    for (int slot = 0; slot < MaxSessionSlots; slot++)
                    {
                        var pl = Pipeline(slot);
                        bool bufferActive = pl.BufferOutput?.IsActive == true;
                        bool sessionActive = pl.SessionOutput?.IsActive == true;
                        if (!bufferActive && !sessionActive)
                            continue;

                        if (resumed)
                            Log.Warning("The recorder ran through the sleep on slot {Slot}; force-stopping it", slot);

                        // A stop for sleep is not a failure: no error modal
                        Interlocked.Exchange(ref pl.UnexpectedStopHandled, 1);
                        if (bufferActive)
                            pl.BufferOutput!.ForceStop();
                        if (sessionActive)
                            pl.SessionOutput!.ForceStop();
                    }

                    if (_alwaysOnBuffer != null)
                        await StopAlwaysOnBufferAsync(failed: false);
                }
                finally
                {
                    _stopRecordingSemaphore.Release();
                }

                // Saves what was recorded, and cancels recordings waiting to start
                await StopRecording();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to stop recording for the system sleep");
            }
        }
    }
}
