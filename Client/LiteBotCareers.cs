using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeadSignalNative
{
    internal sealed class LiteBotCareer
    {
        internal static readonly string[] Roster = {
            "Morgan Blake", "Casey Ward", "Quinn Ellis", "Robin Hale", "Ash Mercer", "Sam Brooks",
            "Drew Hale", "Alex Cross", "Riley Wells", "Max Hall", "Jamie Vale"
        };
        internal static readonly string[] Perks = { "quick_hands", "steady_aim", "endurance", "blast_shield" };
        internal int Xp, Kills, Deaths;
        internal CombatProgression Progress = new CombatProgression();

        internal static int Choose(int slot, int level, int count, Predicate<int> eligible, Func<int, int> unlock)
        {
            var options = new List<int>();
            for (int i = 0; i < count; i++)
                if (eligible(i) && level >= unlock(i)) options.Add(i);
            return options.Count == 0 ? -1 : options[slot % options.Count];
        }
    }

    internal sealed partial class GameForm
    {
        private void SelectLiteBotClass(DeathmatchBot bot, LiteBotCareer career, int roster, bool competitive)
        {
            bot.Id = "lite-bot-" + roster.ToString(CultureInfo.InvariantCulture);
            bot.Username = LiteBotCareer.Roster[roster];
            bot.Character = roster % Math.Max(1, content.CharacterCount);
            bot.PersistentXp = career.Xp;
            bot.PersistentLevel = Profile.LevelFromXp(career.Xp);
            bot.LifetimeKills = career.Kills;
            bot.LifetimeDeaths = career.Deaths;
            bot.OfflineMastery = career.Progress;
            int level = bot.PersistentLevel;
            // Eleven roster slots cannot cover the expanded armory by index alone.
            int pick = competitive ? roster + career.Kills % weapons.Length : roster;
            int available = competitive ? weapons.Length : MultiplayerArmory.Columns(weapons.Length);
            int primary = LiteBotCareer.Choose(pick, level, available, i => !IsDeathmatchPistolIndex(i),
                i => competitive ? DeathmatchWeaponUnlockLevel(i) : i <= 1 ? 1 : 1 + 4 * (i - 1));
            int side = LiteBotCareer.Choose(pick, level, available, IsDeathmatchPistolIndex,
                i => competitive ? DeathmatchWeaponUnlockLevel(i) : 1);
            if (primary < 0 || side < 0) return;
            bot.WeaponIndex = primary;
            bot.SidearmIndex = side;
            var perks = new List<string>();
            for (int i = 0; i < LiteBotCareer.Perks.Length && perks.Count < CombatProgressionRules.PerkSlots(level); i++)
            {
                string perk = LiteBotCareer.Perks[(roster + i) % LiteBotCareer.Perks.Length];
                if (level >= CombatProgressionRules.PerkUnlockLevel(perk)) perks.Add(perk);
            }
            var redDots = new List<string>();
            foreach (int weapon in new[] { primary, side })
            {
                string id = weapons[weapon].Id;
                if (CombatProgressionRules.CanMountRedDot(id) && CombatProgressionRules.WeaponLevel(career.Progress.GetWeaponXp(id)) >= CombatProgressionRules.RedDotUnlockLevel)
                    redDots.Add(id);
            }
            var selected = new CombatClass { Id = "1", Name = "Field Kit", Mode = competitive ? "deathmatch" : "horde_survival",
                MapId = CurrentMap().Id, PrimaryId = weapons[primary].Id, SidearmId = weapons[side].Id,
                PerkIds = perks.ToArray(), RedDotWeaponIds = redDots.ToArray() };
            string error;
            if (career.Progress.SaveClass(selected, level, out error))
            {
                career.Progress.SelectClass(selected.Id, selected.Mode, selected.MapId);
                bot.CareerClass = selected;
            }
        }

        private void AwardLiteBotElimination(DeathmatchBot bot, int score, bool headshot)
        {
            if (bot == null || bot.OfflineMastery == null) return;
            int xp = Math.Max(1, (int)Math.Round(score * content.XpPerScore));
            bot.MatchCareerXp = LocalJsonStore.LiteSum(bot.MatchCareerXp, xp);
            bot.PersistentLevel = Profile.LevelFromXp(LocalJsonStore.LiteSum(bot.PersistentXp, bot.MatchCareerXp));
            var weapon = WeaponForIndex(bot.WeaponIndex);
            if (weapon != null) bot.OfflineMastery.AddWeaponXp(weapon.Id, headshot ? 35 : 25);
            if (bot.CareerClass != null)
                foreach (string perk in bot.CareerClass.PerkIds) bot.OfflineMastery.AddPerkXp(perk, 15);
        }

        private static double LiteBotWeaponMultiplier(DeathmatchBot bot, Weapon weapon)
        {
            return bot.OfflineMastery == null || weapon == null ? 1.0 :
                CombatProgressionRules.WeaponDamageMultiplier(bot.OfflineMastery.GetWeaponXp(weapon.Id));
        }

        private static double LiteBotPerk(DeathmatchBot bot, string perk)
        {
            return bot.CareerClass != null && Array.IndexOf(bot.CareerClass.PerkIds, perk) >= 0
                ? CombatProgressionRules.PerkReduction(perk, bot.OfflineMastery.GetPerkXp(perk)) : 0.0;
        }
    }
}
