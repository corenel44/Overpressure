using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure
{
    public class MoonLordOverpressureNPC : GlobalProjectile
    {
        public override bool AppliesToEntity(Projectile entity, bool lateInstantiation)
        {
            return entity.type == ProjectileID.PhantasmalDeathray;
        }

        public override void OnKill(Projectile projectile, int timeLeft)
        {
            // Только на Overdose и строго вне миров For the Worthy / Getfixedboi
            if (!OverpressureProjectile.IsOverdoseTier() || Main.getGoodWorld || Main.zenithWorld)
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
    }
}
