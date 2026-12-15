using System;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using tModPorter;
using Terraria.ModLoader.Config;
using System.Collections.Generic;
using Terraria.Localization;
using System.Diagnostics;

namespace Overpressure.Comon
{
    public class OverpressurePlayer : ModPlayer
    {
        // 60 сек возрождение, 90 сделать не получилось ;(
        public override void Kill(double damage, int hitDirection, bool pvp, PlayerDeathReason damageSource)
        {
            if (IsBossAlive())
                Player.respawnTimer = Math.Max(Player.respawnTimer, 3600);
        }

        public static bool IsBossAlive()
        {
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (!npc.active)
                    continue;
                if (npc.boss
                || NPCID.Sets.ShouldBeCountedAsBoss[npc.type] 
                || npc.type == NPCID.EaterofWorldsHead
                || npc.type == NPCID.EaterofWorldsBody
                || npc.type == NPCID.EaterofWorldsTail)
                    return true;
            }

            return false;
        }

        // Ограничение телепортов
        private static readonly int[] BlockedTeleportItems =
        {
            ItemID.MagicMirror,
            ItemID.IceMirror,
            ItemID.CellPhone,
            ItemID.Shellphone,
            ItemID.ShellphoneDummy,
            ItemID.ShellphoneHell,
            ItemID.ShellphoneSpawn,
            ItemID.ShellphoneOcean,
            ItemID.MagicConch,
            ItemID.DemonConch,
            ItemID.RecallPotion,
            ItemID.TeleportationPotion,
            ItemID.WormholePotion,
            ItemID.PotionOfReturn,
        };
        public override bool CanUseItem(Item item)
        {
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            if (IsBossAlive() && Array.IndexOf(BlockedTeleportItems, item.type) != -1 && OverpressureWorldSystem.CurrentTier != DifficultyTier.Dose)
                return false;
                return base.CanUseItem(item);
        }

        // Послезельевая рыгота
        public override void GetHealLife(Item item, bool quickHeal, ref int healValue)
        {
            if (!IsBossAlive() || healValue <= 0)
                return;
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            float mult = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Dose => 0.85f,
                DifficultyTier.Spike => 0.70f,
                DifficultyTier.Overdose => 0.55f,
                _ => 1f
            };
            healValue = Math.Max(1, (int)(healValue * mult));
        }
        public override void PostUpdateBuffs()
        {
            CheckPotionPoisoning();
            if (!IsBossAlive())
                return;
            int index = Player.FindBuffIndex(BuffID.PotionSickness);
            if (index == -1)
                return;
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            int extraTicks = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Spike => 900,
                DifficultyTier.Overdose => 1800,
                _ => 0
            };
            if (extraTicks <= 0)
                return;
            int baseCap = Player.pStone ? 2700 : 3600;
            if (Player.buffTime[index] >= baseCap - 2 && Player.buffTime[index] <= baseCap)
                Player.buffTime[index] += extraTicks;
        }
        private static float GetIncomingDamageMultiplier()
        {
            if(IsBossAlive())
            {
                return OverpressureWorldSystem.CurrentTier switch
                {
                    DifficultyTier.Dose => 1.15f,
                    DifficultyTier.Spike => 1.2f,
                    DifficultyTier.Overdose => 1.3f,
                    _ => 1f
                };
            }
            return OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Dose => 1.35f,
                DifficultyTier.Spike => 1.50f,
                DifficultyTier.Overdose => 2f,
                _ => 1f
            };
        }

        public override void ModifyHitByNPC(NPC npc, ref Player.HurtModifiers modifiers)
        {
            modifiers.FinalDamage *= GetIncomingDamageMultiplier();
        }

        public override void ModifyHitByProjectile(Projectile proj, ref Player.HurtModifiers modifiers)
        {
            modifiers.FinalDamage *= GetIncomingDamageMultiplier();
        }
        private static readonly HashSet<int> PotionBuffs = new()
        {
        BuffID.ObsidianSkin,
        BuffID.Regeneration,
        BuffID.Swiftness,
        BuffID.Gills,
        BuffID.Ironskin,
        BuffID.ManaRegeneration,
        BuffID.MagicPower,
        BuffID.Featherfall,
        BuffID.Spelunker,
        BuffID.Invisibility,
        BuffID.Shine,
        BuffID.NightOwl,
        BuffID.Battle,
        BuffID.Thorns,
        BuffID.WaterWalking,
        BuffID.Archery,
        BuffID.Hunter,
        BuffID.Gravitation,
        BuffID.Mining,
        BuffID.Heartreach,
        BuffID.Calm,
        BuffID.Builder,
        BuffID.Titan,
        BuffID.Flipper,
        BuffID.Summoning,
        BuffID.Dangersense,
        BuffID.AmmoReservation,
        BuffID.Lifeforce,
        BuffID.Endurance,
        BuffID.Rage,
        BuffID.Inferno,
        BuffID.Wrath,
        BuffID.Fishing,
        BuffID.Sonar,
        BuffID.Crate,
        BuffID.Warmth,
        BuffID.BiomeSight  
        };
        
        private void CheckPotionPoisoning()
        {
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            if (Player.dead || Main.myPlayer != Player.whoAmI || OverpressureWorldSystem.CurrentTier != DifficultyTier.Overdose)
                return;

            int activePotionBuffs = 0;
            for (int i = 0; i < Player.MaxBuffs; i++)
            {
                int type = Player.buffType[i];
                if (type > 0 && Player.buffTime[i] > 0 && PotionBuffs.Contains(type))
                    activePotionBuffs++;
            }
            if (activePotionBuffs > 5)
            {
                string peredozmsg = Language.GetTextValue("Mods.Overpressure.Player.peredozmsg", Player.name);
                Player.KillMe(
                    PlayerDeathReason.ByCustomReason(NetworkText.FromLiteral(peredozmsg)),
                    9999.0,
                    0
                );

            }
        }
    }
}