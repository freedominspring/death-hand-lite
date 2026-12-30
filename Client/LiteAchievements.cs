using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace DeadSignalNative
{
    internal sealed class LiteAchievement
    {
        internal readonly string Id, Name, Description;
        internal LiteAchievement(string id, string name, string description) { Id = id; Name = name; Description = description; }
    }

    internal static class LiteAchievements
    {
        internal static readonly LiteAchievement[] Catalog = {
            new LiteAchievement("first-bite", "Not Today, Teeth", "Get your first Zombies elimination."),
            new LiteAchievement("lights-out", "Lights Out", "Land your first headshot elimination."),
            new LiteAchievement("friendly-competition", "Nothing Personal", "Get your first Deathmatch elimination."),
            new LiteAchievement("retail-therapy", "Retail Therapy", "Buy a weapon off the wall."),
            new LiteAchievement("not-on-list", "Not on the Guest List", "Get 25 eliminations in one Zombies match."),
            new LiteAchievement("overtime", "No One Called Last Orders", "Complete Wave 10."),
            new LiteAchievement("penny-pincher", "The Castle Accountant", "Win Competitive Zombies on points left over."),
            new LiteAchievement("first-gold", "Miners Keepers", "Earn GOLD from your farm.")
        };

        internal static HashSet<string> Load(string profileId)
        {
            var earned = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(profileId) || Path.GetFileName(profileId) != profileId ||
                profileId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return earned;
            string path = FileName(profileId);
            if (!File.Exists(path)) return earned;
            foreach (string id in File.ReadAllLines(path))
                if (Find(id) != null) earned.Add(id);
            return earned;
        }

        internal static void Save(string profileId, IEnumerable<string> earned)
        {
            string path = FileName(profileId);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllLines(temp, earned);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        internal static LiteAchievement Find(string id)
        {
            foreach (LiteAchievement item in Catalog) if (item.Id == id) return item;
            return null;
        }

        private static string FileName(string profileId) { return Path.Combine(Profile.DataRoot, "profiles", profileId + ".achievements"); }
    }

    internal sealed partial class GameForm
    {
        private sealed class LiteToast
        {
            internal LiteAchievement Item;
            internal DateTime Until;
        }

        private readonly Dictionary<string, HashSet<string>> liteEarned = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<LiteAchievement>> liteMatchUnlocks = new Dictionary<string, List<LiteAchievement>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Queue<LiteAchievement>> liteToastQueue = new Dictionary<string, Queue<LiteAchievement>>(StringComparer.Ordinal);
        private readonly Dictionary<string, LiteToast> liteToasts = new Dictionary<string, LiteToast>(StringComparer.Ordinal);

        private HashSet<string> LiteEarned(Profile owner)
        {
            HashSet<string> set;
            if (!liteEarned.TryGetValue(owner.ProfileId, out set))
            {
                set = LiteAchievements.Load(owner.ProfileId);
                liteEarned.Add(owner.ProfileId, set);
            }
            return set;
        }

        private void LiteUnlockActive(string id) { LiteUnlock(ActiveProgressProfile(), id); }

        private void LiteUnlock(Profile owner, string id)
        {
            if (owner == null || string.IsNullOrEmpty(owner.ProfileId)) return;
            LiteAchievement item = LiteAchievements.Find(id);
            if (item == null) return;
            try
            {
                HashSet<string> set = LiteEarned(owner);
                if (!set.Add(id)) return;
                try { LiteAchievements.Save(owner.ProfileId, set); }
                catch { set.Remove(id); throw; }
                Queue<LiteAchievement> queue;
                if (!liteToastQueue.TryGetValue(owner.ProfileId, out queue))
                    liteToastQueue.Add(owner.ProfileId, queue = new Queue<LiteAchievement>());
                queue.Enqueue(item);
                if (running || gameOver && liteCompetitiveHorde && id == "penny-pincher")
                {
                    List<LiteAchievement> match;
                    if (!liteMatchUnlocks.TryGetValue(owner.ProfileId, out match))
                        liteMatchUnlocks.Add(owner.ProfileId, match = new List<LiteAchievement>());
                    match.Add(item);
                }
            }
            catch (IOException) { menuStatus = "Achievement could not be saved."; }
            catch (UnauthorizedAccessException) { menuStatus = "Achievement folder is not writable."; }
        }

        private void DrawLiteAchievementToast(Graphics graphics, Profile owner, Rectangle view)
        {
            if (owner == null || string.IsNullOrEmpty(owner.ProfileId)) return;
            LiteToast current;
            if (!liteToasts.TryGetValue(owner.ProfileId, out current) || current.Until <= DateTime.UtcNow)
            {
                Queue<LiteAchievement> queue;
                if (!liteToastQueue.TryGetValue(owner.ProfileId, out queue) || queue.Count == 0) return;
                current = new LiteToast { Item = queue.Dequeue(), Until = DateTime.UtcNow.AddSeconds(3.6) };
                liteToasts[owner.ProfileId] = current;
            }
            int width = Math.Min(310, view.Width - 24);
            if (width < 120) return;
            double elapsed = 3.6 - (current.Until - DateTime.UtcNow).TotalSeconds;
            int lift = (int)Math.Round(14 * Math.Max(0, 1 - elapsed / 0.20));
            Rectangle box = new Rectangle(view.X + (view.Width - width) / 2, view.Bottom - 120 + lift, width, 48);
            graphics.FillRectangle(drawCache.Brush(Color.FromArgb(239, 19, 28, 30)), box);
            graphics.FillRectangle(drawCache.Brush(MenuFocus), box.X, box.Y, 4, box.Height);
            int railWidth = (int)Math.Round((width - 4) * Math.Max(0, Math.Min(1, (3.6 - elapsed) / 3.6)));
            graphics.FillRectangle(drawCache.Brush(MenuFocus), box.X + 4, box.Bottom - 2, railWidth, 2);
            MenuText(graphics, "ACHIEVEMENT UNLOCKED", new Rectangle(box.X + 12, box.Y + 3, width - 24, 16), 8, MenuFocus, true);
            MenuText(graphics, current.Item.Name, new Rectangle(box.X + 12, box.Y + 20, width - 24, 24), 13, MenuInk, true, true);
        }

        private void DrawLiteAchievements(Graphics graphics, Rectangle rect)
        {
            HashSet<string> earned;
            try { earned = LiteEarned(profile); }
            catch (IOException) { earned = new HashSet<string>(); }
            catch (UnauthorizedAccessException) { earned = new HashSet<string>(); }
            int y = rect.Y;
            foreach (LiteAchievement item in LiteAchievements.Catalog)
            {
                bool unlocked = earned.Contains(item.Id);
                MenuText(graphics, (unlocked ? "EARNED  |  " : "LOCKED  |  ") + item.Name,
                    new Rectangle(rect.X, y, rect.Width, 23), 11, unlocked ? MenuFocus : MenuInk, true);
                MenuText(graphics, item.Description, new Rectangle(rect.X, y + 21, rect.Width, 20), 9, MenuMuted);
                y += 47;
            }
        }
    }
}
