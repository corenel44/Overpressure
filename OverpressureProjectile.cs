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

        // Снаряды, которые нельзя ускорять или доворачивать (лучи, сегменты и т.п.)
        private static readonly HashSet<int> BlacklistedProjectiles = new()
        {
            ProjectileID.PhantasmalDeathray,
            ProjectileID.SaucerDeathray,
            ProjectileID.CultistBossLightningOrb,
            ProjectileID.CultistBossLightningOrbArc
        };

        private static bool IsValidHostileProjectile(Projectile projectile)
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
            if (projectile.type == ProjectileID.EyeFire && IsOverdoseTier())
            {
                // Увеличиваем дальность струи в 2 раза на всех сторонах (сервер и клиенты)
                projectile.timeLeft *= 2;

                // Спавним боковые струи только на сервере или в одиночке, чтобы не плодить дубликаты в мультиплеере
                if (source is EntitySource_Parent && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    float spread = MathHelper.ToRadians(8f); // угол разлёта боковых струй (можно менять под вкус)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector2 sideVel = projectile.velocity.RotatedBy(spread * sign);
                        // Передаём null вместо source, чтобы боковые струи не вызвали бесконечную рекурсию
                        int idx = Projectile.NewProjectile(
                            null,
                            projectile.Center,
                            sideVel,
                            ProjectileID.EyeFire,
                            projectile.damage,
                            projectile.knockBack,
                            Main.myPlayer
                        );

                        if (idx >= 0 && idx < Main.maxProjectiles)
                        {
                            Main.projectile[idx].timeLeft *= 2;
                            Main.projectile[idx].netUpdate = true;
                        }
                    }
                }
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

        public override void OnKill(Projectile projectile, int timeLeft)
        {
            if (projectile.type != ProjectileID.PhantasmalDeathray)
                return;

            // Только на Overdose и строго вне миров For the Worthy / Getfixedboi
            if (!IsOverdoseTier() || Main.getGoodWorld || Main.zenithWorld)
                return;

            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            // Убеждаемся, что луч принадлежал именно голове Лунного Лорда
            int ownerIndex = (int)projectile.ai[1];
            if (ownerIndex < 0 || ownerIndex >= Main.maxNPCs)
                return;

            NPC head = Main.npc[ownerIndex];
            if (!head.active || head.type != NPCID.MoonLordHead)
                return;

            // Ищем активное сердце (грудь) Лунного Лорда
            NPC core = null;
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (npc.active && npc.type == NPCID.MoonLordCore)
                {
                    core = npc;
                    break;
                }
            }

            if (core == null)
                return;

            // Метаем 30 лунных валунов во все стороны из груди
            const int boulderCount = 30;
            for (int i = 0; i < boulderCount; i++)
            {
                float baseAngle = MathHelper.TwoPi / boulderCount * i;
                float angle = baseAngle + Main.rand.NextFloat(-0.08f, 0.08f);
                float speed = Main.rand.NextFloat(7f, 11f);
                Vector2 velocity = angle.ToRotationVector2() * speed;

                Projectile.NewProjectile(
                    core.GetSource_FromAI(),
                    core.Center,
                    velocity,
                    ProjectileID.MoonBoulder,
                    projectile.damage / 2, // базовый урон луча огромный, делим на 2, чтобы валун не ваншотал
                    2f,
                    Main.myPlayer
                );
            }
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

        // Подставь свои актуальные проверки тира из TierToggleUI / ModSystem
        private static float GetSpeedMultiplier()
        {
            var tier = OverpressureWorldSystem.CurrentTier;
            if (tier == DifficultyTier.Overdose) return 1.35f;
            if (tier == DifficultyTier.Spike) return 1.20f;
            return 1.0f;
        }

        private static bool IsOverdoseTier()
        {
            return OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
        }
    }
}