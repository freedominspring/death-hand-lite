using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private sealed class PatchBlock
        {
            internal string Text;
            internal int Y, Height;
            internal bool Heading, Bullet;
        }

        private readonly List<PatchBlock> patchBlocks = new List<PatchBlock>();
        private readonly List<int> patchStarts = new List<int>();
        private int patchWidth, patchHeight;
        private float patchScale;

        private void ReadPatchHistory()
        {
            using (var stream = typeof(GameForm).Assembly.GetManifestResourceStream("Lite.PatchNotes"))
            using (var reader = new StreamReader(stream))
            {
                PatchBlock current = null;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) { current = null; continue; }
                    bool heading = line.StartsWith("# "), bullet = line.StartsWith("- ");
                    if (heading || bullet || current == null || current.Heading)
                    {
                        current = new PatchBlock { Heading = heading, Bullet = bullet,
                            Text = heading || bullet ? line.Substring(2) : line };
                        patchBlocks.Add(current);
                    }
                    else current.Text += " " + line;
                }
            }
        }

        private void LayoutPatches(Graphics g, int width, StringFormat format)
        {
            if (patchBlocks.Count == 0) ReadPatchHistory();
            if (patchWidth == width && patchScale == (float)ReleaseUiTextScale) return;
            patchWidth = width;
            patchScale = (float)ReleaseUiTextScale;
            patchStarts.Clear();
            int y = 0;
            foreach (PatchBlock block in patchBlocks)
            {
                if (block.Heading)
                {
                    if (y > 0) y += 20;
                    patchStarts.Add(y);
                    y += 14;
                }
                block.Y = y;
                var font = MenuFont(block.Heading ? 15 : 12, block.Heading);
                block.Height = (int)Math.Ceiling(g.MeasureString(block.Text, font,
                    width - (block.Bullet ? 22 : 0), format).Height) + 3;
                y += block.Height + (block.Heading ? 12 : 8);
            }
            patchHeight = y + 8;
        }

        private int CurrentPatch()
        {
            int i = patchStarts.BinarySearch(modernDetailsScroll);
            return i >= 0 ? i : Math.Max(0, ~i - 1);
        }

        private void JumpPatch(int direction)
        {
            if (patchStarts.Count == 0) return;
            int target = Math.Max(0, Math.Min(patchStarts.Count - 1, CurrentPatch() + direction));
            ScrollModernDetails(patchStarts[target] - modernDetailsScroll);
        }

        private void PatchKey(Keys key)
        {
            int page = Math.Max(60, modernDetailsViewport.Height - 48);
            switch (key)
            {
                case Keys.Home: ScrollModernDetails(-modernDetailsScroll); break;
                case Keys.End: ScrollModernDetails(modernDetailsMaxScroll); break;
                case Keys.Up: case Keys.W: ScrollModernDetails(-52); break;
                case Keys.Down: case Keys.S: ScrollModernDetails(52); break;
                case Keys.PageDown: case Keys.Space: ScrollModernDetails(page); break;
                case Keys.PageUp: ScrollModernDetails(-page); break;
                case Keys.Left: case Keys.Q: JumpPatch(-1); break;
                case Keys.Right: case Keys.E: JumpPatch(1); break;
                case Keys.Escape: case Keys.Back: case Keys.Enter: BackMenuAction(); break;
            }
        }

        private void UpdatePatchPad(double dt)
        {
            int dy = ControllerMenuAxisY();
            if (dy == 0 && Math.Abs(controllerState.RightY) > .55) dy = controllerState.RightY > 0 ? -1 : 1;
            if (dy != 0 || controllerState.Buttons != previousControllerState.Buttons) modernControllerHints = true;
            if (ControllerButtonPressed(NativeXInput.B) || ControllerButtonPressed(NativeXInput.A)) { BackMenuAction(); return; }
            if (ControllerButtonPressed(NativeXInput.LeftShoulder) || ControllerButtonPressed(NativeXInput.DPadLeft) || ControllerLeftTriggerPressed()) JumpPatch(-1);
            else if (ControllerButtonPressed(NativeXInput.RightShoulder) || ControllerButtonPressed(NativeXInput.DPadRight) || ControllerRightTriggerPressed()) JumpPatch(1);
            else if (dy != 0 && (dy != controllerMenuDirY || (modernDetailsRepeat -= dt) <= 0))
            {
                ScrollModernDetails(dy * 52);
                modernDetailsRepeat = dy == controllerMenuDirY ? .09 : .24;
            }
            controllerMenuDirY = dy;
        }

        private void DrawPatchHistory(Graphics g)
        {
            int bottom = RenderHeight - 65;
            var view = new Rectangle(40, 94, RenderWidth - 94, bottom - 104);
            modernDetailsViewport = view;
            using (var format = StringFormat.GenericTypographic)
            {
                LayoutPatches(g, view.Width, format);
                modernDetailsMaxScroll = Math.Max(patchStarts[patchStarts.Count - 1], patchHeight - view.Height);
                modernDetailsScroll = Math.Min(modernDetailsScroll, modernDetailsMaxScroll);
                var state = g.Save();
                g.SetClip(view, System.Drawing.Drawing2D.CombineMode.Intersect);
                foreach (var block in patchBlocks)
                {
                    int y = view.Y + block.Y - modernDetailsScroll;
                    if (y + block.Height <= view.Y) continue;
                    if (y - 14 >= view.Bottom) break;
                    int indent = block.Bullet ? 22 : 0;
                    if (block.Heading)
                    {
                        MenuRule(g, view.X, y - 14, view.Width);
                        g.FillRectangle(drawCache.Brush(MenuFocus), view.X, y - 14, 56, 3);
                    }
                    if (block.Bullet) g.FillRectangle(drawCache.Brush(MenuFocus), view.X + 2, y + 8, 5, 5);
                    g.DrawString(block.Text, MenuFont(block.Heading ? 15 : 12, block.Heading),
                        drawCache.Brush(block.Heading ? Color.FromArgb(239, 199, 121) : MenuInk),
                        new Rectangle(view.X + indent, y, view.Width - indent, block.Height), format);
                }
                g.Restore(state);
            }
            MenuText(g, "What's New", new Rectangle(24, 42, 216, 39), 17, MenuInk, true);
            MenuText(g, "WINDOWS   /   ANDROID", new Rectangle(253, 43, RenderWidth - 480, 37), 10, MenuMuted, true);
            MenuText(g, "Entry " + (CurrentPatch() + 1) + " of " + patchStarts.Count,
                new Rectangle(RenderWidth - 184, 43, 160, 37), 11, MenuFocus, true);
            int thumb = Math.Max(24, view.Height * view.Height / (view.Height + modernDetailsMaxScroll));
            int pos = (view.Height - thumb) * modernDetailsScroll / Math.Max(1, modernDetailsMaxScroll);
            g.FillRectangle(drawCache.Brush(Color.FromArgb(49, 55, 60)), RenderWidth - 30, view.Top, 6, view.Height);
            g.FillRectangle(drawCache.Brush(MenuFocus), RenderWidth - 30, view.Top + pos, 6, thumb);
            MenuRule(g, 24, bottom, RenderWidth - 48);
            bool pad = modernControllerHints && ControllerUsable();
            DrawModernSmallAction(g, new Rectangle(24, bottom + 8, 110, 32), pad ? "B   Back" : "Esc   Back", "menuBack", 0);
            MenuText(g, pad ? "Stick to scroll" : "Wheel / PgUp / PgDn", new Rectangle(154, bottom + 8, RenderWidth - 454, 32), 10, MenuMuted);
            DrawModernSmallAction(g, new Rectangle(RenderWidth - 286, bottom + 8, 126, 32), pad ? "LB   Newer" : "<   Newer", "releaseJump", -1);
            DrawModernSmallAction(g, new Rectangle(RenderWidth - 150, bottom + 8, 126, 32), pad ? "RB   Older" : "Older   >", "releaseJump", 1);
        }
    }
}
