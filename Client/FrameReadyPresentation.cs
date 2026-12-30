using System;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private DeadSignalRenderPresentContext CurrentPresentContext()
        {
            bool gpuCapture = renderer is ExperimentalGpuDeadSignalRenderer && DeadSignalOpenGlRuntimeCompatibility.CanRecordGameplay;
            bool menu = IsMenuVisible();
            var context = new DeadSignalRenderPresentContext(frame, gameRect, running && !menu,
                this, IsMenuVisible(), currentFrameScene,
                profile != null ? Profile.RenderScaleValue(profile.RenderScale) : 1.0,
                profile != null ? profile.TextureFiltering : DeadSignalRendererSettings.FilterNearest,
                profile != null && profile.DiagnosticOverlay, profile == null || profile.VSync,
                smpDirectFrame != null && smpDirectFrame.Ready ? smpDirectFrame : null,
                shooterDirectFrame != null && shooterDirectFrame.Ready ? shooterDirectFrame : null);
            if (gpuCapture && WindowState != FormWindowState.Minimized) {
                if (menu) context.WindowFrame = CaptureMenuFrame();
                else {
                    context.WindowOverlay = CaptureGameplayWindowOverlay();
                    context.WindowOverlayRevision = captureWindowOverlayRevision;
                }
            }
            return context;
        }

        private bool PresentReadyGameplayFrame()
        {
            var gpu = renderer as ExperimentalGpuDeadSignalRenderer;
            if (gpu == null) return false;
            if ((!running && !IsMenuVisible()) || WindowState == FormWindowState.Minimized)
            {
                gpu.SuspendLivePresentation();
                return false;
            }

            long start = performance.BeginSection("paint_present");
            bool success = false;
            try
            {
                success = gpu.TryPresentLive(CurrentPresentContext());
                if (success)
                {
                    if (running && !IsMenuVisible()) AcknowledgeGameplayPresent();
                    ProcessRendererNotices();
                }
                return success;
            }
            finally
            {
                performance.EndSection("paint_present", start);
                if (success) performance.RecordPresent(true);
            }
        }

        private void AcknowledgeGameplayPresent()
        {
            presentedFrameSerial = generatedFrameSerial;
            gameplayPaintStallTimer = 0.0;
            rendererFallbackStrikeCount = 0;
            if (IsExplorationSmp() && explorationSmpAwaitingPresent)
            {
                explorationSmpAwaitingPresent = false;
                WriteExplorationSmpLaunchDiagnostic("first_present_returned", "", false);
            }
        }

        private void ProcessRendererNotices()
        {
            string notice = DeadSignalRendererSettings.ConsumeNotice();
            if (!string.IsNullOrWhiteSpace(notice))
            {
                menuStatus = notice;
                if (running && !paused && !gameOver) SetMessage(notice, 2.2);
            }
            DrainRendererFallbackDiagnostics();
        }
    }
}
