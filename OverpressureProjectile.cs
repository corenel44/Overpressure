using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure
{
    public class OverpressureProjectile : GlobalProjectile
    {
        public override bool InstancePerEntity => true;

        private bool scaledOnSpawn;
        private int activeTicks;

        public bool ScaledOnSpawn => scaledOnSpawn;

        // Снаряды, которые нельзя ускорять или доворачивать (лучи, сегменты и т.п.)
        private static readonly HashSet<int> BlacklistedProjectiles = new()
        {
            ProjectileID.PhantasmalDeathray,
            ProjectileID.SaucerDeathray,
            ProjectileID.CultistBossLightningOrb,
            ProjectileID.CultistBossLightningOrbArc
        };

        public static bool IsValidHostileProjectile(Projectile projectile)
        {
            if (!projectile.active || !projectile.hostile || projectile.friendly || projectile.damage <= 0)
                return false;

            if (BlacklistedProjectiles.Contains(projectile.type))
                return false;

            // aiStyle 0 — часто статичные хитбоксы/ауры; aiStyle 84 — длинные лазерные лучи
            if (projectile.aiStyle == 0 || projectile.aiStyle == ProjAIStyleID.ThickLaser)
                return false;

            return true;
        }

        public static float GetSpeedMultiplier()
        {
            var tier = OverpressureWorldSystem.CurrentTier;
            if (tier == DifficultyTier.Overdose) return 1.35f;
            if (tier == DifficultyTier.Spike) return 1.20f;
            return 1.0f;
        }

        public static bool IsOverdoseTier()
        {
            return OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
        }

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            if (!IsValidHostileProjectile(projectile))
                return;

            // Не трогаем снаряды, заспавненные с нулевой скоростью (наводятся позже в AI)
            if (projectile.velocity.LengthSquared() < 0.01f)
                return;

            float speedMultiplier = GetSpeedMultiplier();
            if (speedMultiplier > 1f)
            {
                projectile.velocity *= speedMultiplier;
                scaledOnSpawn = true;
            }
        }

        public override void AI(Projectile projectile)
        {
            if (!IsValidHostileProjectile(projectile))
                return;

            // Если снаряд заспавнился с нулевой скоростью (например, сферы Культиста) и разогнался в AI
            if (!scaledOnSpawn && projectile.velocity.LengthSquared() >= 0.25f)
            {
                float speedMultiplier = GetSpeedMultiplier();
                if (speedMultiplier > 1f)
                    projectile.velocity *= speedMultiplier;

                scaledOnSpawn = true;
            }

            // Лёгкая доводка только на Overdose и только в первые 18 тиков полёта
            if (!IsOverdoseTier())
                return;

            activeTicks++;
            if (activeTicks > 18)
                return;

            float currentSpeed = projectile.velocity.Length();
            if (currentSpeed < 1f)
                return;

            Player target = FindClosestPlayer(projectile.Center, 1200f);
            if (target == null)
                return;

            Vector2 currentDir = projectile.velocity / currentSpeed;
            Vector2 toPlayer = target.Center - projectile.Center;
            if (toPlayer.LengthSquared() < 1f)
                return;

            toPlayer.Normalize();

            // Плавный доворот без резкого слома траектории
            Vector2 blendedDir = Vector2.Normalize(currentDir * 0.94f + toPlayer * 0.06f);
            projectile.velocity = blendedDir * currentSpeed;
        }

        private static Player FindClosestPlayer(Vector2 origin, float maxRange)
        {
            Player closest = null;
            float bestDistSq = maxRange * maxRange;

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player p = Main.player[i];
                if (!p.active || p.dead || p.ghost)
                    continue;

                float distSq = Vector2.DistanceSquared(origin, p.Center);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    closest = p;
                }
            }

            return closest;
        }
    }
}
