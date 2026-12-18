using Microsoft.Xna.Framework;
using Overpressure.Projectiles;
using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure.NPCs
{
    public class BrainOfCthulhuOverpressure : GlobalNPC
    {
        public override bool InstancePerEntity => true;

        // Фаза 1: 0 = Ванилла, 1 = Фаланга (Стена), 2 = Кольцо (Карусель), 3 = Клин (V-Стрела)
        public int FormationMode;
        public int FormationTimer;
        public Vector2 AnchorPoint;
        public float FormationAngle;

        // Фаза 2 (живые призрачные криперы): 0 = Пауза, 1 = Вращающийся крест, 2 = Живые ворота
        public int Phase2Pattern;
        public int Phase2Timer;
        public Vector2 Phase2Anchor;
        public float Phase2Angle;

        private int PulseTimer;
        private int StunlockImmuneTimer;

        public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
        {
            return entity.type == NPCID.BrainofCthulhu || entity.type == NPCID.Creeper;
        }

        public override void SetDefaults(NPC entity)
        {
            if (entity.type == NPCID.Creeper)
            {
                entity.lifeMax = (int)(entity.lifeMax * 1.75f);
            }
        }

        public override void SendExtraAI(NPC npc, BitWriter bitWriter, BinaryWriter binaryWriter)
        {
            if (npc.type == NPCID.BrainofCthulhu)
            {
                binaryWriter.Write(FormationMode);
                binaryWriter.Write(FormationTimer);
                binaryWriter.WriteVector2(AnchorPoint);
                binaryWriter.Write(FormationAngle);

                binaryWriter.Write(Phase2Pattern);
                binaryWriter.Write(Phase2Timer);
                binaryWriter.WriteVector2(Phase2Anchor);
                binaryWriter.Write(Phase2Angle);
                binaryWriter.Write(StunlockImmuneTimer);
            }
        }

        public override void ReceiveExtraAI(NPC npc, BitReader bitReader, BinaryReader binaryReader)
        {
            if (npc.type == NPCID.BrainofCthulhu)
            {
                FormationMode = binaryReader.ReadInt32();
                FormationTimer = binaryReader.ReadInt32();
                AnchorPoint = binaryReader.ReadVector2();
                FormationAngle = binaryReader.ReadSingle();

                Phase2Pattern = binaryReader.ReadInt32();
                Phase2Timer = binaryReader.ReadInt32();
                Phase2Anchor = binaryReader.ReadVector2();
                Phase2Angle = binaryReader.ReadSingle();
                StunlockImmuneTimer = binaryReader.ReadInt32();
            }
        }

        public override bool PreAI(NPC npc)
        {
            if (npc.type == NPCID.Creeper)
                return HandleCreeperAI(npc);

            return true;
        }

        public override void PostAI(NPC npc)
        {
            if (npc.type != NPCID.BrainofCthulhu)
                return;

            Player target = Main.player[npc.target];
            if (!target.active || target.dead)
                return;

            bool isPhase2 = npc.ai[0] < 0f;

            if (!isPhase2)
                HandlePhase1Brain(npc, target);
            else
                HandlePhase2Brain(npc, target);
        }

        // ==================== ФАЗА 1 ====================
        private void HandlePhase1Brain(NPC brain, Player target)
        {
            FormationTimer++;

            if (FormationMode == 0)
            {
                if (FormationTimer >= 360 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    List<int> creepers = GetActiveCreepers();
                    if (creepers.Count >= 4)
                    {
                        // Выбираем случайно одну из 3 фигур: 1 = Фаланга, 2 = Кольцо, 3 = Клин
                        FormationMode = Main.rand.Next(1, 4);
                        FormationTimer = 0;
                        AnchorPoint = target.Center;
                        FormationAngle = (target.Center - brain.Center).ToRotation();

                        SpawnFormationThreads(brain, creepers, FormationMode == 2);
                        SoundEngine.PlaySound(SoundID.Roar with { Pitch = 0.35f, Volume = 0.7f }, brain.Center);
                        brain.netUpdate = true;
                    }
                    else
                    {
                        FormationTimer = 240;
                    }
                }
            }
            else
            {
                if (FormationMode == 1 && FormationTimer > 50)
                {
                    // Фаланга (Стена) летит на игрока
                    AnchorPoint += FormationAngle.ToRotationVector2() * 4.8f;
                }
                else if (FormationMode == 2)
                {
                    // Кольцо вращается и мягко тянется к игроку
                    FormationAngle += 0.028f;
                    AnchorPoint = Vector2.Lerp(AnchorPoint, target.Center, 0.02f);
                }
                else if (FormationMode == 3)
                {
                    // Клин (V-Стрела): 55 тиков наводится, потом делает резкий таранный рывок
                    if (FormationTimer < 55)
                    {
                        float targetAngle = (target.Center - brain.Center).ToRotation();
                        FormationAngle = FormationAngle.AngleLerp(targetAngle, 0.08f);
                        AnchorPoint = Vector2.Lerp(AnchorPoint, target.Center, 0.04f);
                    }
                    else
                    {
                        AnchorPoint += FormationAngle.ToRotationVector2() * 8.2f;
                    }
                }

                if (FormationTimer >= 240 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    FormationMode = 0;
                    FormationTimer = 0;
                    brain.netUpdate = true;
                }
            }
        }

        private void SpawnFormationThreads(NPC brain, List<int> creepers, bool closeLoop)
        {
            int damage = brain.damage / 4;
            int count = Math.Min(creepers.Count, 8);

            for (int i = 0; i < count; i++)
            {
                int next = i + 1;
                if (next >= count)
                {
                    if (!closeLoop) break;
                    next = 0;
                }

                Projectile.NewProjectile(
                    brain.GetSource_FromAI(),
                    Main.npc[creepers[i]].Center,
                    Vector2.Zero,
                    ModContent.ProjectileType<CrimsonSynapseThread>(),
                    damage,
                    0f,
                    Main.myPlayer,
                    creepers[i],
                    creepers[next],
                    0f
                );
            }
        }

        private bool HandleCreeperAI(NPC creeper)
        {
            int brainIndex = NPC.FindFirstNPC(NPCID.BrainofCthulhu);
            if (brainIndex == -1) return true;

            NPC brain = Main.npc[brainIndex];
            var modBrain = brain.GetGlobalNPC<BrainOfCthulhuOverpressure>();

            if (modBrain.FormationMode == 0)
                return true;

            List<int> creepers = GetActiveCreepers();
            int mySlot = creepers.IndexOf(creeper.whoAmI);
            int maxSlots = Math.Min(creepers.Count, 8);

            if (mySlot == -1 || mySlot >= maxSlots)
                return true;

            Vector2 desiredPos;
            Vector2 forward = modBrain.FormationAngle.ToRotationVector2();
            Vector2 perp = new Vector2(-forward.Y, forward.X);

            if (modBrain.FormationMode == 1)
            {
                // 1. ФАЛАНГА (Стена)
                float spacing = 75f;
                float offset = (mySlot - (maxSlots - 1) * 0.5f) * spacing;
                desiredPos = modBrain.AnchorPoint - forward * 240f + perp * offset;
            }
            else if (modBrain.FormationMode == 2)
            {
                // 2. КОЛЬЦО (Карусель)
                float radius = MathHelper.Lerp(320f, 130f, modBrain.FormationTimer / 240f);
                float angle = modBrain.FormationAngle + MathHelper.TwoPi * mySlot / maxSlots;
                desiredPos = modBrain.AnchorPoint + angle.ToRotationVector2() * radius;
            }
            else
            {
                // 3. КЛИН (V-Стрела): острый нос в центре, крылья уходят назад
                float centerIndex = (maxSlots - 1) * 0.5f;
                float signedIdx = mySlot - centerIndex;
                float absIdx = MathF.Abs(signedIdx);

                Vector2 tipPos = modBrain.AnchorPoint - forward * 260f;
                desiredPos = tipPos + perp * (signedIdx * 62f) - forward * (absIdx * 48f);
            }

            Vector2 toTarget = desiredPos - creeper.Center;
            float speed = MathHelper.Clamp(toTarget.Length() * 0.16f, 2f, 18f);
            Vector2 targetVel = toTarget.SafeNormalize(Vector2.Zero) * speed;
            creeper.velocity = Vector2.Lerp(creeper.velocity, targetVel, 0.18f);

            return false;
        }

        // ==================== ФАЗА 2 (ЖИВЫЕ ПРИЗРАЧНЫЕ КРИПЕРЫ) ====================
        private void HandlePhase2Brain(NPC brain, Player target)
        {
            Phase2Timer++;
            PulseTimer++;

            // Анти-станлок импульс
            if (StunlockImmuneTimer > 0)
            {
                StunlockImmuneTimer--;
                brain.knockBackResist = 0f;
            }
            else
            {
                brain.knockBackResist = 0.5f;
            }

            if (Phase2Pattern == 0)
            {
                // Каждые 5 секунд спавним живую формацию из 4 бессмертных призрачных криперов
                if (Phase2Timer >= 300 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Phase2Pattern = Main.rand.Next(1, 3); // 1 = Вращающийся крест, 2 = Живые ворота
                    Phase2Timer = 0;
                    Phase2Angle = (target.Center - brain.Center).ToRotation();

                    if (Phase2Pattern == 1)
                        Phase2Anchor = target.Center;
                    else
                        Phase2Anchor = target.Center - Phase2Angle.ToRotationVector2() * 340f;

                    SpawnPhase2PhantomNodes(brain, Phase2Pattern);
                    SoundEngine.PlaySound(SoundID.Item103 with { Pitch = 0.2f, Volume = 0.7f }, brain.Center);
                    brain.netUpdate = true;
                }
            }
            else
            {
                if (Phase2Pattern == 1)
                {
                    // Крест плавно вращается вокруг игрока (легко и приятно уклоняться)
                    Phase2Angle += 0.018f;
                    Phase2Anchor = Vector2.Lerp(Phase2Anchor, target.Center, 0.03f);
                }
                else
                {
                    // Ворота летят через игрока с широким проходом по центру
                    if (Phase2Timer > 40)
                        Phase2Anchor += Phase2Angle.ToRotationVector2() * 5.2f;
                }

                if (Phase2Timer >= 240 && Main.netMode != NetmodeID.MultiplayerClient)
                {
                    Phase2Pattern = 0;
                    Phase2Timer = 0;
                    brain.netUpdate = true;
                }
            }

            // Анти-станлок: раз в 6.5 секунд кольцо кровавых сфер
            if (PulseTimer >= 390 && Main.netMode != NetmodeID.MultiplayerClient)
            {
                PulseTimer = 0;
                StunlockImmuneTimer = 90;

                int orbCount = Main.expertMode ? 8 : 6;
                int damage = brain.damage / 4;
                for (int i = 0; i < orbCount; i++)
                {
                    float angle = MathHelper.TwoPi * i / orbCount;
                    Vector2 vel = angle.ToRotationVector2() * 5.2f;
                    Projectile.NewProjectile(
                        brain.GetSource_FromAI(),
                        brain.Center,
                        vel,
                        ModContent.ProjectileType<CrimsonPulseOrb>(),
                        damage,
                        0f,
                        Main.myPlayer
                    );
                }

                SoundEngine.PlaySound(SoundID.Item104 with { Pitch = -0.2f }, brain.Center);
                brain.netUpdate = true;
            }
        }

        private void SpawnPhase2PhantomNodes(NPC brain, int pattern)
        {
            int[] nodes = new int[4];
            int nodeType = ModContent.NPCType<PhantomCreeperNode>();

            for (int i = 0; i < 4; i++)
            {
                // Спавним призрачных криперов вокруг Мозга, чтобы они красиво разлетались в фигуру
                Vector2 spawnPos = brain.Center + (MathHelper.PiOver2 * i).ToRotationVector2() * 60f;
                int idx = NPC.NewNPC(brain.GetSource_FromAI(), (int)spawnPos.X, (int)spawnPos.Y, nodeType, 0, brain.whoAmI, i, pattern, 0f);
                nodes[i] = idx;
                if (idx >= 0 && idx < Main.maxNPCs)
                    Main.npc[idx].netUpdate = true;
            }

            int damage = brain.damage / 4;

            if (pattern == 1)
            {
                // Крест: соединяем противоположные пары (0-2 и 1-3)
                SpawnThread(brain, nodes[0], nodes[2], damage);
                SpawnThread(brain, nodes[1], nodes[3], damage);
            }
            else
            {
                // Ворота: соединяем левое крыло (0-1) и правое крыло (2-3), оставляя проход посередине
                SpawnThread(brain, nodes[0], nodes[1], damage);
                SpawnThread(brain, nodes[2], nodes[3], damage);
            }
        }

        private static void SpawnThread(NPC brain, int nodeA, int nodeB, int damage)
        {
            if (nodeA < 0 || nodeB < 0) return;
            Projectile.NewProjectile(
                brain.GetSource_FromAI(),
                Main.npc[nodeA].Center,
                Vector2.Zero,
                ModContent.ProjectileType<CrimsonSynapseThread>(),
                damage,
                0f,
                Main.myPlayer,
                nodeA,
                nodeB,
                1f
            );
        }

        private static List<int> GetActiveCreepers()
        {
            List<int> list = new();
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC n = Main.npc[i];
                if (n.active && n.type == NPCID.Creeper)
                    list.Add(i);
            }
            return list;
        }
    }
}
