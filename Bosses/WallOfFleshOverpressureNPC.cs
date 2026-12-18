using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Overpressure.Comon;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.Graphics.CameraModifiers;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure.Bosses
{
    public class WallOfFleshOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        private int dashCooldown = 900;
        private int telegraphTimer = 0;
        private int dashTimer = 0;
        private int dashDuration = 100;
        private int impBallLife = 0;
        private bool released66 = false;
        private bool released33 = false;
        private bool clearedMobsOnSpawn = false;

        // Состояние для визуалов глаз и рывка
        public static bool IsTelegraphingDash { get; private set; }
        public static float TelegraphProgress { get; private set; } // 0..1
        public static bool IsDashing { get; private set; }

        // Оставляем в Аду только Огненных бесов и жёстко режем лимит (5–9 штук)
        public override void EditSpawnPool(IDictionary<int, float> pool, NPCSpawnInfo spawnInfo)
        {
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.None)
                return;

            if (!NPC.AnyNPCs(NPCID.WallofFlesh))
                return;

            int maxImps = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 9,
                DifficultyTier.Spike => 7,
                _ => 5
            };

            int currentImps = NPC.CountNPCS(NPCID.FireImp);
            pool.Clear();

            if (currentImps < maxImps)
                pool[NPCID.FireImp] = 1f;
        }

        public override void AI(NPC npc)
        {
            if (!npc.active || OverpressureWorldSystem.CurrentTier == DifficultyTier.None)
                return;

            // 1. Неуязвимые огненные шары бесов (GFB-стиль) с авто-удалением через 3.5 сек
            if (npc.type == NPCID.BurningSphere && NPC.AnyNPCs(NPCID.WallofFlesh))
            {
                npc.dontTakeDamage = true;
                impBallLife++;
                if (impBallLife >= 210 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    npc.active = false;
                    npc.netUpdate = true;
                    if (Main.netMode == NetmodeID.Server)
                        NetMessage.SendData(MessageID.SyncNPC, number: npc.whoAmI);
                }
                return;
            }

            // 2. Во время активного лазера "Голодные" отступают назад к Стене
            if ((npc.type == NPCID.TheHungry || npc.type == NPCID.TheHungryII) && IsClosingLaserActive())
            {
                if (Main.wofNPCIndex >= 0 && Main.wofNPCIndex < Main.maxNPCs)
                {
                    NPC wof = Main.npc[Main.wofNPCIndex];
                    if (wof.active && wof.type == NPCID.WallofFlesh)
                    {
                        int moveDir = wof.velocity.X >= 0f ? 1 : -1;
                        float retreatX = wof.Center.X - moveDir * 150f;
                        Vector2 targetPos = new Vector2(retreatX, npc.Center.Y);
                        npc.Center = Vector2.Lerp(npc.Center, targetPos, 0.14f);
                        npc.velocity.X *= 0.78f;
                    }
                }
                return;
            }

            // 3. Притягивающиеся искры к зрачку глаз во время телеграфа
            if (npc.type == NPCID.WallofFleshEye && IsTelegraphingDash && Main.netMode != NetmodeID.Server)
            {
                Vector2 pupilPos = GetEyePupilPosition(npc);
                Lighting.AddLight(pupilPos, 1.1f * TelegraphProgress, 0.35f * TelegraphProgress, 0.1f);

                if (Main.rand.NextFloat() < 0.35f + TelegraphProgress * 0.45f)
                {
                    Vector2 offset = Main.rand.NextVector2CircularEdge(65f, 65f);
                    Vector2 vel = -offset * 0.09f;
                    Dust d = Dust.NewDustPerfect(pupilPos + offset, DustID.SolarFlare, vel, 100, Color.OrangeRed, 0.85f + TelegraphProgress * 0.45f);
                    d.noGravity = true;
                }
                return;
            }

            if (npc.type != NPCID.WallofFlesh)
                return;

            // Зачистка всех лишних мобов при старте боссфайта
            if (!clearedMobsOnSpawn)
            {
                clearedMobsOnSpawn = true;
                ClearNonBossMobs();
            }

            float hpRatio = npc.life / (float)Math.Max(1, npc.lifeMax);
            int wofDir = npc.velocity.X >= 0f ? 1 : -1;

            // Сброс Теплового фронта на 66% и 33% HP для игроков в средней дистанции
            if (!released66 && hpRatio <= 0.66f)
            {
                released66 = true;
                TriggerPressureRelease(npc);
            }
            if (!released33 && hpRatio <= 0.33f)
            {
                released33 = true;
                TriggerPressureRelease(npc);
            }

            // Рывок отключён на последней фазе разгона (< 22% HP)
            if (hpRatio <= 0.22f)
            {
                telegraphTimer = 0;
                dashTimer = 0;
                IsTelegraphingDash = false;
                IsDashing = false;
                TelegraphProgress = 0f;
                return;
            }

            // Телеграф 5 секунд (300 тиков)
            if (telegraphTimer > 0)
            {
                telegraphTimer--;
                IsTelegraphingDash = true;
                IsDashing = false;
                TelegraphProgress = 1f - (telegraphTimer / 300f);

                if (Main.netMode != NetmodeID.Server)
                {
                    if (telegraphTimer == 299)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Pitch = -0.35f, Volume = 0.95f }, npc.Center);
                    }
                    else if (telegraphTimer == 150)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Pitch = -0.05f, Volume = 1.0f }, npc.Center);
                    }
                    else if (telegraphTimer == 45)
                    {
                        SoundEngine.PlaySound(SoundID.Item29 with { Pitch = 0.35f, Volume = 1.1f }, npc.Center);
                    }
                }

                if (telegraphTimer == 0)
                {
                    IsTelegraphingDash = false;
                    TelegraphProgress = 0f;

                    dashDuration = OverpressureWorldSystem.CurrentTier switch
                    {
                        DifficultyTier.Overdose => 115,
                        DifficultyTier.Spike => 100,
                        _ => 90
                    };
                    dashTimer = dashDuration;
                    IsDashing = true;

                    if (Main.netMode != NetmodeID.Server)
                    {
                        SoundEngine.PlaySound(SoundID.Roar with { Pitch = -0.15f, Volume = 1.2f }, npc.Center);
                        SoundEngine.PlaySound(SoundID.DD2_BetsyFlameBreath with { Volume = 0.85f }, npc.Center);

                        Main.instance.CameraModifiers.Add(new PunchCameraModifier(
                            npc.Center,
                            new Vector2(wofDir, Main.rand.NextFloat(-0.3f, 0.3f)),
                            strength: 9f,
                            vibrationCyclesPerSecond: 10f,
                            frames: 26,
                            distanceFalloff: 2000f,
                            uniqueIdentity: "WofDashStart"
                        ));
                    }

                    if (Main.netMode != NetmodeID.MultiplayerClient)
                        npc.netUpdate = true;
                }
                return;
            }

            IsTelegraphingDash = false;
            TelegraphProgress = 0f;

            // Динамичный длинный рывок с плавным разгоном и торможением (синусоида)
            if (dashTimer > 0)
            {
                dashTimer--;
                IsDashing = true;

                float progress = 1f - (dashTimer / (float)Math.Max(1, dashDuration));
                float easeCurve = (float)Math.Sin(progress * MathHelper.Pi);

                float peakSpeed = OverpressureWorldSystem.CurrentTier switch
                {
                    DifficultyTier.Overdose => 8.2f,
                    DifficultyTier.Spike => 6.8f,
                    _ => 5.6f
                };

                npc.position.X += wofDir * (peakSpeed * (0.25f + 0.95f * easeCurve));

                if (Main.netMode != NetmodeID.Server)
                {
                    Lighting.AddLight(npc.Center, 1.3f, 0.3f, 0.1f);
                    for (int i = 0; i < 2; i++)
                    {
                        Vector2 dustPos = npc.Center + new Vector2(wofDir * 20f, Main.rand.NextFloat(-340f, 340f));
                        Dust d = Dust.NewDustPerfect(dustPos, DustID.SolarFlare, new Vector2(-wofDir * Main.rand.NextFloat(8f, 16f), Main.rand.NextFloat(-1f, 1f)), 100, Color.OrangeRed, 1.4f);
                        d.noGravity = true;
                    }
                }

                // Сразу после рывка — стягивающий лазер
                if (dashTimer == 0)
                {
                    IsDashing = false;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        int laserDamage = OverpressureWorldSystem.CurrentTier switch
                        {
                            DifficultyTier.Overdose => 24,
                            DifficultyTier.Spike => 20,
                            _ => 16
                        };

                        Vector2 spawnPos = new Vector2(npc.Center.X + wofDir * 1250f, npc.Center.Y);
                        Projectile.NewProjectile(
                            npc.GetSource_FromAI(),
                            spawnPos,
                            Vector2.Zero,
                            ModContent.ProjectileType<WofClosingLaser>(),
                            laserDamage,
                            0f,
                            Main.myPlayer,
                            ai0: npc.whoAmI,
                            ai1: wofDir
                        );

                        dashCooldown = GetDashCooldown();
                        npc.netUpdate = true;
                    }
                }
                return;
            }

            IsDashing = false;

            // Отсчёт до следующего рывка (на сервере / в сингле)
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                dashCooldown--;
                if (dashCooldown <= 0)
                {
                    telegraphTimer = 300;
                    npc.netUpdate = true;
                }
            }
        }

        // Точное положение зрачка: целимся прямо в игрока (как ванильный AI глаза), без кривого eye.rotation
        private static Vector2 GetEyePupilPosition(NPC eye)
        {
            int wofDir = 1;
            if (Main.wofNPCIndex >= 0 && Main.wofNPCIndex < Main.maxNPCs && Main.npc[Main.wofNPCIndex].active)
                wofDir = Main.npc[Main.wofNPCIndex].velocity.X >= 0f ? 1 : -1;

            Vector2 forward = new Vector2(wofDir, 0f);
            Player target = (eye.target >= 0 && eye.target < Main.maxPlayers) ? Main.player[eye.target] : Main.LocalPlayer;
            if (target != null && target.active)
            {
                Vector2 toTarget = (target.Center - eye.Center).SafeNormalize(forward);
                // Ванильный глаз не поворачивается назад, ограничиваем угол по направлению движения Стены
                if (toTarget.X * wofDir < 0.25f)
                    toTarget.X = wofDir * 0.25f;
                forward = toTarget.SafeNormalize(forward);
            }

            return eye.Center + forward * (54f * eye.scale);
        }

        // Зачистка всех обычных враждебных мобов при запуске Стены Плоти
        private static void ClearNonBossMobs()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC other = Main.npc[i];
                if (!other.active || other.friendly || other.townNPC || other.boss || other.lifeMax <= 5)
                    continue;

                switch (other.type)
                {
                    case NPCID.WallofFlesh:
                    case NPCID.WallofFleshEye:
                    case NPCID.TheHungry:
                    case NPCID.TheHungryII:
                    case NPCID.LeechHead:
                    case NPCID.LeechBody:
                    case NPCID.LeechTail:
                        continue;
                }

                other.active = false;
                other.netUpdate = true;
                if (Main.netMode == NetmodeID.Server)
                    NetMessage.SendData(MessageID.SyncNPC, number: i);
            }
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.None)
                return;

            // 1. Аккуратный блик ровно в центре зрачка (мягкий блум + ровная звезда без вылета за глаз)
            if (npc.type == NPCID.WallofFleshEye && IsTelegraphingDash)
            {
                Texture2D flareTex = ModContent.Request<Texture2D>("Terraria/Images/Extra_98").Value;
                Texture2D glowTex = ModContent.Request<Texture2D>("Terraria/Images/Extra_49").Value;

                Vector2 drawPos = GetEyePupilPosition(npc) - screenPos;

                float burst = TelegraphProgress > 0.85f ? 1f + (TelegraphProgress - 0.85f) * 2.2f : 1f;
                float pulse = 0.9f + 0.1f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 18f);
                float intensity = MathHelper.Clamp(0.25f + TelegraphProgress * 0.85f, 0.25f, 1.1f) * pulse;

                // Мягкий круглый блум на зрачке
                Color bloomOuter = new Color(255, 55, 10, 0) * (0.45f * intensity);
                Color bloomInner = new Color(255, 180, 70, 0) * (0.65f * intensity);
                spriteBatch.Draw(glowTex, drawPos, null, bloomOuter, 0f, glowTex.Size() * 0.5f, (0.42f + TelegraphProgress * 0.45f) * burst, SpriteEffects.None, 0f);
                spriteBatch.Draw(glowTex, drawPos, null, bloomInner, 0f, glowTex.Size() * 0.5f, (0.22f + TelegraphProgress * 0.22f) * burst, SpriteEffects.None, 0f);

                // Чёткий компактный блик (как у Культиста)
                Vector2 flareOrigin = flareTex.Size() * 0.5f;
                Color outerColor = new Color(255, 95, 25, 0) * (0.85f * intensity);
                Color coreColor = new Color(255, 245, 210, 0) * (0.95f * intensity);

                Vector2 horizontalScale = new Vector2(0.24f + TelegraphProgress * 0.18f, (0.9f + TelegraphProgress * 1.4f) * burst);
                Vector2 verticalScale = new Vector2(0.22f + TelegraphProgress * 0.15f, (0.65f + TelegraphProgress * 0.95f) * burst);

                spriteBatch.Draw(flareTex, drawPos, null, outerColor, MathHelper.PiOver2, flareOrigin, horizontalScale, SpriteEffects.None, 0f);
                spriteBatch.Draw(flareTex, drawPos, null, outerColor, 0f, flareOrigin, verticalScale, SpriteEffects.None, 0f);

                spriteBatch.Draw(flareTex, drawPos, null, coreColor, MathHelper.PiOver2, flareOrigin, horizontalScale * 0.5f, SpriteEffects.None, 0f);
                spriteBatch.Draw(flareTex, drawPos, null, coreColor, 0f, flareOrigin, verticalScale * 0.5f, SpriteEffects.None, 0f);
                return;
            }

            // 2. Красивая граница Теплового фронта (многослойный плавный градиент + бегущие энергетические блики)
            if (npc.type == NPCID.WallofFlesh)
            {
                int wofDir = npc.velocity.X >= 0f ? 1 : -1;
                float safeDistance = WofHeatPlayer.GetSafeDistance();
                float lineWorldX = npc.Center.X + wofDir * safeDistance;
                float lineScreenX = lineWorldX - screenPos.X;

                if (lineScreenX >= -120f && lineScreenX <= Main.screenWidth + 120f)
                {
                    DrawFancyVerticalBeam(
                        spriteBatch,
                        lineScreenX,
                        0f,
                        Main.screenHeight,
                        baseWidth: 16f,
                        outerColor: new Color(255, 55, 10, 0),
                        midColor: new Color(255, 130, 35, 0),
                        coreColor: new Color(255, 230, 150, 0),
                        alpha: 0.42f,
                        scrollSpeed: 180f,
                        isTelegraph: false
                    );
                }
            }
        }

        // Общий рендер красивого вертикального лазера / энергетического барьера с плавными краями и бегущими импульсами
        public static void DrawFancyVerticalBeam(
            SpriteBatch spriteBatch,
            float screenX,
            float topY,
            float height,
            float baseWidth,
            Color outerColor,
            Color midColor,
            Color coreColor,
            float alpha,
            float scrollSpeed,
            bool isTelegraph)
        {
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Texture2D glowTex = ModContent.Request<Texture2D>("Terraria/Images/Extra_49").Value;
            Texture2D flareTex = ModContent.Request<Texture2D>("Terraria/Images/Extra_98").Value;

            float time = Main.GlobalTimeWrappedHourly;
            float pulse = 0.92f + 0.08f * (float)Math.Sin(time * 24f);
            float w = baseWidth * pulse;

            if (isTelegraph)
            {
                // Тонкая прицельная линия-предупреждение с мягким ореолом
                spriteBatch.Draw(pixel, new Rectangle((int)(screenX - 8), (int)topY, 16, (int)height), outerColor * (0.15f * alpha));
                spriteBatch.Draw(pixel, new Rectangle((int)(screenX - 3), (int)topY, 6, (int)height), midColor * (0.35f * alpha));
                spriteBatch.Draw(pixel, new Rectangle((int)(screenX - 1), (int)topY, 2, (int)height), coreColor * (0.75f * alpha));
                return;
            }

            // Плавный 6-слойный градиент по ширине (никаких резких квадратных границ)
            float[] widthMults = { 3.2f, 2.2f, 1.45f, 0.95f, 0.55f, 0.24f };
            float[] alphaMults = { 0.10f, 0.20f, 0.38f, 0.65f, 0.85f, 1.00f };
            Color[] colors = { outerColor, outerColor, midColor, midColor, coreColor, coreColor };

            for (int i = 0; i < widthMults.Length; i++)
            {
                int layerW = Math.Max(2, (int)(w * widthMults[i]));
                Rectangle rect = new Rectangle((int)(screenX - layerW * 0.5f), (int)topY, layerW, (int)height);
                spriteBatch.Draw(pixel, rect, colors[i] * (alphaMults[i] * alpha));
            }

            // Бегущие вверх энергетические сгустки вдоль луча
            float spacing = 220f;
            float offset = (time * scrollSpeed) % spacing;
            Vector2 glowOrigin = glowTex.Size() * 0.5f;
            Vector2 flareOrigin = flareTex.Size() * 0.5f;

            for (float y = topY - spacing + (spacing - offset); y < topY + height + spacing; y += spacing)
            {
                Vector2 pos = new Vector2(screenX, y);
                spriteBatch.Draw(glowTex, pos, null, midColor * (0.45f * alpha), 0f, glowOrigin, new Vector2(w / 48f, 1.8f), SpriteEffects.None, 0f);
                spriteBatch.Draw(flareTex, pos, null, coreColor * (0.7f * alpha), 0f, flareOrigin, new Vector2(w / 60f, 2.2f), SpriteEffects.None, 0f);
            }
        }

        private bool IsClosingLaserActive()
        {
            int laserType = ModContent.ProjectileType<WofClosingLaser>();
            for (int i = 0; i < Main.maxProjectiles; i++)
            {
                if (Main.projectile[i].active && Main.projectile[i].type == laserType)
                    return true;
            }
            return false;
        }

        private int GetDashCooldown()
        {
            return OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 1140,
                DifficultyTier.Spike => 1320,
                _ => 1500
            };
        }

        private void TriggerPressureRelease(NPC wof)
        {
            if (Main.netMode != NetmodeID.Server)
                SoundEngine.PlaySound(SoundID.Item105 with { Pitch = -0.2f, Volume = 0.85f }, wof.Center);

            for (int i = 0; i < Main.maxPlayers; i++)
            {
                Player p = Main.player[i];
                if (!p.active || p.dead)
                    continue;

                if (Math.Abs(p.Center.X - wof.Center.X) <= WofHeatPlayer.GetSafeDistance() + 100f)
                {
                    p.GetModPlayer<WofHeatPlayer>().ResetHeat();
                }
            }
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (npc.type != NPCID.WallofFlesh)
                return;

            binaryWriter.Write(dashCooldown);
            binaryWriter.Write(telegraphTimer);
            binaryWriter.Write(dashTimer);
            binaryWriter.Write(dashDuration);
            bitWriter.WriteBit(released66);
            bitWriter.WriteBit(released33);
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            if (npc.type != NPCID.WallofFlesh)
                return;

            dashCooldown = binaryReader.ReadInt32();
            telegraphTimer = binaryReader.ReadInt32();
            dashTimer = binaryReader.ReadInt32();
            dashDuration = binaryReader.ReadInt32();
            released66 = bitReader.ReadBit();
            released33 = bitReader.ReadBit();
        }
    }

    // Стягивающий вертикальный лазер со звуком, тряской камеры и плавным многослойным свечением
    public class WofClosingLaser : ModProjectile
    {
        public override string Texture => "Terraria/Images/Projectile_" + ProjectileID.EyeLaser;

        private const float HalfHeight = 950f;
        private const float BeamWidth = 28f;
        private bool playedChargeSound = false;
        private bool playedFireSound = false;

        public override void SetDefaults()
        {
            Projectile.width = 28;
            Projectile.height = 28;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.penetrate = -1;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 200;
            Projectile.alpha = 255;
        }

        public override void AI()
        {
            int wofIndex = (int)Projectile.ai[0];
            float moveDir = Projectile.ai[1] >= 0f ? 1f : -1f;

            if (wofIndex < 0 || wofIndex >= Main.maxNPCs || !Main.npc[wofIndex].active || Main.npc[wofIndex].type != NPCID.WallofFlesh)
            {
                Projectile.Kill();
                return;
            }

            NPC wof = Main.npc[wofIndex];

            if (!playedChargeSound && Main.netMode != NetmodeID.Server)
            {
                playedChargeSound = true;
                SoundEngine.PlaySound(SoundID.Item15 with { Pitch = -0.3f, Volume = 0.9f }, Projectile.Center);
            }

            if (Projectile.timeLeft > 165)
            {
                Projectile.Center = new Vector2(Projectile.Center.X, wof.Center.Y);
                return;
            }

            if (!playedFireSound && Main.netMode != NetmodeID.Server)
            {
                playedFireSound = true;
                SoundEngine.PlaySound(SoundID.Zombie104 with { Pitch = 0.1f, Volume = 0.95f }, Projectile.Center);
                Main.instance.CameraModifiers.Add(new PunchCameraModifier(
                    Projectile.Center,
                    new Vector2(-moveDir, 0f),
                    strength: 7f,
                    vibrationCyclesPerSecond: 12f,
                    frames: 18,
                    distanceFalloff: 2000f,
                    uniqueIdentity: "WofLaserIgnite"
                ));
            }

            float approachSpeed = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 6.8f,
                DifficultyTier.Spike => 5.6f,
                _ => 4.6f
            };

            float stopX = wof.Center.X + moveDir * 480f;
            float nextX = Projectile.Center.X - moveDir * approachSpeed;

            bool reachedStop = (moveDir > 0f && nextX <= stopX) || (moveDir < 0f && nextX >= stopX);
            if (reachedStop)
            {
                Projectile.Center = new Vector2(stopX, wof.Center.Y);
                if (Projectile.timeLeft > 25)
                    Projectile.timeLeft = 25;
            }
            else
            {
                Projectile.Center = new Vector2(nextX, wof.Center.Y);
            }

            if (Main.netMode != NetmodeID.Server)
            {
                Lighting.AddLight(new Vector2(Projectile.Center.X, Main.LocalPlayer.Center.Y), 1.3f, 0.35f, 0.1f);
                if (Main.rand.NextBool(2))
                {
                    Vector2 dustPos = new Vector2(Projectile.Center.X + Main.rand.NextFloat(-14f, 14f), Main.LocalPlayer.Center.Y + Main.rand.NextFloat(-420f, 420f));
                    Dust d = Dust.NewDustPerfect(dustPos, DustID.SolarFlare, new Vector2(-moveDir * Main.rand.NextFloat(1f, 3f), Main.rand.NextFloat(-4f, -1f)), 100, Color.OrangeRed, 1.2f);
                    d.noGravity = true;
                }
            }
        }

        public override bool? CanDamage()
        {
            return Projectile.timeLeft <= 165 && Projectile.timeLeft > 20;
        }

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            Rectangle beamRect = new Rectangle(
                (int)(Projectile.Center.X - BeamWidth * 0.45f),
                (int)(Projectile.Center.Y - HalfHeight),
                (int)(BeamWidth * 0.9f),
                (int)(HalfHeight * 2f)
            );
            return beamRect.Intersects(targetHitbox);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            bool isTelegraph = Projectile.timeLeft > 165;
            float fade = Projectile.timeLeft < 25 ? Projectile.timeLeft / 25f : 1f;
            float screenX = Projectile.Center.X - Main.screenPosition.X;

            WallOfFleshOverpressureNPC.DrawFancyVerticalBeam(
                Main.spriteBatch,
                screenX,
                0f,
                Main.screenHeight,
                baseWidth: BeamWidth,
                outerColor: new Color(255, 45, 10, 0),
                midColor: new Color(255, 115, 25, 0),
                coreColor: new Color(255, 248, 215, 0),
                alpha: 0.95f * fade,
                scrollSpeed: 420f,
                isTelegraph: isTelegraph
            );

            return false;
        }
    }

    // Тепловой фронт (Heat Lock): наказывает за убегание слишком далеко от Стены
    public class WofHeatPlayer : ModPlayer
    {
        public int HeatStacks { get; private set; }
        private int heatTickTimer = 0;

        public static float GetSafeDistance()
        {
            return OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 780f,
                DifficultyTier.Spike => 850f,
                _ => 920f
            };
        }

        public void ResetHeat()
        {
            bool hadHeat = HeatStacks > 0;
            HeatStacks = 0;
            heatTickTimer = 0;

            if (Main.netMode != NetmodeID.Server && Player.whoAmI == Main.myPlayer && hadHeat)
            {
                CombatText.NewText(Player.getRect(), Color.Cyan, "HEAT COOLED");
                for (int i = 0; i < 14; i++)
                {
                    Dust d = Dust.NewDustDirect(Player.position, Player.width, Player.height, DustID.IceTorch, Main.rand.NextFloat(-2f, 2f), Main.rand.NextFloat(-3f, -1f), 100, default, 1.3f);
                    d.noGravity = true;
                }
            }
        }

        public override void PostUpdate()
        {
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.None || !Player.active || Player.dead)
            {
                HeatStacks = 0;
                return;
            }

            if (Main.wofNPCIndex < 0 || Main.wofNPCIndex >= Main.maxNPCs)
            {
                HeatStacks = 0;
                return;
            }

            NPC wof = Main.npc[Main.wofNPCIndex];
            if (!wof.active || wof.type != NPCID.WallofFlesh)
            {
                HeatStacks = 0;
                return;
            }

            float distX = Math.Abs(Player.Center.X - wof.Center.X);
            float safeDistance = GetSafeDistance();

            int ticksPerStack = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 90,
                DifficultyTier.Spike => 120,
                _ => 150
            };

            if (distX > safeDistance)
            {
                heatTickTimer++;
                if (heatTickTimer >= ticksPerStack)
                {
                    heatTickTimer = 0;
                    if (HeatStacks < 5)
                    {
                        HeatStacks++;
                        if (Main.netMode != NetmodeID.Server && Player.whoAmI == Main.myPlayer)
                        {
                            SoundEngine.PlaySound(SoundID.Item20 with { Pitch = -0.3f + HeatStacks * 0.1f, Volume = 0.55f }, Player.Center);
                            CombatText.NewText(Player.getRect(), Color.OrangeRed, $"HEAT {HeatStacks}/5");
                        }
                    }
                }

                if (HeatStacks >= 3)
                    Player.AddBuff(BuffID.OnFire3, 30);
            }
            else
            {
                if (HeatStacks > 0)
                {
                    heatTickTimer++;
                    if (heatTickTimer >= 90)
                    {
                        heatTickTimer = 0;
                        HeatStacks--;
                    }
                }
            }

            if (HeatStacks > 0 && Main.netMode != NetmodeID.Server)
            {
                Lighting.AddLight(Player.Center, 0.25f * HeatStacks, 0.06f * HeatStacks, 0f);
                if (Main.rand.NextBool(Math.Max(1, 7 - HeatStacks)))
                {
                    Dust d = Dust.NewDustDirect(Player.position, Player.width, Player.height, DustID.SolarFlare, 0f, -1.8f, 100, Color.OrangeRed, 0.9f + HeatStacks * 0.12f);
                    d.noGravity = true;
                }
            }
        }

        public override void UpdateBadLifeRegen()
        {
            if (HeatStacks <= 0)
                return;

            if (Player.lifeRegen > 0)
                Player.lifeRegen = 0;

            Player.lifeRegenTime = 0;
            Player.lifeRegen -= HeatStacks * 4;
        }
    }
}
