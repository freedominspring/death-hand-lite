using System;
using System.Collections.Generic;

namespace DeadSignalNative
{
    internal sealed class SmpJumpInput
    {
        private bool lastHeld;
        private double buffer, grace;
        internal void Reset() { lastHeld = false; buffer = grace = 0; }
        internal bool Advance(double dt, bool held, bool grounded)
        {
            buffer = Math.Max(0, buffer - dt);
            grace = grounded ? 0.09 : Math.Max(0, grace - dt);
            if (held && !lastHeld) buffer = 0.12;
            lastHeld = held;
            if ((held && grounded) || (buffer > 0 && grace > 0))
            {
                buffer = grace = 0;
                return true;
            }
            return false;
        }
    }

    internal sealed partial class GameForm
    {
        private bool smpRequireAuthoritativeTerrain, smpAwaitingGround, smpArrivalNeedsSupport;
        private readonly SmpJumpInput smpJumpInput = new SmpJumpInput();
        private long smpMovementSequence;
        private bool smpBuildMouseHeld;
        private double smpPlaceRepeat, smpMiningHintCooldown;
        private double smpVelocityX, smpVelocityZ;

        private Dictionary<string, object> CaptureSmpMovement()
        {
            return new Dictionary<string, object> {
                { "x", explorationSmpX }, { "y", explorationSmpY }, { "z", explorationSmpZ },
                { "sequence", ++smpMovementSequence }
            };
        }

        private bool SmpKnownBlock(int x, int y, int z)
        {
            if (!smpRequireAuthoritativeTerrain) return true;
            int cx = SmpFloorDiv(x, 16), cy = SmpFloorDiv(y, 16), cz = SmpFloorDiv(z, 16);
            var chunk = CachedExplorationSmpChunk(cx, cy, cz);
            // The current render chunk can be generated preview data, not a server snapshot.
            return chunk != null && chunk.Blocks != null && chunk.Blocks.Length == 4096;
        }

        private bool SmpBodyTerrainKnown(double x, double y, double z)
        {
            const double eps=SmpPlayability.ContactEpsilon;
            for (int wx = (int)Math.Floor(x - ExplorationSmpPlayerRadius+eps); wx <= (int)Math.Floor(x + ExplorationSmpPlayerRadius-eps); wx++)
            for (int wz = (int)Math.Floor(z - ExplorationSmpPlayerRadius+eps); wz <= (int)Math.Floor(z + ExplorationSmpPlayerRadius-eps); wz++)
            for (int wy = (int)Math.Floor(y - 2+eps); wy <= (int)Math.Floor(y + .65-eps); wy++)
                if (!SmpKnownBlock(wx, wy, wz)) return false;
            return true;
        }

        // Rendering may preview immutable terrain, but movement must not stand on that prediction.
        private int SmpMovementBlock(int x, int y, int z)
        {
            return SmpKnownBlock(x, y, z) ? SmpCollisionBlock(x, y, z) : ExplorationSmpBlocks.Bedrock;
        }

        private void ResetSmpPendingActions()
        {
            CancelSmpMining();
            smpMineBeginPending = smpEditPending = smpWeaponPending = false;
            explorationSmpTownServicePending = false;
            smpBuildMouseHeld = false;
            smpPlaceRepeat = 0;
            smpJumpInput.Reset();
            smpVelocityX=smpVelocityZ=0;
            explorationSmpChunkRefresh.Clear();
            explorationSmpChunkCacheTimer = explorationSmpFullSyncTimer = 0;
        }

        private void BeginSmpArrival(bool needsSupport)
        {
            smpRequireAuthoritativeTerrain = true;
            smpAwaitingGround = true;
            smpArrivalNeedsSupport = needsSupport;
            explorationSmpGrounded = false;
            explorationSmpVerticalVelocity = 0;
            smpJumpInput.Reset();
            smpVelocityX=smpVelocityZ=0;
        }

