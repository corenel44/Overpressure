using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure.Comon
{
    public class GolemOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        // Хлопок: 0 кд, 1 размах, 2 заряд, 3 удар, 4 откат
        private byte clapState = 0;
        private int clapTimer = 0;
        private Vector2 clapTargetPos = Vector2.Zero;
        private int clapFlareTimer = 0;

        // Связка тела и головы: 0 кд, 1 телеграф, 2 луч
        private byte tetherState = 0;
        private int tetherTimer = 0;

        // Оторванная голова
        private int spikyBallTimer = 0;
        private byte crossState = 0; // 0 кд, 1 телеграф, 2 вращение
        private int crossTimer = 0;
        private float crossAngle = 0f;
        private sbyte crossDir = 1;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.Golem
                || entity.type == NPCID.GolemHead
                || entity.type == NPCID.GolemHeadFree
                || entity.type == NPCID.GolemFistLeft
                || entity.type == NPCID.GolemFistRight;
        }

        private static bool IsActiveTier()
        {
            return OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike
                || OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
        }

        private static NPC FindNPCByType(int type)
        {
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                if (Main.npc[i].active && Main.npc[i].type == type)
                    return Main.npc[i];
            }
            return null;
        }

        private static NPC FindGolemBody()
        {
            if (NPC.golemBoss >= 0 && NPC.golemBoss < Main.maxNPCs
                && Main.npc[NPC.golemBoss].active && Main.npc[NPC.golemBoss].type == NPCID.Golem)
            {
                return Main.npc[NPC.golemBoss];
            }
            return FindNPCByType(NPCID.Golem);
        }

        private static void SyncNPCNow(NPC npc)
        {
            if (Main.netMode == NetmodeID.Server)
                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
            else if (Main.netMode == NetmodeID.SinglePlayer)
                npc.netUpdate = true;
        }

        public override void AI(NPC npc)
        {
            if (!npc.active || !IsActiveTier())
                return;

            bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;

            if (npc.type == NPCID.Golem)
            {
                if (clapFlareTimer > 0)
                    clapFlareTimer--;

                NPC leftFist = FindNPCByType(NPCID.GolemFistLeft);
                NPC rightFist = FindNPCByType(NPCID.GolemFistRight);
                bool bothFistsAlive = leftFist != null && rightFist != null;

                if (!bothFistsAlive)
                {
                    if (clapState != 0)
                    {
                        clapState = 0;
                        clapTimer = 0;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                            SyncNPCNow(npc);
                    }
                }
                else
                {
                    int cooldown = isOverdose ? 165 : 225;
                    int windupTicks = isOverdose ? 28 : 34;
                    int telegraphTicks = isOverdose ? 16 : 22;
                    int slamTicks = 10;
                    int recoverTicks = 18;

                    if (Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        if (clapState > 0)
                            clapTimer++;
                    }
                    else
                    {
                        clapTimer++;
                        Player target = Main.player[npc.target];

                        if (clapState == 0)
                        {
                            if (clapTimer >= cooldown && target.active && !target.dead && Vector2.Distance(npc.Center, target.Center) < 1150f)
                            {
                                clapState = 1;
                                clapTimer = 0;
                                clapTargetPos = target.Center;
                                SyncNPCNow(npc);
                            }
                        }
                        else if (clapState == 1)
                        {
                            if (target.active && !target.dead && clapTimer < windupTicks * 0.65f)
                                clapTargetPos = Vector2.Lerp(clapTargetPos, target.Center + target.velocity * 12f, 0.18f);

                            if (clapTimer >= windupTicks)
                            {
                                clapState = 2;
                                clapTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                        else if (clapState == 2)
                        {
                            if (clapTimer >= telegraphTicks)
                            {
                                clapState = 3;
                                clapTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                        else if (clapState == 3)
                        {
                            if (clapTimer >= slamTicks)
                            {
                                clapState = 4;
                                clapTimer = 0;

                                int projCount = isOverdose ? 6 : 4;
                                int damage = isOverdose ? 32 : 24;
                                float speed = isOverdose ? 11.5f : 9.5f;

                                for (int i = 0; i < projCount; i++)
                                {
                                    float angle = MathHelper.TwoPi * i / projCount + MathHelper.PiOver4;
                                    Vector2 vel = angle.ToRotationVector2() * speed;
                                    Projectile.NewProjectile(npc.GetSource_FromAI(), clapTargetPos, vel, ProjectileID.Fireball, damage, 1f, Main.myPlayer);
                                }

                                SyncNPCNow(npc);
                            }
                        }
                        else if (clapState == 4)
                        {
                            if (clapTimer >= recoverTicks)
                            {
                                clapState = 0;
                                clapTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                    }

                    if (!Main.dedServ && clapState > 0)
                    {
                        if (clapState == 2 && clapTimer == 1)
                            SoundEngine.PlaySound(SoundID.Item15 with { Volume = 0.75f, Pitch = -0.25f }, clapTargetPos);

                        if (clapState == 3 && clapTimer == 1)
                            SoundEngine.PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 0.9f, Pitch = -0.35f }, clapTargetPos);

                        if (clapState == 2 && Main.rand.NextBool(2))
                        {
                            Vector2 dPos = Vector2.Lerp(clapTargetPos + new Vector2(-240f, 0f), clapTargetPos + new Vector2(240f, 0f), Main.rand.NextFloat());
                            Dust d = Dust.NewDustPerfect(dPos, DustID.SolarFlare, Vector2.Zero, 80, default, 1.3f);
                            d.noGravity = true;
                        }

                        if (clapState == 4 && clapTimer == 1)
                        {
                            clapFlareTimer = 18;
                            SoundEngine.PlaySound(SoundID.Item70 with { Volume = 1.0f, Pitch = -0.2f }, clapTargetPos);
                            SoundEngine.PlaySound(SoundID.DD2_OgreGroundPound with { Volume = 0.85f, Pitch = 0.1f }, clapTargetPos);

                            for (int d = 0; d < 32; d++)
                            {
                                float ang = MathHelper.TwoPi * d / 32f + Main.rand.NextFloat(-0.1f, 0.1f);
                                Vector2 vel = ang.ToRotationVector2() * Main.rand.NextFloat(3.5f, 9.5f);
                                int dustType = d % 2 == 0 ? DustID.SolarFlare : DustID.Torch;
                                Dust dust = Dust.NewDustPerfect(clapTargetPos, dustType, vel, 60, default, Main.rand.NextFloat(1.4f, 2.2f));
                                dust.noGravity = true;
                            }
                        }
                    }
                }

                // Редкая связка тела и головы во 2 фазе
                NPC freeHead = FindNPCByType(NPCID.GolemHeadFree);
                if (freeHead == null)
                {
                    if (tetherState != 0)
                    {
                        tetherState = 0;
                        tetherTimer = 0;
                        if (Main.netMode != NetmodeID.MultiplayerClient)
                            SyncNPCNow(npc);
                    }
                }
                else
                {
                    int tetherCooldown = isOverdose ? 540 : 690;
                    int tetherTelegraph = 50;
                    int tetherDuration = isOverdose ? 150 : 120;

                    if (Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        if (tetherState > 0)
                            tetherTimer++;
                    }
                    else
                    {
                        GolemOverpressureNPC headGlobal = freeHead.GetGlobalNPC<GolemOverpressureNPC>();
                        tetherTimer++;

                        if (tetherState == 0)
                        {
                            if (tetherTimer >= tetherCooldown && headGlobal.crossState == 0)
                            {
                                tetherState = 1;
                                tetherTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                        else if (tetherState == 1)
                        {
                            if (tetherTimer >= tetherTelegraph)
                            {
                                tetherState = 2;
                                tetherTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                        else if (tetherState == 2)
                        {
                            if (tetherTimer >= tetherDuration)
                            {
                                tetherState = 0;
                                tetherTimer = 0;
                                SyncNPCNow(npc);
                            }
                        }
                    }

                    if (!Main.dedServ && tetherState > 0)
                    {
                        if (tetherState == 1 && tetherTimer == 1)
                            SoundEngine.PlaySound(SoundID.Item15 with { Volume = 0.85f, Pitch = -0.35f }, npc.Center);

                        if (tetherState == 2 && tetherTimer == 1)
                            SoundEngine.PlaySound(SoundID.Zombie104 with { Volume = 0.75f, Pitch = 0.25f }, npc.Center);

                        if (tetherState == 2 && tetherTimer % 18 == 0)
                            SoundEngine.PlaySound(SoundID.Item91 with { Volume = 0.55f, Pitch = -0.15f }, npc.Center);

                        if (tetherState == 2)
                        {
                            if (Main.rand.NextBool(2))
                            {
                                Vector2 p = Vector2.Lerp(npc.Center, freeHead.Center, Main.rand.NextFloat());
                                Dust d = Dust.NewDustPerfect(p, DustID.SolarFlare, Main.rand.NextVector2Circular(2.8f, 2.8f), 60, default, 1.5f);
                                d.noGravity = true;
                            }

                            Player local = Main.LocalPlayer;
                            if (local.active && !local.dead && !local.immune)
                            {
                                float colPoint = 0f;
                                if (Collision.CheckAABBvLineCollision(local.position, local.Size, npc.Center, freeHead.Center, 18f, ref colPoint))
                                {
                                    // Урон с учётом пост-плантерной брони
                                    int baseDmg = Main.masterMode ? 240 : (Main.expertMode ? 190 : 140);
                                    if (isOverdose)
                                        baseDmg += 35;
                                    int hitDir = local.Center.X < npc.Center.X ? -1 : 1;
                                    local.Hurt(PlayerDeathReason.ByNPC(npc.whoAmI), baseDmg, hitDir);
                                    local.AddBuff(BuffID.OnFire3, 180);
                                }
                            }
                        }
                    }
                }
            }

            if (npc.type == NPCID.GolemHeadFree)
            {
                int crossCooldown = isOverdose ? 330 : 420;
                int crossTelegraph = 40;
                int crossDuration = isOverdose ? 175 : 145;
                float spinSpeed = isOverdose ? 0.023f : 0.017f;

                if (Main.netMode == NetmodeID.MultiplayerClient)
                {
                    if (crossState > 0)
                    {
                        crossTimer++;
                        if (crossState == 2)
                            crossAngle += spinSpeed * crossDir;
                    }
                }
                else
                {
                    NPC body = FindGolemBody();
                    bool tetherActive = body != null && body.GetGlobalNPC<GolemOverpressureNPC>().tetherState != 0;

                    if (crossState == 0)
                    {
                        spikyBallTimer++;
                        int spikyInterval = isOverdose ? 120 : 170;
                        if (spikyBallTimer >= spikyInterval)
                        {
                            spikyBallTimer = 0;
                            int spikyDmg = isOverdose ? 26 : 20;
                            Vector2 vel = new Vector2(Main.rand.NextFloat(-3.2f, 3.2f), Main.rand.NextFloat(1.5f, 3.6f));
                            Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Bottom, vel, ProjectileID.SpikyBallTrap, spikyDmg, 1f, Main.myPlayer);
                        }
                    }

                    crossTimer++;
                    if (crossState == 0)
                    {
                        if (crossTimer >= crossCooldown && !tetherActive)
                        {
                            crossState = 1;
                            crossTimer = 0;
                            crossAngle = Main.rand.NextFloat(MathHelper.PiOver2);
                            crossDir = (sbyte)(Main.rand.NextBool() ? 1 : -1);
                            SyncNPCNow(npc);
                        }
                    }
                    else if (crossState == 1)
                    {
                        if (crossTimer >= crossTelegraph)
                        {
                            crossState = 2;
                            crossTimer = 0;
                            SyncNPCNow(npc);
                        }
                    }
                    else if (crossState == 2)
                    {
                        crossAngle += spinSpeed * crossDir;

                        int fireStep = isOverdose ? 8 : 10;
                        if (crossTimer % fireStep == 0)
                        {
                            int laserDmg = isOverdose ? 22 : 17;
                            float laserSpeed = isOverdose ? 10.5f : 9.2f;

                            for (int i = 0; i < 4; i++)
                            {
                                float angle = crossAngle + MathHelper.PiOver2 * i;
                                Vector2 vel = angle.ToRotationVector2() * laserSpeed;
                                Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Center, vel, ProjectileID.EyeBeam, laserDmg, 0f, Main.myPlayer);
                            }
                        }

                        if (crossTimer >= crossDuration)
                        {
                            crossState = 0;
                            crossTimer = 0;
                            SyncNPCNow(npc);
                        }
                    }
                }

                if (!Main.dedServ && crossState > 0)
                {
                    if (crossState == 1 && crossTimer == 1)
                        SoundEngine.PlaySound(SoundID.Item15 with { Volume = 0.8f, Pitch = 0.1f }, npc.Center);

                    if (crossState == 2 && crossTimer % 10 == 0)
                        SoundEngine.PlaySound(SoundID.Item91 with { Volume = 0.45f, Pitch = 0.15f }, npc.Center);
                }
            }
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.active || !IsActiveTier())
                return;

            bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;

            // Разгон тела (прыжки и бег)
            if (npc.type == NPCID.Golem)
            {
                float moveBoost = isOverdose ? 0.55f : 0.35f;
                Vector2 step = new Vector2(npc.velocity.X * moveBoost, npc.velocity.Y < 0f ? npc.velocity.Y * (moveBoost * 0.45f) : 0f);
                if (!npc.noTileCollide)
                    step = Collision.TileCollision(npc.position, step, npc.width, npc.height);
                npc.position += step;

                // Быстрее готовится к следующему прыжку на земле
                if (npc.velocity.Y == 0f && npc.ai[0] > 0f && Main.GameUpdateCount % (isOverdose ? 2 : 3) == 0)
                    npc.ai[0] += 1f;

                return;
            }

            if (npc.type == NPCID.GolemFistLeft || npc.type == NPCID.GolemFistRight)
            {
                NPC body = FindGolemBody();
                if (body == null)
                    return;

                GolemOverpressureNPC bodyGlobal = body.GetGlobalNPC<GolemOverpressureNPC>();
                if (bodyGlobal.clapState == 0)
                {
                    // Обычные удары кулаков тоже быстрее
                    float fistBoost = isOverdose ? 0.45f : 0.25f;
                    npc.position += npc.velocity * fistBoost;
                    return;
                }

                float side = npc.type == NPCID.GolemFistLeft ? -1f : 1f;
                int windupTicks = isOverdose ? 28 : 34;
                int telegraphTicks = isOverdose ? 16 : 22;
                int slamTicks = 10;

                Vector2 spreadPos = bodyGlobal.clapTargetPos + new Vector2(side * 265f, -12f);
                Vector2 pullbackPos = bodyGlobal.clapTargetPos + new Vector2(side * 305f, -24f);
                Vector2 impactPos = bodyGlobal.clapTargetPos + new Vector2(side * 20f, 0f);

                if (bodyGlobal.clapState == 1)
                {
                    float prog = MathHelper.Clamp(bodyGlobal.clapTimer / (float)windupTicks, 0f, 1f);
                    float arcY = -(float)Math.Sin(prog * MathHelper.Pi) * 55f;
                    Vector2 desired = spreadPos + new Vector2(0f, arcY);
                    npc.Center = Vector2.Lerp(npc.Center, desired, 0.22f);
                }
                else if (bodyGlobal.clapState == 2)
                {
                    // Оттяжка назад перед ударом для ощущения веса
                    float prog = MathHelper.Clamp(bodyGlobal.clapTimer / (float)telegraphTicks, 0f, 1f);
                    Vector2 basePos = Vector2.Lerp(spreadPos, pullbackPos, MathHelper.SmoothStep(0f, 1f, prog));
                    npc.Center = basePos + Main.rand.NextVector2Circular(3f * prog, 3f * prog);
                }
                else if (bodyGlobal.clapState == 3)
                {
                    float prog = MathHelper.Clamp(bodyGlobal.clapTimer / (float)slamTicks, 0f, 1f);
                    float easeIn = prog * prog * prog;
                    npc.Center = Vector2.Lerp(pullbackPos, impactPos, easeIn);
                }
                else if (bodyGlobal.clapState == 4)
                {
                    // Короткий хитстоп на 3 тика, потом плавный отскок
                    if (bodyGlobal.clapTimer <= 3)
                    {
                        npc.Center = impactPos + Main.rand.NextVector2Circular(2.5f, 2.5f);
                    }
                    else
                    {
                        float prog = MathHelper.Clamp((bodyGlobal.clapTimer - 3) / 15f, 0f, 1f);
                        float easeOut = 1f - (1f - prog) * (1f - prog);
                        Vector2 recoilPos = bodyGlobal.clapTargetPos + new Vector2(side * 95f, 12f);
                        npc.Center = Vector2.Lerp(impactPos, recoilPos, easeOut);
                    }
                }

                npc.velocity = Vector2.Zero;
                npc.netOffset = Vector2.Zero;
                npc.ai[0] = 0f;
                npc.rotation = (bodyGlobal.clapTargetPos - npc.Center).ToRotation() + (side < 0f ? 0f : MathHelper.Pi);
                return;
            }

            if (npc.type == NPCID.GolemHeadFree)
            {
                if (crossState > 0)
                {
                    npc.velocity *= 0.86f;
                    Player target = Main.player[npc.target];
                    if (target.active && !target.dead)
                    {
                        Vector2 desired = target.Center + new Vector2(0f, -190f);
                        if (Vector2.Distance(npc.Center, desired) > 250f)
                            npc.velocity += (desired - npc.Center).SafeNormalize(Vector2.Zero) * (isOverdose ? 0.65f : 0.45f);
                    }
                }
                else
                {
                    npc.position += npc.velocity * (isOverdose ? 0.55f : 0.35f);
                }
            }
        }

        private static void DrawSolarFlare(SpriteBatch spriteBatch, Vector2 screenCenter, float scale, float alpha, float rot)
        {
            Asset<Texture2D> flareAsset = TextureAssets.Extra[ExtrasID.SharpTears];
            if (!flareAsset.IsLoaded)
                Main.Assets.Request<Texture2D>(flareAsset.Name, AssetRequestMode.ImmediateLoad);

            Texture2D tex = flareAsset.Value;
            Vector2 origin = tex.Size() * 0.5f;
            Color outer = new Color(255, 190, 70, 0) * (0.9f * alpha);
            Color core = new Color(255, 250, 210, 0) * (0.85f * alpha);

            spriteBatch.Draw(tex, screenCenter, null, outer, rot, origin, new Vector2(0.55f, 1.85f) * scale, SpriteEffects.None, 0f);
            spriteBatch.Draw(tex, screenCenter, null, outer, rot + MathHelper.PiOver2, origin, new Vector2(0.55f, 1.85f) * scale, SpriteEffects.None, 0f);
            spriteBatch.Draw(tex, screenCenter, null, core, -rot * 0.6f + MathHelper.PiOver4, origin, new Vector2(0.45f, 1.05f) * scale, SpriteEffects.None, 0f);
            spriteBatch.Draw(tex, screenCenter, null, core, -rot * 0.6f + MathHelper.PiOver4 + MathHelper.PiOver2, origin, new Vector2(0.45f, 1.05f) * scale, SpriteEffects.None, 0f);
        }

        public override void PostDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (!npc.active || !IsActiveTier())
                return;

            Texture2D pixel = TextureAssets.MagicPixel.Value;

            // Блик в точке удара хлопка
            if (npc.type == NPCID.Golem && clapFlareTimer > 0)
            {
                float prog = clapFlareTimer / 18f;
                float scale = MathHelper.Lerp(1.65f, 0.7f, 1f - prog);
                DrawSolarFlare(spriteBatch, clapTargetPos - screenPos, scale, prog, Main.GlobalTimeWrappedHourly * 3.5f);
            }

            // Связка тела и головы + блики на концах луча
            if (npc.type == NPCID.Golem && tetherState > 0)
            {
                NPC freeHead = FindNPCByType(NPCID.GolemHeadFree);
                if (freeHead != null)
                {
                    Vector2 start = npc.Center - screenPos;
                    Vector2 end = freeHead.Center - screenPos;
                    Vector2 diff = end - start;
                    float length = diff.Length();
                    float rot = diff.ToRotation();

                    if (tetherState == 1)
                    {
                        float pulse = 0.35f + 0.35f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 18f);
                        Color warnColor = new Color(255, 220, 80, 0) * pulse;
                        spriteBatch.Draw(pixel, start, new Rectangle(0, 0, 1, 1), warnColor, rot, new Vector2(0f, 0.5f), new Vector2(length, 3.5f), SpriteEffects.None, 0f);
                        DrawSolarFlare(spriteBatch, start, 0.65f, pulse, Main.GlobalTimeWrappedHourly * 2f);
                        DrawSolarFlare(spriteBatch, end, 0.65f, pulse, -Main.GlobalTimeWrappedHourly * 2f);
                    }
                    else if (tetherState == 2)
                    {
                        float flicker = 1f + 0.2f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 30f);
                        Color outer = new Color(255, 130, 25, 0) * 0.8f;
                        Color inner = new Color(255, 245, 195, 0) * 0.95f;
                        spriteBatch.Draw(pixel, start, new Rectangle(0, 0, 1, 1), outer, rot, new Vector2(0f, 0.5f), new Vector2(length, 18f * flicker), SpriteEffects.None, 0f);
                        spriteBatch.Draw(pixel, start, new Rectangle(0, 0, 1, 1), inner, rot, new Vector2(0f, 0.5f), new Vector2(length, 7f * flicker), SpriteEffects.None, 0f);
                        DrawSolarFlare(spriteBatch, start, 0.95f * flicker, 0.9f, Main.GlobalTimeWrappedHourly * 4f);
                        DrawSolarFlare(spriteBatch, end, 0.95f * flicker, 0.9f, -Main.GlobalTimeWrappedHourly * 4f);
                    }
                }
            }

            if (npc.type == NPCID.GolemHeadFree && crossState == 1)
            {
                float alpha = MathHelper.Clamp(crossTimer / 15f, 0f, 1f) * (0.5f + 0.3f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 22f));
                Color rayColor = new Color(255, 215, 90, 0) * alpha;
                Vector2 originPos = npc.Center - screenPos;

                for (int i = 0; i < 4; i++)
                {
                    float angle = crossAngle + MathHelper.PiOver2 * i;
                    spriteBatch.Draw(pixel, originPos, new Rectangle(0, 0, 1, 1), rayColor, angle, new Vector2(0f, 0.5f), new Vector2(460f, 3.5f), SpriteEffects.None, 0f);
                }
                DrawSolarFlare(spriteBatch, originPos, 0.85f, alpha, crossAngle);
            }
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (npc.type == NPCID.Golem)
            {
                binaryWriter.Write(clapState);
                binaryWriter.Write((short)clapTimer);
                binaryWriter.Write(clapTargetPos.X);
                binaryWriter.Write(clapTargetPos.Y);
                binaryWriter.Write(tetherState);
                binaryWriter.Write((short)tetherTimer);
            }
            else if (npc.type == NPCID.GolemHeadFree)
            {
                binaryWriter.Write(crossState);
                binaryWriter.Write((short)crossTimer);
                binaryWriter.Write(crossAngle);
                binaryWriter.Write(crossDir);
            }
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            if (npc.type == NPCID.Golem)
            {
                clapState = binaryReader.ReadByte();
                clapTimer = binaryReader.ReadInt16();
                clapTargetPos = new Vector2(binaryReader.ReadSingle(), binaryReader.ReadSingle());
                tetherState = binaryReader.ReadByte();
                tetherTimer = binaryReader.ReadInt16();
            }
            else if (npc.type == NPCID.GolemHeadFree)
            {
                crossState = binaryReader.ReadByte();
                crossTimer = binaryReader.ReadInt16();
                crossAngle = binaryReader.ReadSingle();
                crossDir = binaryReader.ReadSByte();
            }
        }
    }
}
