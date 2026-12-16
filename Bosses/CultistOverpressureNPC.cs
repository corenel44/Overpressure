using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure.Comon
{
    public class CultistOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        private bool cultistClonesSpawned = false;
        private int cultistCastBoostCounter = 0;

        private int[] limboOrder = null;
        private int[] limboPrevOrder = null;
        private Vector2 limboCenter = Vector2.Zero;
        private int limboTimer = 0;
        private int limboLastStep = -1;
        private int limboExpectedClones = 0;
        private bool limboEndSoundPlayed = false;
        private bool limboPunishSpawned = false;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.CultistBoss || entity.type == NPCID.CultistBossClone;
        }

        private static bool IsActiveTier()
        {
            return OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike
                || OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
        }

        private static (int introFade, int introSplit, int telegraph, int totalSwaps, int moveTicks, int pauseTicks, int choiceWindow, int outro) GetLimboTimings(bool isOverdose)
        {
            return (
                introFade: 14,
                introSplit: 16,
                telegraph: isOverdose ? 65 : 80,
                totalSwaps: isOverdose ? 6 : 4,
                moveTicks: isOverdose ? 28 : 36,
                pauseTicks: isOverdose ? 6 : 8,
                choiceWindow: 200,
                outro: 26
            );
        }

        public override void AI(NPC npc)
        {
            if (!npc.active || !IsActiveTier())
                return;

            bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;

            if (npc.type == NPCID.CultistBoss && npc.ai[0] == 0f && npc.ai[1] > 4f)
            {
                cultistCastBoostCounter++;
                int boostStep = isOverdose ? 2 : 3;
                if (cultistCastBoostCounter >= boostStep)
                {
                    cultistCastBoostCounter = 0;
                    npc.ai[1] += 1f;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                if (npc.type == NPCID.CultistBoss && npc.ai[0] == 5f && cultistClonesSpawned)
                {
                    if (npc.ai[1] > 120f)
                        npc.ai[1] = 120f;

                    for (int p = 0; p < Main.maxProjectiles; p++)
                    {
                        Projectile proj = Main.projectile[p];
                        if (proj.active && proj.type == ProjectileID.CultistRitual)
                        {
                            if (limboCenter != Vector2.Zero)
                                proj.Center = limboCenter;
                            if (proj.ai[0] > 120f)
                                proj.ai[0] = 120f;
                            if (proj.timeLeft < 180)
                                proj.timeLeft = 180;
                        }
                    }
                }
                return;
            }

            if (npc.type == NPCID.CultistBoss)
            {
                if (npc.ai[0] == 5f)
                {
                    NPC templateClone = null;
                    int currentClones = 0;
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBossClone)
                        {
                            if (templateClone == null)
                                templateClone = Main.npc[i];
                            currentClones++;
                        }
                    }

                    bool ritualActive = false;
                    for (int p = 0; p < Main.maxProjectiles; p++)
                    {
                        if (Main.projectile[p].active && Main.projectile[p].type == ProjectileID.CultistRitual)
                        {
                            ritualActive = true;
                            break;
                        }
                    }

                    if (!cultistClonesSpawned && templateClone != null && ritualActive)
                    {
                        cultistClonesSpawned = true;
                        limboTimer = 0;
                        limboLastStep = -1;
                        limboEndSoundPlayed = false;
                        limboPunishSpawned = false;

                        Player target = Main.player[npc.target];
                        limboCenter = (target.active && !target.dead)
                            ? target.Center + new Vector2(0f, -180f)
                            : npc.Center;

                        int desiredClones = isOverdose ? 5 : 4;
                        if (currentClones > desiredClones)
                        {
                            for (int i = 0; i < Main.maxNPCs && currentClones > desiredClones; i++)
                            {
                                if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBossClone)
                                {
                                    Main.npc[i].active = false;
                                    if (Main.netMode == NetmodeID.Server)
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                                    currentClones--;
                                }
                            }
                        }
                        int toSpawn = desiredClones - currentClones;
                        int spawned = 0;

                        for (int i = 0; i < toSpawn; i++)
                        {
                            int cloneIndex = NPC.NewNPC(
                                npc.GetSource_FromAI(),
                                (int)limboCenter.X,
                                (int)limboCenter.Y,
                                NPCID.CultistBossClone,
                                npc.whoAmI
                            );

                            if (cloneIndex >= 0 && cloneIndex < Main.maxNPCs)
                            {
                                Main.npc[cloneIndex].ai[0] = templateClone.ai[0];
                                Main.npc[cloneIndex].ai[1] = templateClone.ai[1];
                                Main.npc[cloneIndex].ai[2] = templateClone.ai[2];
                                Main.npc[cloneIndex].ai[3] = templateClone.ai[3];
                                Main.npc[cloneIndex].target = npc.target;
                                Main.npc[cloneIndex].alpha = 0;
                                Main.npc[cloneIndex].netUpdate = true;

                                if (Main.netMode == NetmodeID.Server)
                                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, cloneIndex);

                                spawned++;
                            }
                        }

                        limboExpectedClones = currentClones + spawned;

                        List<int> participants = new List<int>();
                        for (int i = 0; i < Main.maxNPCs; i++)
                        {
                            NPC other = Main.npc[i];
                            if (other.active && (other.type == NPCID.CultistBoss || other.type == NPCID.CultistBossClone))
                                participants.Add(i);
                        }

                        limboOrder = participants.ToArray();
                        for (int i = limboOrder.Length - 1; i > 0; i--)
                        {
                            int j = Main.rand.Next(i + 1);
                            (limboOrder[i], limboOrder[j]) = (limboOrder[j], limboOrder[i]);
                        }
                        limboPrevOrder = (int[])limboOrder.Clone();

                        if (Main.netMode == NetmodeID.Server)
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                        else
                            npc.netUpdate = true;
                    }

                    if (cultistClonesSpawned)
                    {
                        if (limboOrder != null)
                        {
                            for (int i = 0; i < Main.maxNPCs; i++)
                            {
                                if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBossClone && Array.IndexOf(limboOrder, i) == -1)
                                {
                                    Main.npc[i].active = false;
                                    if (Main.netMode == NetmodeID.Server)
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                                    currentClones--;
                                }
                            }
                        }
                        limboTimer++;

                        var cfg = GetLimboTimings(isOverdose);
                        int introTotal = cfg.introFade + cfg.introSplit;
                        int stepDuration = cfg.moveTicks + cfg.pauseTicks;
                        int choiceEnd = introTotal + cfg.telegraph + cfg.totalSwaps * stepDuration + cfg.choiceWindow;
                        int totalEnd = choiceEnd + cfg.outro;

                        bool cloneKilled = currentClones < limboExpectedClones;

                        if (!cloneKilled && limboTimer < totalEnd)
                        {
                            if (npc.ai[1] > 120f)
                                npc.ai[1] = 120f;

                            for (int p = 0; p < Main.maxProjectiles; p++)
                            {
                                Projectile proj = Main.projectile[p];
                                if (proj.active && proj.type == ProjectileID.CultistRitual)
                                {
                                    if (limboCenter != Vector2.Zero)
                                        proj.Center = limboCenter;
                                    if (proj.ai[0] > 120f)
                                        proj.ai[0] = 120f;
                                    if (proj.timeLeft < 180)
                                        proj.timeLeft = 180;
                                }
                            }

                            if (Main.netMode == NetmodeID.Server && limboTimer % 15 == 0)
                                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);

                            if (limboTimer >= choiceEnd)
                            {
                                if (!limboPunishSpawned)
                                {
                                    limboPunishSpawned = true;
                                    Vector2 spawnPos = limboCenter != Vector2.Zero ? limboCenter : npc.Center;
                                    int punishType = NPC.AnyNPCs(NPCID.CultistDragonHead)
                                        ? NPCID.AncientCultistSquidhead
                                        : NPCID.CultistDragonHead;

                                    int punishIdx = NPC.NewNPC(
                                        npc.GetSource_FromAI(),
                                        (int)spawnPos.X,
                                        (int)spawnPos.Y,
                                        punishType,
                                        npc.whoAmI
                                    );
                                    if (punishIdx >= 0 && punishIdx < Main.maxNPCs)
                                        Main.npc[punishIdx].netUpdate = true;

                                    if (!Main.dedServ)
                                    {
                                        SoundEngine.PlaySound(SoundID.Item103 with { Volume = 0.8f, Pitch = -0.15f }, spawnPos);
                                        for (int d = 0; d < 24; d++)
                                        {
                                            Vector2 vel = Main.rand.NextVector2Circular(5f, 5f);
                                            Dust dust = Dust.NewDustPerfect(spawnPos, DustID.DungeonSpirit, vel, 100, default, 1.5f);
                                            dust.noGravity = true;
                                        }
                                    }
                                }

                                for (int i = 0; i < Main.maxNPCs; i++)
                                {
                                    if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBossClone)
                                        Main.npc[i].dontTakeDamage = true;
                                }
                            }
                        }
                        else if (!cloneKilled)
                        {
                            cultistClonesSpawned = false;
                            limboOrder = null;
                            limboPrevOrder = null;
                            limboCenter = Vector2.Zero;
                            limboTimer = 0;
                            limboLastStep = -1;
                            limboExpectedClones = 0;
                            limboEndSoundPlayed = false;
                            limboPunishSpawned = false;

                            npc.ai[0] = 0f;
                            npc.ai[1] = 0f;
                            npc.netUpdate = true;
                            if (Main.netMode == NetmodeID.Server)
                                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);

                            for (int i = 0; i < Main.maxNPCs; i++)
                            {
                                if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBossClone)
                                {
                                    Main.npc[i].active = false;
                                    if (Main.netMode == NetmodeID.Server)
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, i);
                                }
                            }

                            for (int p = 0; p < Main.maxProjectiles; p++)
                            {
                                if (Main.projectile[p].active && Main.projectile[p].type == ProjectileID.CultistRitual)
                                    Main.projectile[p].Kill();
                            }
                        }
                        else
                        {
                            cultistClonesSpawned = false;
                            limboOrder = null;
                            limboPrevOrder = null;
                            limboCenter = Vector2.Zero;
                            limboTimer = 0;
                            limboLastStep = -1;
                            limboExpectedClones = 0;
                            limboEndSoundPlayed = false;
                            limboPunishSpawned = false;

                            if (Main.netMode == NetmodeID.Server)
                                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                            else
                                npc.netUpdate = true;
                        }
                    }
                }
                else
                {
                    if (cultistClonesSpawned)
                    {
                        cultistClonesSpawned = false;
                        limboOrder = null;
                        limboPrevOrder = null;
                        limboCenter = Vector2.Zero;
                        limboTimer = 0;
                        limboLastStep = -1;
                        limboExpectedClones = 0;
                        limboEndSoundPlayed = false;
                        limboPunishSpawned = false;

                        if (Main.netMode == NetmodeID.Server)
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                        else
                            npc.netUpdate = true;
                    }

                    Player target = Main.player[npc.target];
                    if (npc.ai[0] != 1f && target.active && !target.dead && Vector2.Distance(npc.Center, target.Center) > 950f)
                    {
                        Vector2 offset = (npc.Center - target.Center).SafeNormalize(-Vector2.UnitY) * 480f;
                        npc.Center = target.Center + offset;
                        npc.netUpdate = true;
                        if (Main.netMode == NetmodeID.Server)
                            NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                    }
                }
            }
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.active || !IsActiveTier())
                return;

            NPC boss = npc.type == NPCID.CultistBoss ? npc : null;
            if (boss == null)
            {
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBoss)
                    {
                        boss = Main.npc[i];
                        break;
                    }
                }
            }

            if (boss != null && boss.ai[0] == 5f)
            {
                CultistOverpressureNPC bossGlobal = boss.GetGlobalNPC<CultistOverpressureNPC>();

                bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
                var cfg = GetLimboTimings(isOverdose);
                int introTotal = cfg.introFade + cfg.introSplit;
                int stepDuration = cfg.moveTicks + cfg.pauseTicks;
                int telegraphEnd = introTotal + cfg.telegraph;
                int shuffleEnd = telegraphEnd + cfg.totalSwaps * stepDuration;
                int choiceEnd = shuffleEnd + cfg.choiceWindow;
                int maxDuration = choiceEnd + cfg.outro;

                if (bossGlobal.cultistClonesSpawned && bossGlobal.limboTimer < maxDuration)
                {
                    if (npc.whoAmI == boss.whoAmI && Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        int nextSwapTick = telegraphEnd + (bossGlobal.limboLastStep + 1) * stepDuration;
                        if (!(bossGlobal.limboLastStep < cfg.totalSwaps - 1 && bossGlobal.limboTimer >= nextSwapTick - 1))
                            bossGlobal.limboTimer++;
                    }

                    if (bossGlobal.limboCenter != Vector2.Zero
                        && bossGlobal.limboOrder != null && bossGlobal.limboPrevOrder != null
                        && bossGlobal.limboOrder.Length > 0 && bossGlobal.limboOrder.Length == bossGlobal.limboPrevOrder.Length)
                    {
                        Vector2 center = bossGlobal.limboCenter;
                        int count = bossGlobal.limboOrder.Length;
                        int cols = count <= 4 ? 2 : 3;

                        Vector2 GetGridPos(int slotIndex)
                        {
                            int row = slotIndex / cols;
                            int col = slotIndex % cols;
                            float spacingX = 145f;
                            float spacingY = 130f;
                            float offsetX = (col - (cols - 1) * 0.5f) * spacingX;
                            float offsetY = (row - 0.5f) * spacingY;
                            return center + new Vector2(offsetX, offsetY);
                        }

                        int t = bossGlobal.limboTimer;

                        if (npc.whoAmI == boss.whoAmI)
                        {
                            if (t == cfg.introFade && !Main.dedServ)
                                SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.55f, Pitch = 0.35f }, center);

                            if (t == introTotal && !Main.dedServ)
                                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.75f, Pitch = 0.15f }, center);

                            if (t >= introTotal && t < telegraphEnd)
                                Lighting.AddLight(npc.Center, 1.1f, 0.9f, 0.35f);

                            if (Main.netMode != NetmodeID.MultiplayerClient && t >= telegraphEnd && t < shuffleEnd)
                            {
                                int shuffleTime = t - telegraphEnd;
                                int currentStep = shuffleTime / stepDuration;

                                if (currentStep < cfg.totalSwaps && currentStep != bossGlobal.limboLastStep)
                                {
                                    bossGlobal.limboLastStep = currentStep;
                                    bossGlobal.limboPrevOrder = (int[])bossGlobal.limboOrder.Clone();

                                    if (!Main.dedServ)
                                        SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.65f, Pitch = -0.15f + currentStep * 0.08f }, center);

                                    List<int> available = new List<int>();
                                    for (int i = 0; i < count; i++) available.Add(i);

                                    while (available.Count >= 2)
                                    {
                                        int idxA = Main.rand.Next(available.Count);
                                        int slotA = available[idxA];
                                        available.RemoveAt(idxA);

                                        int idxB = Main.rand.Next(available.Count);
                                        int slotB = available[idxB];
                                        available.RemoveAt(idxB);

                                        (bossGlobal.limboOrder[slotA], bossGlobal.limboOrder[slotB]) =
                                            (bossGlobal.limboOrder[slotB], bossGlobal.limboOrder[slotA]);
                                    }

                                    if (Main.netMode == NetmodeID.Server)
                                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, boss.whoAmI);
                                    else
                                        boss.netUpdate = true;
                                }
                            }
                            else if (t >= shuffleEnd && !bossGlobal.limboEndSoundPlayed)
                            {
                                bossGlobal.limboEndSoundPlayed = true;
                                if (!Main.dedServ)
                                    SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.85f, Pitch = 0.1f }, center);
                            }
                        }

                        int newSlot = Array.IndexOf(bossGlobal.limboOrder, npc.whoAmI);
                        int oldSlot = Array.IndexOf(bossGlobal.limboPrevOrder, npc.whoAmI);

                        if (newSlot != -1 && oldSlot != -1)
                        {
                            int row = newSlot / cols;
                            int centerSlot = cols == 3 ? (row * cols + 1) : (row * cols);

                            float floatPhase = Main.GameUpdateCount * 0.06f + newSlot * 1.25f;
                            Vector2 floatOffset = new Vector2(
                                (float)Math.Cos(floatPhase * 0.7f) * 4f,
                                (float)Math.Sin(floatPhase) * 9f
                            );

                            Vector2 targetPos;
                            if (t < cfg.introFade)
                            {
                                targetPos = GetGridPos(centerSlot);
                            }
                            else if (t < introTotal)
                            {
                                float splitProg = MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((t - cfg.introFade) / (float)cfg.introSplit, 0f, 1f));
                                targetPos = Vector2.Lerp(GetGridPos(centerSlot), GetGridPos(newSlot), splitProg);
                            }
                            else if (t < telegraphEnd)
                            {
                                float fadeIn = MathHelper.Clamp((t - introTotal) / 10f, 0f, 1f);
                                float fadeOut = MathHelper.Clamp((telegraphEnd - t) / 12f, 0f, 1f);
                                targetPos = GetGridPos(newSlot) + floatOffset * (fadeIn * fadeOut);
                            }
                            else if (t < shuffleEnd)
                            {
                                int shuffleTime = t - telegraphEnd;
                                int tickInStep = shuffleTime % stepDuration;
                                float moveProgress = MathHelper.Clamp(tickInStep / (float)cfg.moveTicks, 0f, 1f);
                                float smooth = MathHelper.SmoothStep(0f, 1f, moveProgress);

                                Vector2 from = GetGridPos(oldSlot);
                                Vector2 to = GetGridPos(newSlot);
                                Vector2 linear = Vector2.Lerp(from, to, smooth);

                                Vector2 diff = to - from;
                                if (diff.LengthSquared() > 1f)
                                {
                                    Vector2 perp = new Vector2(-diff.Y, diff.X).SafeNormalize(Vector2.Zero);
                                    float arcHeight = (float)Math.Sin(moveProgress * MathHelper.Pi) * 55f;
                                    targetPos = linear + perp * arcHeight;
                                }
                                else
                                {
                                    targetPos = linear;
                                }
                            }
                            else if (t < choiceEnd)
                            {
                                float fadeIn = MathHelper.Clamp((t - shuffleEnd) / 15f, 0f, 1f);
                                targetPos = GetGridPos(newSlot) + floatOffset * fadeIn;
                            }
                            else
                            {
                                float outroProg = MathHelper.Clamp((t - choiceEnd) / (float)cfg.outro, 0f, 1f);
                                if (npc.type == NPCID.CultistBossClone)
                                {
                                    Vector2 outDir = (GetGridPos(newSlot) - center).SafeNormalize(Vector2.UnitY);
                                    targetPos = GetGridPos(newSlot) + floatOffset + outDir * (outroProg * 28f) + new Vector2(0f, -outroProg * 14f);
                                    if (!Main.dedServ && Main.rand.NextBool(3))
                                    {
                                        Dust d = Dust.NewDustDirect(npc.position, npc.width, npc.height, DustID.DungeonSpirit, 0f, -1f, 120, default, 1.1f);
                                        d.noGravity = true;
                                    }
                                }
                                else
                                {
                                    targetPos = GetGridPos(newSlot) + floatOffset * (1f - outroProg);
                                }
                            }

                            npc.Center = targetPos;
                            npc.velocity = Vector2.Zero;
                            npc.netOffset = Vector2.Zero;
                            npc.alpha = 0;
                        }
                    }
                }
            }
        }

        public override void OnKill(NPC npc)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            if (npc.type == NPCID.CultistBossClone && OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose)
            {
                Player target = Main.player[Player.FindClosest(npc.position, npc.width, npc.height)];
                if (target.active && !target.dead)
                {
                    Vector2 dir = (target.Center - npc.Center).SafeNormalize(Vector2.UnitY);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Vector2 vel = dir.RotatedBy(MathHelper.ToRadians(12f * i)) * 12.5f;
                        Projectile.NewProjectile(npc.GetSource_Death(), npc.Center, vel, ProjectileID.CultistBossFireBall, 42, 1f, Main.myPlayer);
                    }
                }
            }
        }

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (!npc.active || !IsActiveTier())
                return true;

            NPC boss = npc.type == NPCID.CultistBoss ? npc : null;
            if (boss == null)
            {
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    if (Main.npc[i].active && Main.npc[i].type == NPCID.CultistBoss)
                    {
                        boss = Main.npc[i];
                        break;
                    }
                }
            }

            if (boss != null && boss.ai[0] == 5f)
            {
                CultistOverpressureNPC bossGlobal = boss.GetGlobalNPC<CultistOverpressureNPC>();
                if (!bossGlobal.cultistClonesSpawned)
                    return true;

                if (bossGlobal.limboOrder == null)
                    return false;

                int slot = Array.IndexOf(bossGlobal.limboOrder, npc.whoAmI);
                if (slot == -1)
                    return true;

                bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
                var cfg = GetLimboTimings(isOverdose);
                int introTotal = cfg.introFade + cfg.introSplit;
                int telegraphEnd = introTotal + cfg.telegraph;
                int stepDuration = cfg.moveTicks + cfg.pauseTicks;
                int choiceEnd = telegraphEnd + cfg.totalSwaps * stepDuration + cfg.choiceWindow;
                int t = bossGlobal.limboTimer;

                int count = bossGlobal.limboOrder.Length;
                int cols = count <= 4 ? 2 : 3;
                int row = slot / cols;
                int centerSlot = cols == 3 ? (row * cols + 1) : (row * cols);
                bool isCenter = slot == centerSlot;

                float opacity = 1f;
                if (t < cfg.introFade)
                {
                    if (!isCenter)
                        return false;
                    opacity = MathHelper.Clamp(t / (float)cfg.introFade, 0f, 1f);
                }
                else if (t < introTotal)
                {
                    if (!isCenter)
                        opacity = MathHelper.Clamp((t - cfg.introFade) / 8f, 0f, 1f);
                }
                else if (t >= choiceEnd && npc.type == NPCID.CultistBossClone)
                {
                    opacity = 1f - MathHelper.Clamp((t - choiceEnd) / (float)cfg.outro, 0f, 1f);
                }

                if (opacity <= 0.01f)
                    return false;

                Vector2 drawPos = npc.Center - screenPos + new Vector2(0f, npc.gfxOffY);

                if (t >= introTotal && t < telegraphEnd && npc.type == NPCID.CultistBoss)
                {
                    Asset<Texture2D> flareAsset = TextureAssets.Extra[ExtrasID.SharpTears];
                    if (!flareAsset.IsLoaded)
                        Main.Assets.Request<Texture2D>(flareAsset.Name, AssetRequestMode.ImmediateLoad);

                    Texture2D flareTex = flareAsset.Value;
                    Vector2 flareOrigin = flareTex.Size() * 0.5f;

                    float fadeIn = MathHelper.Clamp((t - introTotal) / 10f, 0f, 1f);
                    float fadeOut = MathHelper.Clamp((telegraphEnd - t) / 12f, 0f, 1f);
                    float alpha = fadeIn * fadeOut;
                    float pulse = 1f + (float)Math.Sin(Main.GlobalTimeWrappedHourly * 10f) * 0.14f;
                    float rot = Main.GlobalTimeWrappedHourly * 1.8f;

                    Color mainFlare = new Color(255, 220, 120, 0) * (0.9f * alpha);
                    Color coreFlare = new Color(255, 250, 215, 0) * (0.75f * alpha);

                    spriteBatch.Draw(flareTex, drawPos, null, mainFlare, rot, flareOrigin, new Vector2(0.55f, 1.55f) * pulse, SpriteEffects.None, 0f);
                    spriteBatch.Draw(flareTex, drawPos, null, mainFlare, rot + MathHelper.PiOver2, flareOrigin, new Vector2(0.55f, 1.55f) * pulse, SpriteEffects.None, 0f);
                    spriteBatch.Draw(flareTex, drawPos, null, coreFlare, -rot * 0.7f + MathHelper.PiOver4, flareOrigin, new Vector2(0.45f, 0.95f) * pulse, SpriteEffects.None, 0f);
                    spriteBatch.Draw(flareTex, drawPos, null, coreFlare, -rot * 0.7f + MathHelper.PiOver4 + MathHelper.PiOver2, flareOrigin, new Vector2(0.45f, 0.95f) * pulse, SpriteEffects.None, 0f);
                }

                bool disguised = t >= telegraphEnd && t < choiceEnd;
                int texType = disguised ? NPCID.CultistBossClone : npc.type;
                Texture2D tex = TextureAssets.Npc[texType].Value;

                int frameCount = Main.npcFrameCount[texType];
                int frameHeight = tex.Height / frameCount;
                int currentFrame = (npc.frame.Y / Math.Max(1, npc.frame.Height)) % frameCount;
                Rectangle sourceRect = new Rectangle(0, currentFrame * frameHeight, tex.Width, frameHeight);

                SpriteEffects effects = npc.spriteDirection == 1 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                Vector2 origin = sourceRect.Size() * 0.5f;
                Color finalColor = (disguised || npc.type == NPCID.CultistBossClone)
                    ? Color.White * opacity
                    : npc.GetAlpha(drawColor) * opacity;

                spriteBatch.Draw(tex, drawPos, sourceRect, finalColor, npc.rotation, origin, npc.scale, effects, 0f);
                return false;
            }

            return true;
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (npc.type != NPCID.CultistBoss)
                return;

            bitWriter.WriteBit(cultistClonesSpawned);
            if (!cultistClonesSpawned)
                return;

            binaryWriter.Write(limboTimer);
            binaryWriter.Write((sbyte)limboLastStep);
            binaryWriter.Write(limboCenter.X);
            binaryWriter.Write(limboCenter.Y);

            byte orderLen = (byte)(limboOrder?.Length ?? 0);
            binaryWriter.Write(orderLen);
            for (int i = 0; i < orderLen; i++)
                binaryWriter.Write((short)limboOrder[i]);

            byte prevLen = (byte)(limboPrevOrder?.Length ?? 0);
            binaryWriter.Write(prevLen);
            for (int i = 0; i < prevLen; i++)
                binaryWriter.Write((short)limboPrevOrder[i]);
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            if (npc.type != NPCID.CultistBoss)
                return;

            bool wasSpawned = cultistClonesSpawned;
            cultistClonesSpawned = bitReader.ReadBit();
            if (!cultistClonesSpawned)
            {
                limboOrder = null;
                limboPrevOrder = null;
                limboCenter = Vector2.Zero;
                limboTimer = 0;
                limboLastStep = -1;
                limboEndSoundPlayed = false;
                return;
            }

            int serverTimer = binaryReader.ReadInt32();
            int serverLastStep = binaryReader.ReadSByte();
            limboCenter = new Vector2(binaryReader.ReadSingle(), binaryReader.ReadSingle());

            byte orderLen = binaryReader.ReadByte();
            limboOrder = orderLen > 0 ? new int[orderLen] : null;
            for (int i = 0; i < orderLen; i++)
                limboOrder[i] = binaryReader.ReadInt16();

            byte prevLen = binaryReader.ReadByte();
            limboPrevOrder = prevLen > 0 ? new int[prevLen] : null;
            for (int i = 0; i < prevLen; i++)
                limboPrevOrder[i] = binaryReader.ReadInt16();

            if (!wasSpawned)
            {
                limboTimer = serverTimer;
                limboLastStep = serverLastStep;
                limboEndSoundPlayed = false;
            }
            else if (serverLastStep != limboLastStep)
            {
                limboLastStep = serverLastStep;
                limboTimer = serverTimer;
                if (serverLastStep >= 0 && !Main.dedServ)
                    SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.65f, Pitch = -0.15f + serverLastStep * 0.08f }, limboCenter);
            }
            else if (Math.Abs(limboTimer - serverTimer) > 3)
            {
                limboTimer = serverTimer;
            }
        }

        public override bool CanHitPlayer(NPC npc, Player target, ref int cooldownSlot)
        {
            if (npc.type == NPCID.CultistBoss && npc.ai[0] == 5f && cultistClonesSpawned)
                return false;

            return base.CanHitPlayer(npc, target, ref cooldownSlot);
        }
    }

    public class CultistRitualVisualsProjectile : GlobalProjectile
    {
        public override bool PreDraw(Projectile projectile, ref Color lightColor)
        {
            if (projectile.type == ProjectileID.CultistRitual
                && (OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike || OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose))
            {
                return false;
            }
            return true;
        }
    }
}