        private bool TryCompleteSmpArrival()
        {
            if (!SmpBodyTerrainKnown(explorationSmpX, explorationSmpY, explorationSmpZ)) return false;
            if (!SmpPlayability.BodyClear(SmpMovementBlock, explorationSmpX, explorationSmpZ, explorationSmpY, ExplorationSmpPlayerRadius)) return false;
            if (smpArrivalNeedsSupport && !SmpPlayability.FullSupport(SmpMovementBlock, explorationSmpX, explorationSmpZ, explorationSmpY, ExplorationSmpPlayerRadius)) return false;
            smpAwaitingGround = false;
            explorationSmpGrounded = SmpPlayability.FullSupport(SmpMovementBlock, explorationSmpX, explorationSmpZ, explorationSmpY, ExplorationSmpPlayerRadius);
            return true;
        }

        private void RunSmpAirborneArrivalLiveCheck()
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while ((smpAwaitingGround || !explorationSmpGrounded) && DateTime.UtcNow < deadline)
            {
                explorationSmpRequests.Drain();
                UpdateExplorationSmp(1.0 / 60.0);
                System.Threading.Thread.Sleep(16);
            }
            if (smpAwaitingGround || !explorationSmpGrounded ||
                !SmpPlayability.FullSupport(SmpMovementBlock, explorationSmpX, explorationSmpZ, explorationSmpY, ExplorationSmpPlayerRadius))
                throw new InvalidOperationException("Saved airborne join stayed frozen instead of landing on authoritative terrain: awaiting=" + smpAwaitingGround +
                    " grounded=" + explorationSmpGrounded + " known=" + SmpBodyTerrainKnown(explorationSmpX, explorationSmpY, explorationSmpZ) +
                    " supportRequired=" + smpArrivalNeedsSupport + " y=" + explorationSmpY + " status=" + explorationSmpStatus);
            Console.WriteLine("SMP actual client: saved mid-jump rejoin releases loading and lands on server terrain PASS");
        }

        private double ExplorationSmpStableStandingYAt(double x, double z)
        {
            double support;
            if (ExplorationSmpCanStandAt(x, z, explorationSmpY, ExplorationSmpMaxStepUp, out support) && support != double.MinValue) return support;
            return explorationSmpY;
        }

        private static double ExplorationSmpSurfaceStandingYAt(double x, double z)
        {
            int wx = (int)Math.Floor(x), wz = (int)Math.Floor(z);
            string biome = ExplorationSmpWorld.BiomeForChunk(SmpFloorDiv(wx, 16), SmpFloorDiv(wz, 16));
            return ExplorationSmpWorld.SurfaceHeight(wx, wz, biome) + 2.0;
        }

        private bool EnsureExplorationSmpStablePosition(bool force, string statusMessage)
        {
            bool finite = !double.IsNaN(explorationSmpY) && !double.IsInfinity(explorationSmpY) &&
                !double.IsNaN(explorationSmpX) && !double.IsInfinity(explorationSmpX) &&
                !double.IsNaN(explorationSmpZ) && !double.IsInfinity(explorationSmpZ);
            if (!force && finite && explorationSmpY >= ExplorationSmpWorld.MinY + 1) return false;
            explorationSmpGrounded = false;
            if (!finite) { smpAwaitingGround = true; return false; }
            double support;
            if (SmpBodyTerrainKnown(explorationSmpX, explorationSmpY, explorationSmpZ) &&
                ExplorationSmpCanStandAt(explorationSmpX, explorationSmpZ, explorationSmpY, .05, out support) &&
                support != double.MinValue && Math.Abs(explorationSmpY - support) < .08 &&
                SmpPlayability.FullSupport(SmpMovementBlock, explorationSmpX, explorationSmpZ, support, ExplorationSmpPlayerRadius))
            {
                explorationSmpY = support;
                explorationSmpVerticalVelocity = 0;
                explorationSmpGrounded = true;
                return true;
            }
            // Do not claim successful recovery or teleport using an unedited height guess.
            if (smpRequireAuthoritativeTerrain) { smpAwaitingGround = true; smpArrivalNeedsSupport = true; }
            return false;
        }

