using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure.Comon
{
    public class SkeletronPrimeOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        private const int AimDuration = 55;           // ~0.9 сек наводки до выстрела
        private const int AimLockTicks = 14;          // последние ~0.23 сек угол фиксируется
        private const int InitialCooldown = 180;      // 3 сек до первого выстрела
        private const int CooldownOverdose = 225;     // ~3.75 сек на Overdose
        private const int CooldownSpike = 300;        // 5 сек на Spike
        private const float CannonDrawScale = 1.4f;   // множитель размера спрайта пушки (подкрути под свою текстуру)
        private const float FlashSizeMultiplier = 1.55f; // размер блика при выстреле

        private bool spawnedExtraPrimeLimbs = false;
        private bool isBouncyBoulderCannon = false;
        private bool isAiming = false;
        private bool hasReceivedInitialSync = false;

        private int boulderCooldown = InitialCooldown;
        private float customArmTimer = 0f;
        private float aimAngle = 0f;
        private float lastShotRotation = 0f;
        private byte shotSequence = 0;

        // Клиентские визуальные таймеры вспышки и отдачи
        private float shotFlash = 0f;
        private float recoilOffset = 0f;

        public bool IsBouncyBoulderCannon => isBouncyBoulderCannon;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.SkeletronPrime
                || entity.type == NPCID.PrimeCannon
                || entity.type == NPCID.PrimeSaw
                || entity.type == NPCID.PrimeVice
                || entity.type == NPCID.PrimeLaser;
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (npc.type != NPCID.PrimeCannon)
                return;

            bitWriter.WriteBit(isBouncyBoulderCannon);
            bitWriter.WriteBit(isAiming);

            if (isBouncyBoulderCannon)
            {
                binaryWriter.Write((short)Math.Clamp(boulderCooldown, 0, short.MaxValue));
                binaryWriter.Write(customArmTimer);
                binaryWriter.Write(aimAngle);
                binaryWriter.Write(shotSequence);
                binaryWriter.Write(lastShotRotation);
            }
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            if (npc.type != NPCID.PrimeCannon)
                return;

            isBouncyBoulderCannon = bitReader.ReadBit();
            isAiming = bitReader.ReadBit();

            if (isBouncyBoulderCannon)
            {
                boulderCooldown = binaryReader.ReadInt16();
                customArmTimer = binaryReader.ReadSingle();
                aimAngle = binaryReader.ReadSingle();
                byte incomingShotSeq = binaryReader.ReadByte();
                float incomingShotRot = binaryReader.ReadSingle();

                // Проигрываем блик, отдачу и звук при каждом новом выстреле с сервера
                if (hasReceivedInitialSync && incomingShotSeq != shotSequence)
                {
                    shotSequence = incomingShotSeq;
                    lastShotRotation = incomingShotRot;
                    npc.rotation = incomingShotRot;
                    TriggerShotEffects(npc, incomingShotRot + MathHelper.PiOver2);
                }
                else
                {
                    shotSequence = incomingShotSeq;
                    lastShotRotation = incomingShotRot;
                }

                hasReceivedInitialSync = true;
            }
        }

        private void TriggerShotEffects(NPC npc, float fireAngle)
        {
            Vector2 forward = fireAngle.ToRotationVector2();
            float scale = npc.scale * CannonDrawScale;
            Vector2 muzzlePos = npc.Center + forward * (30f * scale);

            shotFlash = 1f;
            recoilOffset = 14f;
            npc.velocity -= forward * 9f;

            if (Main.dedServ)
                return;

            // Плотный выстрел пушки + короткий звонкий отскок
            SoundEngine.PlaySound(SoundID.Item61 with { Pitch = -0.18f, Volume = 0.85f }, muzzlePos);
            SoundEngine.PlaySound(SoundID.Item10 with { Pitch = 0.55f, Volume = 0.45f }, muzzlePos);

            Lighting.AddLight(muzzlePos, 1.45f, 0.5f, 1.05f);

            // Короткие розовые искры выстрела
            for (int i = 0; i < 10; i++)
            {
                Vector2 sparkVel = forward.RotatedByRandom(0.45f) * Main.rand.NextFloat(4f, 10.5f);
                Dust d = Dust.NewDustPerfect(muzzlePos, DustID.PinkTorch, sparkVel, 100, default, Main.rand.NextFloat(1.05f, 1.7f));
                d.noGravity = true;
            }

            // Лёгкий дымок
            for (int i = 0; i < 3; i++)
            {
                Vector2 smokeVel = forward.RotatedByRandom(0.35f) * Main.rand.NextFloat(1.5f, 4f);
                Dust s = Dust.NewDustPerfect(muzzlePos, DustID.Smoke, smokeVel, 140, new Color(240, 200, 225), Main.rand.NextFloat(0.9f, 1.3f));
                s.noGravity = true;
            }
        }

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (isBouncyBoulderCannon && npc.type == NPCID.PrimeCannon)
            {
                Texture2D tex = ModContent.Request<Texture2D>("Overpressure/Assets/PrimeBoulderCannon").Value;
                Vector2 forward = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                float scale = npc.scale * CannonDrawScale;

                Vector2 drawCenter = npc.Center - forward * (recoilOffset * npc.scale) - screenPos;
                Vector2 origin = tex.Size() * 0.5f;

                spriteBatch.Draw(tex, drawCenter, null, drawColor, npc.rotation, origin, scale, SpriteEffects.None, 0f);

                // Ультракороткий острый блик у дула (Alpha = 0 даёт аддитивное свечение в текущем батче)
                if (shotFlash > 0.01f)
                {
                    Texture2D pixel = TextureAssets.MagicPixel.Value;
                    Rectangle unitRect = new Rectangle(0, 0, 1, 1);
                    Vector2 unitOrigin = new Vector2(0.5f, 0.5f);

                    Vector2 muzzleScreenPos = drawCenter + forward * (tex.Height * 0.48f * scale);
                    float flash = shotFlash;
                    float flareScale = flash * FlashSizeMultiplier;

                    Color outerPink = new Color(255, 90, 200, 0) * (flash * 0.92f);
                    Color innerWhite = new Color(255, 240, 252, 0) * flash;

                    float mainRot = forward.ToRotation();
                    float crossRot = mainRot + MathHelper.PiOver2;

                    spriteBatch.Draw(pixel, muzzleScreenPos + forward * (10f * flareScale), unitRect, outerPink, mainRot, unitOrigin, new Vector2(58f * flareScale, 7.5f * flareScale), SpriteEffects.None, 0f);
                    spriteBatch.Draw(pixel, muzzleScreenPos, unitRect, outerPink, crossRot, unitOrigin, new Vector2(48f * flareScale, 5.5f * flareScale), SpriteEffects.None, 0f);
                    spriteBatch.Draw(pixel, muzzleScreenPos, unitRect, outerPink * 0.72f, mainRot + MathHelper.PiOver4, unitOrigin, new Vector2(30f * flareScale, 3.2f * flareScale), SpriteEffects.None, 0f);
                    spriteBatch.Draw(pixel, muzzleScreenPos, unitRect, outerPink * 0.72f, mainRot - MathHelper.PiOver4, unitOrigin, new Vector2(30f * flareScale, 3.2f * flareScale), SpriteEffects.None, 0f);

                    spriteBatch.Draw(pixel, muzzleScreenPos, unitRect, innerWhite, mainRot, unitOrigin, new Vector2(28f * flareScale, 4.2f * flareScale), SpriteEffects.None, 0f);
                    spriteBatch.Draw(pixel, muzzleScreenPos, unitRect, innerWhite, crossRot, unitOrigin, new Vector2(22f * flareScale, 3.8f * flareScale), SpriteEffects.None, 0f);
                }

                return false;
            }

            return true;
        }

        public override bool PreAI(NPC npc)
        {
            // Для головы и обычных рук оставляем ванильный ИИ
            if (npc.type != NPCID.PrimeCannon || !isBouncyBoulderCannon)
                return true;

            if (!npc.active)
                return false;

            float visualScale = npc.scale * CannonDrawScale;

            // Быстрое затухание блика и отдачи (работает и во время вращения на Overdose)
            if (shotFlash > 0f)
            {
                shotFlash = Math.Max(0f, shotFlash - 0.24f); // 4-5 тиков (~0.07 сек)
                if (!Main.dedServ && shotFlash > 0f)
                {
                    Vector2 fwd = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                    Lighting.AddLight(npc.Center + fwd * (28f * visualScale), 1.3f * shotFlash, 0.45f * shotFlash, 0.98f * shotFlash);
                }
            }
            if (recoilOffset > 0.05f)
                recoilOffset *= 0.78f;
            else
                recoilOffset = 0f;

            int headIndex = (int)npc.ai[1];
            if (headIndex < 0 || headIndex >= Main.maxNPCs || !Main.npc[headIndex].active || Main.npc[headIndex].type != NPCID.SkeletronPrime)
            {
                if (Main.netMode != NetmodeID.MultiplayerClient)
                {
                    npc.life = 0;
                    npc.HitEffect();
                    npc.active = false;
                }
                return false;
            }

            NPC head = Main.npc[headIndex];
            npc.target = head.target;
            npc.timeLeft = 10;

            bool isSpinningOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose
                && head.ai[1] == 1f
                && head.ai[2] > 30f;

            // Во время крутки на Overdose орбитой и ровным положением пушки рулит PostAI
            if (isSpinningOverdose)
            {
                isAiming = false;
                return false;
            }

            Player target = (head.target >= 0 && head.target < Main.maxPlayers) ? Main.player[head.target] : null;
            bool hasValidTarget = target != null && target.active && !target.dead && head.ai[1] != 3f;

            // В ванили ось X у ai[0] инвертирована: ai[0] < 0f -> правая сторона (+X), ai[0] > 0f -> левая сторона (-X)
            float sideSign = npc.ai[0] > 0f ? -1f : 1f;

            // Рука тянется вверх и плавно ходит по широкой живой дуге на противоположной от ванильной пушки стороне
            customArmTimer += 1f;

            float swayX = (float)Math.Sin(customArmTimer * 0.028f) * 42f + (float)Math.Sin(customArmTimer * 0.014f) * 18f;
            float swayY = (float)Math.Cos(customArmTimer * 0.036f) * 58f + (float)Math.Sin(customArmTimer * 0.017f) * 20f;

            Vector2 targetPos = head.Center + new Vector2(sideSign * 135f + swayX, -205f + swayY);

            // Лёгкое смещение руки в сторону игрока, чтобы она не выглядела приклеенной к одной точке
            if (hasValidTarget)
            {
                targetPos += (target.Center - head.Center).SafeNormalize(Vector2.Zero) * 32f;
            }

            // Не даём целевой точке переползать на сторону ванильной пушки
            float minSideOffset = 80f;
            if (sideSign < 0f && targetPos.X > head.Center.X - minSideOffset)
                targetPos.X = head.Center.X - minSideOffset;
            else if (sideSign > 0f && targetPos.X < head.Center.X + minSideOffset)
                targetPos.X = head.Center.X + minSideOffset;

            // Во время последних тиков перед выстрелом пушка слегка подаётся назад, как при замахе
            if (isAiming && boulderCooldown <= 24)
            {
                Vector2 aimFwd = (aimAngle + MathHelper.PiOver2).ToRotationVector2();
                targetPos -= aimFwd * 22f;
            }

            Vector2 desiredVel = (targetPos - npc.Center) * 0.11f + head.velocity * 0.92f;
            float maxSpeed = 26f;
            if (desiredVel.Length() > maxSpeed)
                desiredVel = Vector2.Normalize(desiredVel) * maxSpeed;

            npc.velocity = Vector2.Lerp(npc.velocity, desiredVel, 0.16f);

            // Поворот ствола: в покое расслабленно качается (слегка реагируя на инерцию и сторону игрока), при наводке — на цель
            if (isAiming && hasValidTarget)
            {
                float rotSpeed = boulderCooldown <= AimLockTicks ? 0.26f : 0.14f;
                npc.rotation = npc.rotation.AngleLerp(aimAngle, rotSpeed);

                // Короткая еле заметная искра у дула во время фиксации перед выстрелом
                if (!Main.dedServ && boulderCooldown <= AimLockTicks && Main.rand.NextBool(4))
                {
                    Vector2 fwd = (npc.rotation + MathHelper.PiOver2).ToRotationVector2();
                    Dust d = Dust.NewDustPerfect(npc.Center + fwd * (28f * visualScale), DustID.PinkTorch, -fwd * 1.5f, 120, default, 0.85f);
                    d.noGravity = true;
                }
            }
            else
            {
                float idleSway = (float)Math.Sin(customArmTimer * 0.026f) * 0.24f;
                float velTilt = MathHelper.Clamp(npc.velocity.X * 0.022f, -0.32f, 0.32f);
                float neutralRot = -sideSign * 0.22f + idleSway + velTilt;

                if (hasValidTarget)
                {
                    float loosePlayerRot = (target.Center - npc.Center).ToRotation() - MathHelper.PiOver2;
                    neutralRot = neutralRot.AngleLerp(loosePlayerRot, 0.32f);
                }

                npc.rotation = npc.rotation.AngleLerp(neutralRot, 0.075f);
            }

            // Отсчёт до выстрела
            if (boulderCooldown > 0)
                boulderCooldown--;

            if (Main.netMode == NetmodeID.MultiplayerClient)
                return false;

            if (!hasValidTarget)
            {
                if (isAiming)
                {
                    isAiming = false;
                    npc.netUpdate = true;
                }
                return false;
            }

            // Сервер управляет фазой наводки и синхронизирует угол клиентам
            if (boulderCooldown <= AimDuration && boulderCooldown > 0)
            {
                if (!isAiming)
                {
                    isAiming = true;
                    Vector2 leadPos = target.Center + target.velocity * 7f;
                    aimAngle = (leadPos - npc.Center).ToRotation() - MathHelper.PiOver2;
                    npc.netUpdate = true;
                }
                else if (boulderCooldown > AimLockTicks)
                {
                    Vector2 leadPos = target.Center + target.velocity * 7f;
                    float desiredAim = (leadPos - npc.Center).ToRotation() - MathHelper.PiOver2;
                    aimAngle = aimAngle.AngleLerp(desiredAim, 0.2f);

                    if (boulderCooldown % 6 == 0)
                        npc.netUpdate = true;
                }
                else if (boulderCooldown == AimLockTicks)
                {
                    npc.netUpdate = true;
                }
            }

            // Выстрел строго по текущему направлению ствола
            if (boulderCooldown <= 0)
            {
                float fireAngle = npc.rotation + MathHelper.PiOver2;
                Vector2 fireDir = fireAngle.ToRotationVector2();

                bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
                float speed = isOverdose ? 22f : 18f;
                int damage = isOverdose ? 40 : 30;

                Vector2 vel = fireDir * speed + new Vector2(0f, -1.5f);
                Vector2 muzzlePos = npc.Center + fireDir * (32f * visualScale);

                Projectile.NewProjectile(
                    npc.GetSource_FromAI(),
                    muzzlePos,
                    vel,
                    ProjectileID.BouncyBoulder,
                    damage,
                    2f,
                    Main.myPlayer
                );

                unchecked
                {
                    shotSequence++;
                }
                lastShotRotation = npc.rotation;
                isAiming = false;
                boulderCooldown = isOverdose ? CooldownOverdose : CooldownSpike;

                TriggerShotEffects(npc, fireAngle);

                npc.netUpdate = true;
                if (Main.netMode == NetmodeID.Server)
                    NetMessage.SendData(MessageID.SyncNPC, number: npc.whoAmI);
            }

            return false;
        }

        public override void AI(NPC npc)
        {
            if (!npc.active || Main.netMode == NetmodeID.MultiplayerClient)
                return;

            int extraLimbs = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Overdose => 2,
                DifficultyTier.Spike => 1,
                _ => 0
            };

            if (npc.type == NPCID.SkeletronPrime && extraLimbs > 0 && !spawnedExtraPrimeLimbs)
            {
                // Находим ванильную пушку; если на первом тике она ещё не появилась, ждём следующий тик
                bool foundVanillaCannon = false;
                float firstSide = 2f;
                for (int k = 0; k < Main.maxNPCs; k++)
                {
                    NPC other = Main.npc[k];
                    if (other.active && other.type == NPCID.PrimeCannon && (int)other.ai[1] == npc.whoAmI && other.ai[0] != 0f)
                    {
                        firstSide = other.ai[0] < 0f ? 2f : -2f;
                        foundVanillaCannon = true;
                        break;
                    }
                }

                if (!foundVanillaCannon && npc.ai[0] == 0f)
                    return;

                spawnedExtraPrimeLimbs = true;

                int[] randomPool = new int[]
                {
                    NPCID.PrimeCannon,
                    NPCID.PrimeSaw,
                    NPCID.PrimeVice,
                    NPCID.PrimeLaser
                };

                int randomSecondType = randomPool[Main.rand.Next(randomPool.Length)];

                for (int i = 0; i < extraLimbs; i++)
                {
                    float side = (i == 0) ? firstSide : -firstSide;
                    int typeToSpawn = (i == 0) ? NPCID.PrimeCannon : randomSecondType;

                    int limbIndex = NPC.NewNPC(
                        npc.GetSource_FromAI(),
                        (int)npc.Center.X,
                        (int)npc.Center.Y,
                        typeToSpawn,
                        npc.whoAmI
                    );

                    if (limbIndex >= 0 && limbIndex < Main.maxNPCs)
                    {
                        NPC limb = Main.npc[limbIndex];
                        limb.ai[0] = side;
                        limb.ai[1] = npc.whoAmI;
                        limb.target = npc.target;

                        if (i == 0)
                        {
                            var global = limb.GetGlobalNPC<SkeletronPrimeOverpressureNPC>();
                            global.isBouncyBoulderCannon = true;
                            global.boulderCooldown = InitialCooldown;
                        }

                        limb.netUpdate = true;

                        // Мгновенно досылаем флаг кастомной пушки клиентам в том же тике
                        if (Main.netMode == NetmodeID.Server)
                            NetMessage.SendData(MessageID.SyncNPC, number: limbIndex);
                    }
                }
            }
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.active)
                return;

            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose
                && (npc.type == NPCID.PrimeCannon || npc.type == NPCID.PrimeSaw || npc.type == NPCID.PrimeVice || npc.type == NPCID.PrimeLaser))
            {
                int headIndex = (int)npc.ai[1];
                if (headIndex >= 0 && headIndex < Main.maxNPCs)
                {
                    NPC head = Main.npc[headIndex];
                    if (head.active && head.type == NPCID.SkeletronPrime && head.ai[1] == 1f && head.ai[2] > 30f)
                    {
                        int totalHands = 0;
                        int myOrder = 0;
                        for (int i = 0; i < Main.maxNPCs; i++)
                        {
                            NPC other = Main.npc[i];
                            if (other.active
                                && (other.type == NPCID.PrimeCannon || other.type == NPCID.PrimeSaw || other.type == NPCID.PrimeVice || other.type == NPCID.PrimeLaser)
                                && (int)other.ai[1] == headIndex)
                            {
                                if (i == npc.whoAmI)
                                    myOrder = totalHands;
                                totalHands++;
                            }
                        }

                        if (totalHands > 0)
                        {
                            float activeTime = head.ai[2] - 30f;
                            float ramp = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp(activeTime / 90f, 0f, 1f));

                            float baseAngle = 0.065f * (activeTime - 45f * ramp);
                            float angle = baseAngle + (MathHelper.TwoPi * myOrder / totalHands);

                            float radius = MathHelper.Lerp(150f, 205f, ramp);
                            Vector2 targetPos = head.Center + angle.ToRotationVector2() * radius;

                            float pull = MathHelper.Lerp(0.03f, 0.13f, ramp);
                            Vector2 desiredVel = (targetPos - npc.Center) * pull + head.velocity * 0.9f;
                            npc.velocity = Vector2.Lerp(npc.velocity, desiredVel, MathHelper.Lerp(0.08f, 0.22f, ramp));

                            if (npc.type == NPCID.PrimeCannon && isBouncyBoulderCannon)
                            {
                                // Рука идёт по орбите, а сама пушка держится ровно с лёгким наклоном от движения (не крутится пропеллером)
                                float steadyRot = MathHelper.Clamp(npc.velocity.X * 0.015f, -0.26f, 0.26f);
                                npc.rotation = npc.rotation.AngleLerp(steadyRot, 0.14f);
                            }
                            else
                            {
                                float targetRot = angle - MathHelper.PiOver2;
                                npc.rotation = npc.rotation.AngleLerp(targetRot, 0.14f * ramp);
                            }
                        }
                    }
                }
            }
        }
    }

    public class PrimeBoulderCannonBombBlocker : GlobalProjectile
    {
        public override bool InstancePerEntity => true;

        private bool fromPrimeBoulderCannon = false;

        public override bool AppliesToEntity(Projectile entity, bool lateInstantiation)
        {
            return entity.type == ProjectileID.BombSkeletronPrime
                || entity.type == ProjectileID.BouncyBoulder;
        }

        public override void OnSpawn(Projectile projectile, IEntitySource source)
        {
            if (source is EntitySource_Parent parent
                && parent.Entity is NPC parentNpc
                && parentNpc.type == NPCID.PrimeCannon
                && parentNpc.TryGetGlobalNPC(out SkeletronPrimeOverpressureNPC global)
                && global.IsBouncyBoulderCannon)
            {
                if (projectile.type == ProjectileID.BombSkeletronPrime)
                {
                    projectile.active = false;
                }
                else if (projectile.type == ProjectileID.BouncyBoulder)
                {
                    fromPrimeBoulderCannon = true;
                    projectile.friendly = false;
                    projectile.hostile = true;
                    projectile.trap = false;
                    projectile.netUpdate = true;
                }
            }
        }

        public override void SendExtraAI(Projectile projectile, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (projectile.type != ProjectileID.BouncyBoulder)
                return;

            bitWriter.WriteBit(fromPrimeBoulderCannon);
        }

        public override void ReceiveExtraAI(Projectile projectile, BitReader bitReader, BinaryReader binaryReader)
        {
            if (projectile.type != ProjectileID.BouncyBoulder)
                return;

            fromPrimeBoulderCannon = bitReader.ReadBit();
            if (fromPrimeBoulderCannon)
            {
                projectile.friendly = false;
                projectile.hostile = true;
                projectile.trap = false;
            }
        }

        public override void PostAI(Projectile projectile)
        {
            if (fromPrimeBoulderCannon && projectile.type == ProjectileID.BouncyBoulder)
            {
                projectile.friendly = false;
                projectile.hostile = true;
                projectile.trap = false;
            }
        }

        public override bool? CanHitNPC(Projectile projectile, NPC target)
        {
            if (fromPrimeBoulderCannon
                && projectile.type == ProjectileID.BouncyBoulder
                && (target.type == NPCID.SkeletronPrime
                    || target.type == NPCID.PrimeCannon
                    || target.type == NPCID.PrimeSaw
                    || target.type == NPCID.PrimeVice
                    || target.type == NPCID.PrimeLaser))
            {
                return false;
            }

            return base.CanHitNPC(projectile, target);
        }
    }
}
