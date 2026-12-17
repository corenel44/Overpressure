using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure
{
    public class EyeOfCthulhuOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        private int breathCooldown = 90;
        private int breathTimer = 0;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.EyeofCthulhu;
        }

        public override void PostAI(NPC npc)
        {
            var tier = OverpressureWorldSystem.CurrentTier;
            if (tier < DifficultyTier.Spike)
                return;

            // Только на сервере / в одиночке спавним снаряды, клиенты получают их по сети
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            // ai[0] == 3f — 2-я фаза Глаза Ктулху; ai[1] == 0f — преследование между рывками
            if (npc.ai[0] != 3f || npc.ai[1] != 0f)
            {
                breathTimer = 0;
                return;
            }

            if (!npc.HasValidTarget)
                return;

            Player target = Main.player[npc.target];
            if (!target.active || target.dead)
                return;

            bool isOverdose = tier == DifficultyTier.Overdose;

            if (breathTimer > 0)
            {
                breathTimer--;

                // Стреляем строго туда, куда повёрнута пасть (forward), чтобы огонь не вылетал из щеки или сквозь глаз
                if (breathTimer % 3 == 0)
                {
                    Vector2 forward = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                    Vector2 mouthPos = npc.Center + forward * (54f * npc.scale);

                    float baseSpeed = isOverdose ? 7.5f : 6.5f;
                    int projDamage = Math.Max(15, (int)(npc.damage * (isOverdose ? 0.55f : 0.45f)));

                    int idx = Projectile.NewProjectile(
                        npc.GetSource_FromAI(),
                        mouthPos,
                        forward * baseSpeed,
                        ModContent.ProjectileType<EyeOfCthulhuFireBreath>(),
                        projDamage,
                        0.5f,
                        Main.myPlayer
                    );

                    if (idx >= 0 && idx < Main.maxProjectiles)
                    {
                        Main.projectile[idx].netUpdate = true;
                    }
                }

                return;
            }

            if (breathCooldown > 0)
            {
                breathCooldown--;
                return;
            }

            float distSq = Vector2.DistanceSquared(npc.Center, target.Center);
            if (distSq <= 550f * 550f)
            {
                breathTimer = isOverdose ? 80 : 60;
                breathCooldown = isOverdose ? 140 : 180;
            }
        }
    }

    public class EyeOfCthulhuFireBreath : ModProjectile
    {
        public override string Texture => "Terraria/Images/MagicPixel";

        private static uint lastFlameSoundTick;

        public override void SetDefaults()
        {
            Projectile.width = 32;
            Projectile.height = 32;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.extraUpdates = 2;
            Projectile.timeLeft = 28;
            Projectile.alpha = 255;
        }

        public override void OnSpawn(IEntitySource source)
        {
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose)
            {
                Projectile.timeLeft = 36;
            }

            if (!Main.dedServ && Main.GameUpdateCount - lastFlameSoundTick >= 12)
            {
                lastFlameSoundTick = Main.GameUpdateCount;
                SoundEngine.PlaySound(
                    SoundID.Item34 with
                    {
                        Pitch = -0.1f,
                        PitchVariance = 0.1f,
                        Volume = 0.65f
                    },
                    Projectile.Center
                );
            }
        }

        public override void AI()
        {
            Projectile.ai[0] += 1f;
            if (Projectile.ai[0] <= 2f)
                return;

            float scaleMult = 1f;
            if (Projectile.ai[0] == 3f)
                scaleMult = 0.5f;
            else if (Projectile.ai[0] == 4f)
                scaleMult = 0.75f;

            if (!Main.dedServ)
            {
                int dustIdx = Dust.NewDust(
                    Projectile.position,
                    Projectile.width,
                    Projectile.height,
                    DustID.Torch,
                    Projectile.velocity.X * 0.2f,
                    Projectile.velocity.Y * 0.2f,
                    100
                );

                Dust d = Main.dust[dustIdx];
                d.noGravity = true;
                d.scale = 1.9f * scaleMult;
                d.velocity *= 1.25f;
            }
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.OnFire, 240);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            return false;
        }
    }
}
