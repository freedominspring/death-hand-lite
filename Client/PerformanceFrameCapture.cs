using System;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private int performanceDetailedFrameCaptureDepth;

        private static bool PerformanceNeedsDetailedFrameScene(bool menuVisible, bool diagnosticOverlay,
            bool diagnosticComposition, bool explicitCapture)
        {
            // Menu production rendering reads GameForm state directly, even with the FPS overlay.
            return explicitCapture || diagnosticComposition || (!menuVisible && diagnosticOverlay);
        }

        private bool PerformanceShouldCaptureDetailedFrameScene(bool menuVisible)
        {
            return PerformanceNeedsDetailedFrameScene(menuVisible, profile != null && profile.DiagnosticOverlay,
                DeadSignalOpenGlProductionPresentFlags.IsTruthy(Environment.GetEnvironmentVariable(
                    DeadSignalOpenGlProductionPresentFlags.DiagnosticComposition)),
                performanceDetailedFrameCaptureDepth > 0);
        }

        // Diagnostics/export consumers can request one complete snapshot without changing production policy.
        private DeadSignalFrameScene PerformanceCaptureDetailedFrameScene(bool menuVisible)
        {
            performanceDetailedFrameCaptureDepth++;
            try { return CaptureFrameScene(menuVisible); }
            finally { performanceDetailedFrameCaptureDepth--; }
        }

        internal static void RunPerformanceFrameCaptureSelfTest()
        {
            foreach (NativeMenuPage page in Enum.GetValues(typeof(NativeMenuPage)))
            {
                foreach (bool overlay in new[] { false, true })
                {
                    if (PerformanceNeedsDetailedFrameScene(true, overlay, false, false))
                        throw new InvalidOperationException("Production menu requested detailed world records: " + page);
                    if (!PerformanceNeedsDetailedFrameScene(true, overlay, false, true))
                        throw new InvalidOperationException("Explicit diagnostic capture lost menu records: " + page);
                    if (!PerformanceNeedsDetailedFrameScene(true, overlay, true, false))
                        throw new InvalidOperationException("Diagnostic composition lost menu records: " + page);
                }
            }
            if (PerformanceNeedsDetailedFrameScene(false, false, false, false))
                throw new InvalidOperationException("Production gameplay requested diagnostic records.");
            if (!PerformanceNeedsDetailedFrameScene(false, true, false, false))
                throw new InvalidOperationException("Live diagnostic renderer lost gameplay records.");
            if (!PerformanceNeedsDetailedFrameScene(false, false, true, false))
                throw new InvalidOperationException("Explicit composition lost gameplay records.");
            Console.WriteLine("Performance frame capture PASS: all menu pages lightweight, explicit capture/composition and gameplay diagnostic consumers retained.");
        }
    }
}

