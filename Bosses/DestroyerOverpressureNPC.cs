using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using System;

namespace Overpressure.Comon
{
    public class DestroyerOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        public bool destroyerScaled = false;
        public bool destroyerExtended = false;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.TheDestroyer
                || entity.type == NPCID.TheDestroyerBody
                || entity.type == NPCID.TheDestroyerTail;
        }

        public override void AI(NPC npc)
        {
            if (!npc.active)
                return;

            // Масштаб не синкается сам, поэтому крутим и на сервере, и на клиенте
            if (!destroyerScaled)
            {
                destroyerScaled = true;
                float scaleMult = OverpressureWorldSystem.CurrentTier switch
                {
                    DifficultyTier.Spike => 0.78f,
                    DifficultyTier.Overdose => 0.65f,
                    _ => 1f
                };

                if (scaleMult < 1f)
                {
                    Vector2 oldCenter = npc.Center;
                    npc.scale *= scaleMult;
                    npc.width = Math.Max(22, (int)(npc.width * scaleMult));
                    npc.height = Math.Max(22, (int)(npc.height * scaleMult));
                    npc.Center = oldCenter;
                }
            }

            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;

            if (!destroyerExtended && npc.type == NPCID.TheDestroyer && npc.ai[0] > 0f)
            {
                int extraSegments = OverpressureWorldSystem.CurrentTier switch
                {
                    DifficultyTier.Spike => 20,
                    DifficultyTier.Overdose => 35,
                    _ => 0
                };

                if (extraSegments > 0)
                {
                    destroyerExtended = true;
                    int firstBodyIndex = (int)npc.ai[0];

                    if (firstBodyIndex >= 0 && firstBodyIndex < Main.maxNPCs && Main.npc[firstBodyIndex].active)
                    {
                        int previousSegment = npc.whoAmI;
                        int firstInserted = -1;
                        List<int> spawnedSegments = new List<int>();

                        for (int i = 0; i < extraSegments; i++)
                        {
                            int freeSlots = 0;
                            for (int s = 0; s < Main.maxNPCs; s++)
                            {
                                if (!Main.npc[s].active)
                                    freeSlots++;
                            }
                            if (freeSlots <= 70)
                                break;

                            int newSeg = NPC.NewNPC(
                                npc.GetSource_FromAI(),
                                (int)npc.Center.X,
                                (int)npc.Center.Y,
                                NPCID.TheDestroyerBody,
                                npc.whoAmI
                            );

                            if (newSeg >= 0 && newSeg < Main.maxNPCs)
                            {
                                if (firstInserted == -1)
                                    firstInserted = newSeg;

                                NPC seg = Main.npc[newSeg];
                                seg.ai[1] = previousSegment;
                                seg.ai[2] = 0f;
                                seg.ai[3] = npc.whoAmI;
                                seg.realLife = npc.whoAmI;
                                seg.life = npc.life;
                                seg.lifeMax = npc.lifeMax;
                                seg.target = npc.target;

                                Main.npc[previousSegment].ai[0] = newSeg;
                                spawnedSegments.Add(newSeg);
                                previousSegment = newSeg;
                            }
                        }

                        if (firstInserted != -1)
                        {
                            Main.npc[previousSegment].ai[0] = firstBodyIndex;
                            Main.npc[firstBodyIndex].ai[1] = previousSegment;
                            npc.ai[0] = firstInserted;

                            if (Main.netMode == NetmodeID.Server)
                            {
                                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, npc.whoAmI);
                                foreach (int segIdx in spawnedSegments)
                                    NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, segIdx);
                                NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, firstBodyIndex);
                            }
                            else
                            {
                                npc.netUpdate = true;
                                Main.npc[firstBodyIndex].netUpdate = true;
                            }
                        }
                    }
                }
            }
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.active || npc.type != NPCID.TheDestroyer)
                return;

            float speedBonus = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Spike => 0.16f,
                DifficultyTier.Overdose => 0.28f,
                _ => 0f
            };

            if (speedBonus > 0f)
            {
                npc.position += npc.velocity * speedBonus;

                Player target = Main.player[npc.target];
                if (target.active && !target.dead)
                {
                    Vector2 toTarget = (target.Center - npc.Center).SafeNormalize(Vector2.Zero);
                    float turnStrength = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose ? 0.26f : 0.16f;
                    npc.velocity += toTarget * turnStrength;

                    float maxBaseSpeed = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose ? 12.5f : 11f;
                    if (npc.velocity.Length() > maxBaseSpeed)
                        npc.velocity = Vector2.Normalize(npc.velocity) * maxBaseSpeed;

                    if (npc.Center.Y > target.Center.Y + 600f && npc.velocity.Y > 0f)
                        npc.velocity.Y -= 0.65f;
                }

                if (Main.netMode == NetmodeID.Server && Main.GameUpdateCount % 15 == 0)
                    npc.netUpdate = true;
            }
        }
    }
}
