using Segra.Backend.Core.Models;
using Serilog;
using System.Diagnostics;
#if WINDOWS
using System.Runtime.InteropServices;
using static Segra.Backend.Shared.GeneralUtils;
#endif

namespace Segra.Backend.Recorder
{
    // GPU scheduling priority while recording, so a GPU-bound game in the foreground can't starve the capture.
    public static partial class OBSService
    {
#if WINDOWS
        private enum GpuSchedulingClass { Idle, BelowNormal, Normal, AboveNormal, High, Realtime }

        [LibraryImport("gdi32.dll")]
        private static partial int D3DKMTGetProcessSchedulingPriorityClass(nint process, out GpuSchedulingClass priorityClass);

        [LibraryImport("gdi32.dll")]
        private static partial int D3DKMTSetProcessSchedulingPriorityClass(nint process, GpuSchedulingClass priorityClass);

        private static readonly object _gpuPriorityLock = new();
        // The class libobs picked at device creation, put back when the last recording stops; null while not raised
        private static GpuSchedulingClass? _idleGpuSchedulingClass;

        private static void SetGpuSchedulingClass(GpuSchedulingClass priorityClass)
        {
            using var process = Process.GetCurrentProcess();
            if (D3DKMTGetProcessSchedulingPriorityClass(process.Handle, out var current) == 0 && current == priorityClass)
                return;

            int status = D3DKMTSetProcessSchedulingPriorityClass(process.Handle, priorityClass);
            if (status == 0)
                Log.Information($"GPU priority set to {priorityClass}");
            else
                Log.Warning($"Failed to set GPU priority to {priorityClass}: 0x{status:X8}");
        }
#endif

        // libobs picks High under hardware-accelerated GPU scheduling, which lets a GPU-bound game in the foreground delay the capture
        private static void SetRecordingGpuPriority(bool recording)
        {
#if WINDOWS
            lock (_gpuPriorityLock)
            {
                if (recording)
                {
                    // libobs never changes the class on Intel adapters
                    if (AppState.Instance.GpuVendor == GpuVendor.Intel)
                        return;

                    if (_idleGpuSchedulingClass == null)
                    {
                        using var process = Process.GetCurrentProcess();
                        if (D3DKMTGetProcessSchedulingPriorityClass(process.Handle, out var current) != 0)
                            return;
                        _idleGpuSchedulingClass = current;
                    }
                    SetGpuSchedulingClass(Settings.Instance.GpuPriority == GpuPriority.Realtime ? GpuSchedulingClass.Realtime : GpuSchedulingClass.High);
                }
                else if (_idleGpuSchedulingClass is { } idle)
                {
                    _idleGpuSchedulingClass = null;
                    SetGpuSchedulingClass(idle);
                }
            }
#endif
        }

        /// <summary>Applies a changed GPU priority setting to recordings already running.</summary>
        public static void ApplyGpuPrioritySetting()
        {
#if WINDOWS
            lock (_gpuPriorityLock)
            {
                if (_idleGpuSchedulingClass != null)
                    SetRecordingGpuPriority(true);
            }
#endif
        }
    }
}
