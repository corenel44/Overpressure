using System;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure.Comon
{
    public class PlanteraOverpressureNPC : GlobalNPC
    {
        public override bool InstancePerEntity => true;
        private bool planteraTentaclesSpawned = false;
        private int planteraBurstTimer = 0;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.Plantera
                || entity.type == NPCID.PlanterasHook
                || entity.type == NPCID.PlanterasTentacle;
        }

        private static bool IsActiveTier()
        {
            return OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike
                || OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
        }

        public override void AI(NPC npc)
        {
            if (!npc.active || Main.netMode == NetmodeID.MultiplayerClient || npc.type != NPCID.Plantera || !IsActiveTier())
                return;

            bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;
            bool phase2 = npc.life < npc.lifeMax * 0.5f;

            if (!phase2)
            {
                planteraBurstTimer++;
                int burstInterval = isOverdose ? 150 : 210;

                if (planteraBurstTimer >= burstInterval)
                {
                    planteraBurstTimer = 0;
                    Player target = Main.player[npc.target];
                    if (target.active && !target.dead && Collision.CanHitLine(npc.position, npc.width, npc.height, target.position, target.width, target.height))
                    {
                        float projSpeed = isOverdose ? 13.5f : 11f;
                        Vector2 aimDir = (target.Center + target.velocity * 12f - npc.Center).SafeNormalize(Vector2.UnitY);
                        int projType = isOverdose ? ProjectileID.PoisonSeedPlantera : ProjectileID.SeedPlantera;
                        int damage = isOverdose ? 38 : 30;

                        for (int i = -1; i <= 1; i++)
                        {
                            Vector2 vel = aimDir.RotatedBy(MathHelper.ToRadians(14f * i)) * projSpeed;
                            Projectile.NewProjectile(npc.GetSource_FromAI(), npc.Center, vel, projType, damage, 1f, Main.myPlayer);
                        }
                    }
                }
            }
            else if (!planteraTentaclesSpawned)
            {
                planteraTentaclesSpawned = true;
                int extraTentacles = isOverdose ? 6 : 3;

                for (int i = 0; i < extraTentacles; i++)
                {
                    int tentacleIndex = NPC.NewNPC(
                        npc.GetSource_FromAI(),
                        (int)npc.Center.X,
                        (int)npc.Center.Y,
                        NPCID.PlanterasTentacle,
                        npc.whoAmI
                    );

                    if (tentacleIndex >= 0 && tentacleIndex < Main.maxNPCs)
                    {
                        Main.npc[tentacleIndex].ai[0] = npc.whoAmI;
                        Main.npc[tentacleIndex].target = npc.target;
                        Main.npc[tentacleIndex].netUpdate = true;
                    }
                }
            }
        }

        public override void PostAI(NPC npc)
        {
            if (!npc.active || !IsActiveTier())
                return;

            bool isOverdose = OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose;

            if (npc.type == NPCID.Plantera || npc.type == NPCID.PlanterasHook)
            {
                if (npc.type == NPCID.PlanterasHook)
                {
                    Vector2 hookTarget = new Vector2(npc.ai[0] * 16f + 8f, npc.ai[1] * 16f + 8f);
                    if (npc.velocity.LengthSquared() > 4f && Vector2.Distance(npc.Center, hookTarget) > 36f)
                    {
                        float hookBoost = isOverdose ? 0.55f : 0.3f;
                        npc.position += npc.velocity * hookBoost;
                    }
                }
                else
                {
                    bool phase2 = npc.life < npc.lifeMax * 0.5f;
                    float moveBoost = phase2
                        ? (isOverdose ? 0.45f : 0.25f)
                        : (isOverdose ? 0.3f : 0.15f);
                    npc.position += npc.velocity * moveBoost;
                }
                return;
            }

            if (npc.type == NPCID.PlanterasTentacle)
            {
                int bossIndex = -1;
                for (int i = 0; i < Main.maxNPCs; i++)
                {
                    if (Main.npc[i].active && Main.npc[i].type == NPCID.Plantera)
                    {
                        bossIndex = i;
                        break;
                    }
                }

                if (bossIndex != -1)
                {
                    NPC plantera = Main.npc[bossIndex];
                    int totalTentacles = 0;
                    int myOrder = 0;
                    for (int i = 0; i < Main.maxNPCs; i++)
                    {
                        if (Main.npc[i].active && Main.npc[i].type == NPCID.PlanterasTentacle)
                        {
                            if (i == npc.whoAmI)
                                myOrder = totalTentacles;
                            totalTentacles++;
                        }
                    }

                    if (totalTentacles > 0)
                    {
                        float spinSpeed = isOverdose ? 0.055f : 0.035f;
                        float baseAngle = (Main.GameUpdateCount * spinSpeed) + (MathHelper.TwoPi * myOrder / totalTentacles);

                        float pulse = (float)Math.Sin(Main.GameUpdateCount * 0.05f + myOrder) * (isOverdose ? 32f : 18f);
                        float radius = (isOverdose ? 145f : 120f) + pulse;

                        Vector2 targetPos = plantera.Center + baseAngle.ToRotationVector2() * radius;
                        Vector2 desiredVel = (targetPos - npc.Center) * 0.16f + plantera.velocity * 0.9f;
                        npc.velocity = Vector2.Lerp(npc.velocity, desiredVel, 0.22f);

                        npc.rotation = (npc.Center - plantera.Center).ToRotation() + MathHelper.Pi;
                    }
                }
            }
        }
    }
}