        private int SmpCollisionBlock(int x, int y, int z)
        {
            string biome = SmpBiomeForChunkLayer(SmpFloorDiv(x, 16), SmpFloorDiv(y, 16), SmpFloorDiv(z, 16));
            return ExplorationSmpBlockAtWorld(x, y, z, biome);
        }

        private bool ExplorationSmpCanStandAt(double x, double z, double currentY, double maxStepUp, out double standingY)
        {
            return SmpPlayability.CanStand(SmpMovementBlock, x, z, currentY, ExplorationSmpPlayerRadius, maxStepUp, out standingY);
        }

        private bool TrySmpHorizontalStep(double dx, double dz)
        {
            double x = explorationSmpX + dx, z = explorationSmpZ + dz;
            if (!SmpBodyTerrainKnown(x, explorationSmpY, z)) return false;
            if (!SmpPlayability.BodyClear(SmpMovementBlock,x,z,explorationSmpY,ExplorationSmpPlayerRadius)) return false;
            explorationSmpX = x; explorationSmpZ = z;
            double support=SmpPlayability.SupportBelow(SmpMovementBlock,x,z,explorationSmpY+.0001,ExplorationSmpPlayerRadius,1);
            if (support != double.MinValue && explorationSmpVerticalVelocity <= 0 && explorationSmpY <= support + .0001)
            {
                explorationSmpY = support;
                explorationSmpVerticalVelocity = 0;
                explorationSmpGrounded = true;
            }
            else explorationSmpGrounded = false;
            return true;
        }

