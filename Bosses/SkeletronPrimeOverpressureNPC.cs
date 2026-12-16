using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure.Comon
{
    public class SkeletronPrimeOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        private bool spawnedExtraPrimeLimbs = false;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.SkeletronPrime
                || entity.type == NPCID.PrimeCannon
                || entity.type == NPCID.PrimeSaw
                || entity.type == NPCID.PrimeVice
                || entity.type == NPCID.PrimeLaser;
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
                spawnedExtraPrimeLimbs = true;

                int[] limbTypes = new int[]
                {
                    NPCID.PrimeCannon,
                    NPCID.PrimeSaw,
                    NPCID.PrimeVice,
                    NPCID.PrimeLaser
                };

                for (int i = limbTypes.Length - 1; i > 0; i--)
                {
                    int j = Main.rand.Next(i + 1);
                    (limbTypes[i], limbTypes[j]) = (limbTypes[j], limbTypes[i]);
                }

                float firstSide = Main.rand.NextBool() ? -2f : 2f;

                for (int i = 0; i < extraLimbs; i++)
                {
                    float side = (i == 0) ? firstSide : -firstSide;
                    int limbIndex = NPC.NewNPC(
                        npc.GetSource_FromAI(),
                        (int)npc.Center.X,
                        (int)npc.Center.Y,
                        limbTypes[i],
                        npc.whoAmI
                    );

                    if (limbIndex >= 0 && limbIndex < Main.maxNPCs)
                    {
                        Main.npc[limbIndex].ai[0] = side;
                        Main.npc[limbIndex].ai[1] = npc.whoAmI;
                        Main.npc[limbIndex].target = npc.target;
                        Main.npc[limbIndex].netUpdate = true;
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

                            float radius = MathHelper.Lerp(175f, 230f, ramp);
                            Vector2 targetPos = head.Center + angle.ToRotationVector2() * radius;

                            float pull = MathHelper.Lerp(0.03f, 0.13f, ramp);
                            Vector2 desiredVel = (targetPos - npc.Center) * pull + head.velocity * 0.9f;
                            npc.velocity = Vector2.Lerp(npc.velocity, desiredVel, MathHelper.Lerp(0.08f, 0.22f, ramp));

                            float targetRot = angle - MathHelper.PiOver2;
                            npc.rotation = npc.rotation.AngleLerp(targetRot, 0.14f * ramp);
                        }
                    }
                }
            }
        }
    }
}
