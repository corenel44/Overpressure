using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure
{
    public class TwinsOverpressureProjectile : GlobalProjectile
    {
        public override bool InstancePerEntity => true;

        private static uint lastFlameSoundTick;

        public override bool AppliesToEntity(Projectile entity, bool lateInstantiation)
        {
            return entity.type == ProjectileID.EyeFire
                || entity.type == ProjectileID.EyeLaser
                || entity.type == ProjectileID.DeathLaser;
        }

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            // Блики Ретиназера при выстрелах лазером (работает и в сингле, и в мультиплеере)
            if (projectile.type == ProjectileID.EyeLaser || projectile.type == ProjectileID.DeathLaser)
            {
                if (!Main.dedServ)
                {
                    NPC retinazer = FindClosestRetinazer(projectile.Center, 220f);
                    if (retinazer != null && retinazer.TryGetGlobalNPC(out TwinsRetinazerFlashNPC flashNpc))
                    {
                        flashNpc.TriggerLaserFlash(retinazer, projectile.type == ProjectileID.DeathLaser);
                    }
                }
                return;
            }

            // Дальше только EyeFire (рыгота Спазматизма) — ванильный AI и ванильные партиклы не трогаем
            var tier = OverpressureWorldSystem.CurrentTier;

            if (tier == DifficultyTier.Overdose)
            {
                // С учётом ускорения 1.35x даёт ~2.3x от ванильной дальности
                projectile.timeLeft = (int)(projectile.timeLeft * 1.75f);

                // Спавним боковые струи только на сервере или в одиночке, чтобы не плодить дубликаты в мультиплеере
                if (source is EntitySource_Parent && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    float baseScale = 1f;
                    if (projectile.TryGetGlobalProjectile(out OverpressureProjectile baseProj) && baseProj.ScaledOnSpawn)
                        baseScale = OverpressureProjectile.GetSpeedMultiplier();

                    Vector2 unscaledVel = baseScale > 0.01f ? projectile.velocity / baseScale : projectile.velocity;
                    float spread = MathHelper.ToRadians(8f);

                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector2 sideVel = unscaledVel.RotatedBy(spread * sign);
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
                            Main.projectile[idx].netUpdate = true;
                        }
                    }
                }
            }
            else if (tier == DifficultyTier.Spike)
            {
                // С учётом ускорения 1.20x даёт ~1.75x от ванильной дальности
                projectile.timeLeft = (int)(projectile.timeLeft * 1.45f);
            }

            // Плотный звук проклятого огнемёта с защитой от спама (раз в 12 тиков на клиенте)
            if (!Main.dedServ && tier >= DifficultyTier.Spike)
            {
                if (Main.GameUpdateCount - lastFlameSoundTick >= 12)
                {
                    lastFlameSoundTick = Main.GameUpdateCount;
                    bool isOverdose = tier == DifficultyTier.Overdose;

                    SoundEngine.PlaySound(
                        SoundID.Item34 with
                        {
                            Pitch = isOverdose ? -0.35f : -0.2f,
                            PitchVariance = 0.12f,
                            Volume = isOverdose ? 0.72f : 0.55f
                        },
                        projectile.Center
                    );

                    if (isOverdose)
                    {
                        SoundEngine.PlaySound(
                            SoundID.DD2_BetsyFlameBreath with
                            {
                                Pitch = 0.25f,
                                PitchVariance = 0.1f,
                                Volume = 0.35f
                            },
                            projectile.Center
                        );
                    }
                }
            }
        }

        private static NPC FindClosestRetinazer(Vector2 pos, float maxDist)
        {
            NPC best = null;
            float bestDistSq = maxDist * maxDist;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (!npc.active || npc.type != NPCID.Retinazer)
                    continue;

                float distSq = Vector2.DistanceSquared(pos, npc.Center);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = npc;
                }
            }

            return best;
        }
    }

    public class TwinsPhaseSyncNPC : GlobalNPC
    {
        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.Retinazer || entity.type == NPCID.Spazmatism;
        }

        public override void PostAI(NPC npc)
        {
            // Работает на Overdose (если нужно и на Spike — поменяй на CurrentTier >= DifficultyTier.Spike)
            if (!OverpressureProjectile.IsOverdoseTier())
                return;

            // Синхронизируем переход только на сервере / в одиночке
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            // ai[0] >= 1f означает, что этот близнец уже начал трансформацию или во 2-й фазе
            if (npc.ai[0] < 1f)
                return;

            int partnerType = npc.type == NPCID.Retinazer ? NPCID.Spazmatism : NPCID.Retinazer;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC partner = Main.npc[i];
                if (!partner.active || partner.type != partnerType)
                    continue;

                // Если второй всё ещё в 1-й фазе — принудительно запускаем ему ванильную трансформацию во 2-ю фазу
                if (partner.ai[0] == 0f)
                {
                    partner.ai[0] = 1f;
                    partner.ai[1] = 0f;
                    partner.ai[2] = 0f;
                    partner.ai[3] = 0f;
                    partner.netUpdate = true;
                }
            }
        }
    }

    public class TwinsRetinazerFlashNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        private const float FlashSizeMultiplier = 1.15f;

        private float shotFlash = 0f;
        private float flashSpin = 0f;
        private bool isPhaseTwoShot = false;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.Retinazer;
        }

        public void TriggerLaserFlash(NPC npc, bool phaseTwo)
        {
            shotFlash = 1f;
            flashSpin = Main.rand.NextFloat(-0.18f, 0.18f);
            isPhaseTwoShot = phaseTwo || npc.ai[0] >= 3f;

            if (!Main.dedServ)
            {
                Vector2 forward = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                float muzzleOffset = (isPhaseTwoShot ? 74f : 50f) * npc.scale;
                Lighting.AddLight(npc.Center + forward * muzzleOffset, 1.5f, 0.25f, 0.35f);
            }
        }

        public override void PostAI(NPC npc)
        {
            if (shotFlash > 0f)
            {
                // Плавное затухание за ~14 тиков (~0.23 сек), чтобы блик хорошо читался
                shotFlash = Math.Max(0f, shotFlash - 0.07f);
                flashSpin += 0.025f;

                if (!Main.dedServ && shotFlash > 0f)
                {
                    float ease = shotFlash * shotFlash;
                    Vector2 forward = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                    float muzzleOffset = (isPhaseTwoShot ? 74f : 50f) * npc.scale;
                    Lighting.AddLight(npc.Center + forward * muzzleOffset, 1.35f * ease, 0.22f * ease, 0.3f * ease);
                }
            }
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (shotFlash <= 0.01f)
                return;

            // Мягкая звёздная текстура SharpTears (как на бликах Культиста) вместо плоских пикселей
            Texture2D flareTex = TextureAssets.Extra[ExtrasID.SharpTears].Value;
            Vector2 origin = flareTex.Size() * 0.5f;

            // Привязываем блик строго к текущему повороту Ретиназера, чтобы он сидел ровно на дуле пушки во 2-й фазе
            bool phaseTwo = isPhaseTwoShot || npc.ai[0] >= 3f;
            Vector2 forward = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
            float muzzleOffset = (phaseTwo ? 74f : 50f) * npc.scale;
            Vector2 muzzleScreenPos = npc.Center + forward * muzzleOffset - screenPos;

            // Плавный ease-out с лёгкой пульсацией размера
            float alphaEase = MathF.Pow(shotFlash, 1.4f);
            float scaleEase = MathHelper.Lerp(0.45f, 1.05f, MathF.Sqrt(shotFlash));
            float flareScale = scaleEase * FlashSizeMultiplier * (phaseTwo ? 1.15f : 0.92f);

            // Аддитивные слои: мягкое красное свечение + яркое бело-розовое ядро
            Color outerRed = new Color(255, 35, 65, 0) * (alphaEase * 0.85f);
            Color softDiag = new Color(255, 70, 95, 0) * (alphaEase * 0.45f);
            Color innerWhite = new Color(255, 235, 240, 0) * (alphaEase * 0.95f);

            // SharpTears вытянут вертикально, поэтому +Pi/2 выравнивает луч вдоль направления выстрела
            float alongRot = forward.ToRotation() + MathHelper.PiOver2;
            float crossRot = forward.ToRotation();

            // Основной мягкий крест блика
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, outerRed, alongRot, origin, new Vector2(0.55f, 1.55f) * flareScale, SpriteEffects.None, 0f);
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, outerRed, crossRot, origin, new Vector2(0.45f, 1.25f) * flareScale, SpriteEffects.None, 0f);

            // Лёгкие подкручивающиеся диагональные лучи для объёма
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, softDiag, alongRot + MathHelper.PiOver4 + flashSpin, origin, new Vector2(0.32f, 0.8f) * flareScale, SpriteEffects.None, 0f);
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, softDiag, alongRot - MathHelper.PiOver4 + flashSpin, origin, new Vector2(0.32f, 0.8f) * flareScale, SpriteEffects.None, 0f);

            // Горячее белое ядро в центре
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, innerWhite, alongRot, origin, new Vector2(0.32f, 0.9f) * flareScale, SpriteEffects.None, 0f);
            spriteBatch.Draw(flareTex, muzzleScreenPos, null, innerWhite, crossRot, origin, new Vector2(0.28f, 0.72f) * flareScale, SpriteEffects.None, 0f);
        }
    }
}