        private void MoveExplorationSmpWithCollision(double dx, double dz)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dz)) / .15));
            steps = Math.Min(32, steps);
            dx /= steps; dz /= steps;
            for (int i = 0; i < steps; i++)
            {
                if (TrySmpHorizontalStep(dx, dz)) continue;
                if(Math.Abs(dx)>=Math.Abs(dz)) {SlideSmpAxis(dx,0);SlideSmpAxis(dz,2);}
                else {SlideSmpAxis(dz,2);SlideSmpAxis(dx,0);}
            }
        }

        private void SlideSmpAxis(double delta,int axis)
        {
            double clipped=SmpPlayability.ClipAxis(SmpMovementBlock,explorationSmpX,explorationSmpY,explorationSmpZ,
                ExplorationSmpPlayerRadius,axis,delta);
            if(axis==0) TrySmpHorizontalStep(clipped,0); else TrySmpHorizontalStep(0,clipped);
        }

        private void UpdateSmpLocomotion(double dt,double forward,double strafe,bool sprint,bool jump,bool acceptsInput)
        {
            double elapsed=Math.Max(0,Math.Min(dt,.1));
            if(!acceptsInput) {smpVelocityX=smpVelocityZ=0;forward=strafe=0;jump=false;}
            if(!SmpBodyTerrainKnown(explorationSmpX,explorationSmpY,explorationSmpZ)) {smpVelocityX=smpVelocityZ=0;return;}
            double length=Math.Sqrt(forward*forward+strafe*strafe);
            if(length>1) {forward/=length;strafe/=length;}
            double speed=(sprint?ExplorationSmpSprintSpeed:ExplorationSmpMoveSpeed)*(1-smpAds*.4);
            double cos=Math.Cos(explorationSmpYaw),sin=Math.Sin(explorationSmpYaw);
            double targetX=(cos*forward-sin*strafe)*speed, targetZ=(sin*forward+cos*strafe)*speed;
            int steps=Math.Max(1,(int)Math.Ceiling(elapsed/(1.0/120)));
            double stepDt=elapsed/steps;
            for(int i=0;i<steps;i++)
            {
                double differenceX=targetX-smpVelocityX,differenceZ=targetZ-smpVelocityZ;
                double difference=Math.Sqrt(differenceX*differenceX+differenceZ*differenceZ);
                double acceleration=length<.0001?100:explorationSmpGrounded?80:35;
                double ramp=difference>0?Math.Min(stepDt,difference/acceleration):0;
                double ratio=difference>0?Math.Min(1,acceleration*stepDt/difference):0;
                double nextX=smpVelocityX+differenceX*ratio,nextZ=smpVelocityZ+differenceZ*ratio;
                double dx=(smpVelocityX+nextX)*.5*ramp+targetX*(stepDt-ramp);
                double dz=(smpVelocityZ+nextZ)*.5*ramp+targetZ*(stepDt-ramp);
                smpVelocityX=nextX;smpVelocityZ=nextZ;
                // Advance the jump before sliding, so pit-edge escape does not wait for another frame.
                UpdateExplorationSmpVerticalPhysics(stepDt,jump);
                double beforeX=explorationSmpX,beforeZ=explorationSmpZ;
                MoveExplorationSmpWithCollision(dx,dz);
                if(Math.Abs(explorationSmpX-beforeX-dx)>.000001)smpVelocityX=0;
                if(Math.Abs(explorationSmpZ-beforeZ-dz)>.000001)smpVelocityZ=0;
            }
        }

        private void UpdateExplorationSmpVerticalPhysics(double dt, bool jumpRequested)
        {
            double elapsed = Math.Max(0, Math.Min(dt, .1));
            if (!SmpBodyTerrainKnown(explorationSmpX, explorationSmpY, explorationSmpZ)) { explorationSmpVerticalVelocity = 0; return; }
            double contact=SmpPlayability.SupportBelow(SmpMovementBlock,explorationSmpX,explorationSmpZ,
                explorationSmpY+.0001,ExplorationSmpPlayerRadius,1);
            explorationSmpGrounded=explorationSmpVerticalVelocity<=0 && contact!=double.MinValue && Math.Abs(explorationSmpY-contact)<.0001;
            if (smpJumpInput.Advance(elapsed, jumpRequested, explorationSmpGrounded))
            {
                explorationSmpVerticalVelocity = ExplorationSmpJumpVelocity;
                explorationSmpGrounded = false;
            }
            explorationSmpJumpPressedLast = jumpRequested;
            int steps = Math.Max(1, (int)Math.Ceiling(elapsed / .008));
            double stepDt = elapsed / steps;
            for (int i = 0; i < steps; i++)
            {
                double ground = SmpPlayability.SupportBelow(SmpMovementBlock, explorationSmpX, explorationSmpZ, explorationSmpY + .0001, ExplorationSmpPlayerRadius, 2);
                if (ground != double.MinValue && explorationSmpY <= ground + .0001 && explorationSmpVerticalVelocity <= 0)
                {
                    explorationSmpY = ground; explorationSmpVerticalVelocity = 0; explorationSmpGrounded = true; continue;
                }
                explorationSmpGrounded = false;
                double oldVelocity=explorationSmpVerticalVelocity;
                double fallingTime=Math.Min(stepDt,Math.Max(0,(oldVelocity-ExplorationSmpTerminalFallVelocity)/ExplorationSmpGravity));
                explorationSmpVerticalVelocity=Math.Max(ExplorationSmpTerminalFallVelocity,oldVelocity-ExplorationSmpGravity*stepDt);
                double delta=oldVelocity*fallingTime-.5*ExplorationSmpGravity*fallingTime*fallingTime+
                    ExplorationSmpTerminalFallVelocity*(stepDt-fallingTime);
                double clipped=SmpPlayability.ClipAxis(SmpMovementBlock,explorationSmpX,explorationSmpY,explorationSmpZ,ExplorationSmpPlayerRadius,1,delta);
                double nextY=explorationSmpY+clipped;
                if (!SmpBodyTerrainKnown(explorationSmpX, nextY, explorationSmpZ)) { explorationSmpVerticalVelocity = 0; break; }
                explorationSmpY=nextY;
                if(Math.Abs(clipped-delta)>.00000001)
                {
                    explorationSmpVerticalVelocity=0;
                    explorationSmpGrounded=delta<0;
                }
            }
            EnsureExplorationSmpStablePosition(false, "");
        }
    }
}
