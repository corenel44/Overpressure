using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure.NPCs
{
    // Бессмертный призрачный крипер-узел для 2-й фазы:
    // Не наносит контактный урон, а служит живой подвижной точкой крепления для нитей.
    public class PhantomCreeperNode : ModNPC
    {
        // Используем ванильный спрайт крипера, чтобы не требовать отдельный PNG
        public override string Texture => "Terraria/Images/NPC_" + NPCID.Creeper;

        // ai[0] = whoAmI Мозга Ктулху
        // ai[1] = слот (0..3)
        // ai[2] = тип фигуры во 2-й фазе (1 = Вращающийся крест, 2 = Летящие ворота)
        // ai[3] = таймер жизни
        private const int MaxLifeTime = 240; // 4 секунды

        public override void SetStaticDefaults()
        {
            NPCID.Sets.CantTakeLunchMoney[Type] = true;
            NPCID.Sets.ImmuneToAllBuffs[Type] = true;
        }

        public override void SetDefaults()
        {
            NPC.width = 28;
            NPC.height = 28;
            NPC.lifeMax = 100;
            NPC.damage = 0; // Контактный урон отключён — урон только от нитей
            NPC.defense = 9999;
            NPC.dontTakeDamage = true;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.knockBackResist = 0f;
            NPC.aiStyle = -1;
            NPC.alpha = 255;
            NPC.netAlways = true;
        }

        public override bool CanHitPlayer(Player target, ref int cooldownSlot) => false;

        public override bool CheckActive() => false;

        public override void AI()
        {
            int brainIndex = (int)NPC.ai[0];
            if (brainIndex < 0 || brainIndex >= Main.maxNPCs || !Main.npc[brainIndex].active || Main.npc[brainIndex].type != NPCID.BrainofCthulhu)
            {
                NPC.active = false;
                return;
            }

            NPC brain = Main.npc[brainIndex];
            var modBrain = brain.GetGlobalNPC<BrainOfCthulhuOverpressure>();

            NPC.ai[3]++;
            int timer = (int)NPC.ai[3];

            // Плавное появление и исчезновение
            if (timer < 25)
                NPC.alpha = (int)MathHelper.Lerp(255, 85, timer / 25f);
            else if (timer > MaxLifeTime - 25)
                NPC.alpha = (int)MathHelper.Lerp(85, 255, (timer - (MaxLifeTime - 25)) / 25f);
            else
                NPC.alpha = 85;

            if (timer >= MaxLifeTime || modBrain.Phase2Pattern == 0)
            {
                if (Main.netMode != NetmodeID.Server)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        Dust d = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.CrimsonTorch, 0f, 0f, 100, default, 1.3f);
                        d.noGravity = true;
                        d.velocity *= 1.5f;
                    }
                }
                NPC.active = false;
                return;
            }

            int slot = (int)NPC.ai[1];
            int pattern = (int)NPC.ai[2];
            Vector2 desiredPos;

            if (pattern == 1)
            {
                // ПАТТЕРН 1: Вращающийся крест (2 пары напротив друг друга, 4 огромных безопасных сектора)
                float radius = MathHelper.Lerp(360f, 230f, MathF.Sin(timer / (float)MaxLifeTime * MathF.PI));
                float angle = modBrain.Phase2Angle + MathHelper.PiOver2 * slot;
                desiredPos = modBrain.Phase2Anchor + angle.ToRotationVector2() * radius;
            }
            else
            {
                // ПАТТЕРН 2: Живые ворота (две нити по бокам с широким коридором посередине, летят на игрока)
                Vector2 forward = modBrain.Phase2Angle.ToRotationVector2();
                Vector2 perp = new Vector2(-forward.Y, forward.X);

                // Левое крыло: слоты 0 и 1; Правое крыло: слоты 2 и 3
                float side = (slot < 2) ? -1f : 1f;
                float distFromCenter = (slot % 2 == 0) ? 95f : 270f; // Коридор шириной 190px в центре
                float forwardOffset = (slot % 2 == 0) ? 0f : -55f;    // Лёгкий V-изгиб, чтобы выглядело живо

                desiredPos = modBrain.Phase2Anchor + perp * (side * distFromCenter) + forward * forwardOffset;
            }

            // Плавный живой полёт к точке
            Vector2 toTarget = desiredPos - NPC.Center;
            float speed = MathHelper.Clamp(toTarget.Length() * 0.16f, 2f, 20f);
            Vector2 targetVel = toTarget.SafeNormalize(Vector2.Zero) * speed;
            NPC.velocity = Vector2.Lerp(NPC.velocity, targetVel, 0.18f);

            // Лёгкое покачивание и взгляд в сторону игрока
            NPC.rotation = NPC.velocity.X * 0.04f;

            if (Main.rand.NextBool(4) && Main.netMode != NetmodeID.Server)
            {
                Dust d = Dust.NewDustDirect(NPC.position, NPC.width, NPC.height, DustID.CrimsonTorch, 0f, 0f, 120, default, 0.95f);
                d.noGravity = true;
                d.velocity *= 0.4f;
            }
        }

        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Texture2D tex = TextureAssets.Npc[Type].Value;
            Vector2 origin = tex.Size() * 0.5f;
            Vector2 pos = NPC.Center - screenPos;
            float opacity = 1f - (NPC.alpha / 255f);
            float pulse = 1f + MathF.Sin(Main.GlobalTimeWrappedHourly * 8f + NPC.whoAmI) * 0.08f;

            // Внешнее призрачное багровое свечение
            Color glowColor = new Color(220, 30, 60, 0) * (0.65f * opacity);
            spriteBatch.Draw(tex, pos, null, glowColor, NPC.rotation, origin, NPC.scale * pulse * 1.25f, SpriteEffects.None, 0f);

            // Полупрозрачное тело самого крипера-призрака
            Color bodyColor = new Color(255, 130, 150, 160) * opacity;
            spriteBatch.Draw(tex, pos, null, bodyColor, NPC.rotation, origin, NPC.scale * pulse, SpriteEffects.None, 0f);

            return false;
        }
    }
}
