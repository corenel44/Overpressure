using System;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Overpressure.Comon;
using Microsoft.Xna.Framework;

namespace Overpressure.Comon
{
    public class OverpressureNPC : GlobalNPC
    {
        public override void ApplyDifficultyAndPlayerScaling(NPC npc, int numPlayers, float balance, float bossAdjustment)
        {
            if (!npc.boss)
                return;
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            float BoostFactor = OverpressureWorldSystem.CurrentTier switch
            {
                DifficultyTier.Dose => 0.5f,
                DifficultyTier.Spike => 0.75f,
                DifficultyTier.Overdose => 1f,
                _ => 0f
            };
            float multiplier = BoostFactor * 1.3f + 1f;
            npc.lifeMax = Math.Max(1, (int)(npc.lifeMax * multiplier));
        }
        public override void EditSpawnRate(Player player, ref int spawnRate, ref int maxSpawns)
        {
            var config = ModContent.GetInstance<OverpressureWorldSystem>();
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose)
            {
                spawnRate = 20;
                maxSpawns = Math.Max(maxSpawns, 50);
            }
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike)
            {
                spawnRate = 25;
                maxSpawns = Math.Max(maxSpawns, 30);
            }
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Dose)
            {
                spawnRate = 25;
                maxSpawns = Math.Max(maxSpawns, 20);
            }
            
            if (!OverpressurePlayer.IsBossAlive())
                return;
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose)
            {
                spawnRate = 20;
                maxSpawns = Math.Max(maxSpawns, 100);
            }
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Spike)
            {
                spawnRate = 20;
                maxSpawns = Math.Max(maxSpawns, 40);
            }
        }
        public override void AI(NPC npc)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
                return;
            if (npc.type != NPCID.Nurse || !npc.active)
                return;
            
            bool bossAlive = false;
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                if (Main.npc[i].active && Main.npc[i].boss)
                {
                    bossAlive = true;
                    break;
                }
            }
            if (bossAlive)
            {
                npc.SimpleStrikeNPC(npc.lifeMax * 10, 0, noPlayerInteraction: true);
            }
        }

        // Скорость бобов
        public override void PostAI(NPC npc)
        {
            if (!npc.active || npc.friendly || npc.boss || npc.lifeMax <= 5)
                return;
            float extra = OverpressureWorldSystem.CurrentTier switch
            {
              DifficultyTier.Spike => 0.50f,
              DifficultyTier.Overdose => 1f,
              _ => 0f  
            };
            if (npc.realLife != -1 || extra <= 0f)
                return;

            Vector2 step = npc.velocity * extra;
            if (step.Y > 0f && !npc.noGravity)
                step.Y = 0f;

            if (!npc.noTileCollide)
                step = Collision.TileCollision(npc.position, step, npc.width, npc.height);

            npc.position += step;
            if (OverpressureWorldSystem.CurrentTier == DifficultyTier.Overdose
                && npc.whoAmI % 75 == (int)(Main.GameUpdateCount % 75))
            {
                Player target = Main.player[Player.FindClosest(npc.position, npc.width, npc.height)];
                if (target.active && !target.dead && Vector2.Distance(npc.Center, target.Center) < 950f)
                {
                    Vector2 predicted = target.Center + target.velocity * 10f;
                    Vector2 dir = (predicted - npc.Center).SafeNormalize(Vector2.Zero);

                    if (npc.noGravity)
                    {
                        npc.velocity = Vector2.Lerp(npc.velocity, dir * 6.5f, 0.35f);
                    }
                    else
                    {
                        npc.velocity.X = MathHelper.Clamp(npc.velocity.X + dir.X * 2.8f, -5.5f, 5.5f);
                        if (npc.collideY && npc.collideX)
                            npc.velocity.Y = -4.8f;
                    }

                    npc.netUpdate = true;
                }
            }
        }
    }
}