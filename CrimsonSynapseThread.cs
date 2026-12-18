using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Overpressure.NPCs;
using System;
using System.IO;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure.Projectiles
{
    public class CrimsonSynapseThread : ModProjectile
    {
        public override string Texture => "Terraria/Images/MagicPixel";

        // ai[0]: Индекс NPC A (обычный Creeper или PhantomCreeperNode)
        // ai[1]: Индекс NPC B (обычный Creeper или PhantomCreeperNode)
        // ai[2]: Резерв / флаг (0 = обычный крипер, 1 = призрачный узел 2-й фазы)
        private const int TelegraphTime = 45; // 0.75 сек телеграф
        private int Timer => (int)Projectile.localAI[0];

        private Vector2 StartPos;
        private Vector2 EndPos;
        private bool IsActiveLethal => Timer >= TelegraphTime;

        public override void SetDefaults()
        {
            Projectile.width = 16;
            Projectile.height = 16;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 245;
            Projectile.netImportant = true;
        }

        public override void SendExtraAI(BinaryWriter writer)
        {
            writer.Write(Projectile.localAI[0]);
            writer.WriteVector2(StartPos);
            writer.WriteVector2(EndPos);
        }

        public override void ReceiveExtraAI(BinaryReader reader)
        {
            Projectile.localAI[0] = reader.ReadSingle();
            StartPos = reader.ReadVector2();
            EndPos = reader.ReadVector2();
        }

        private static bool IsValidNode(NPC npc)
        {
            return npc.active && (npc.type == NPCID.Creeper || npc.type == ModContent.NPCType<PhantomCreeperNode>());
        }

        public override void AI()
        {
            Projectile.localAI[0]++;

            int npcAIndex = (int)Projectile.ai[0];
            int npcBIndex = (int)Projectile.ai[1];

            if (npcAIndex < 0 || npcAIndex >= Main.maxNPCs || npcBIndex < 0 || npcBIndex >= Main.maxNPCs)
            {
                BreakThread();
                return;
            }

            NPC npcA = Main.npc[npcAIndex];
            NPC npcB = Main.npc[npcBIndex];

            // Если один из криперов убит или исчез — рвём нить с частицами
            if (!IsValidNode(npcA) || !IsValidNode(npcB))
            {
                BreakThread();
                return;
            }

            StartPos = npcA.Center;
            EndPos = npcB.Center;
            Projectile.Center = (StartPos + EndPos) * 0.5f;

            // Звук и вспышка ровно в момент активации урона
            if (Timer == TelegraphTime)
            {
                SoundEngine.PlaySound(SoundID.Item171 with { Volume = 0.5f, Pitch = 0.4f }, Projectile.Center);
                SpawnSnapDust();
            }

            // Лёгкие кровавые искры вдоль активной нити
            if (IsActiveLethal && Main.rand.NextBool(3))
            {
                Vector2 dustPos = Vector2.Lerp(StartPos, EndPos, Main.rand.NextFloat());
                Dust d = Dust.NewDustPerfect(dustPos, DustID.CrimsonTorch, Main.rand.NextVector2Circular(1.5f, 1.5f), 0, default, 1.1f);
                d.noGravity = true;
            }
        }

        private void BreakThread()
        {
            if (Main.netMode != NetmodeID.Server && StartPos != Vector2.Zero && EndPos != Vector2.Zero)
            {
                for (int i = 0; i < 14; i++)
                {
                    Vector2 pos = Vector2.Lerp(StartPos, EndPos, i / 14f);
                    Dust d = Dust.NewDustPerfect(pos, DustID.Blood, Main.rand.NextVector2Circular(3.5f, 3.5f), 0, default, 1.4f);
                    d.noGravity = true;
                }
            }
            Projectile.Kill();
        }

        private void SpawnSnapDust()
        {
            if (Main.netMode == NetmodeID.Server) return;
            for (int i = 0; i < 10; i++)
            {
                Vector2 pos = Vector2.Lerp(StartPos, EndPos, Main.rand.NextFloat());
                Dust d = Dust.NewDustPerfect(pos, DustID.RedTorch, Main.rand.NextVector2Circular(2.5f, 2.5f), 0, default, 1.3f);
                d.noGravity = true;
            }
        }

        public override bool CanHitPlayer(Player target) => IsActiveLethal;

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
        {
            if (!IsActiveLethal || StartPos == Vector2.Zero || EndPos == Vector2.Zero)
                return false;

            float point = 0f;
            return Collision.CheckAABBvLineCollision(targetHitbox.TopLeft(), targetHitbox.Size(), StartPos, EndPos, 10f, ref point);
        }

        public override void OnHitPlayer(Player target, Player.HurtInfo info)
        {
            target.AddBuff(BuffID.Slow, 90);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (StartPos == Vector2.Zero || EndPos == Vector2.Zero)
                return false;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Vector2 diff = EndPos - StartPos;
            float length = diff.Length();
            if (length < 4f) return false;

            Vector2 dir = diff / length;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            int segments = 14;
            float time = Main.GlobalTimeWrappedHourly * 10f + Projectile.whoAmI * 1.7f;

            float fade = 1f;
            if (Projectile.timeLeft < 15) fade = Projectile.timeLeft / 15f;

            float charge = MathHelper.Clamp(Timer / (float)TelegraphTime, 0f, 1f);
            float baseWidth = IsActiveLethal ? 6.5f + MathF.Sin(time * 2f) * 1.5f : MathHelper.Lerp(1.5f, 3f, charge);
            float waveAmp = IsActiveLethal ? 5.5f : 2.0f;

            Color outerColor = (IsActiveLethal ? new Color(180, 15, 35, 0) : new Color(160, 20, 40, 0) * (0.35f + 0.35f * charge)) * fade;
            Color midColor = (IsActiveLethal ? new Color(255, 50, 80, 0) : new Color(255, 80, 100, 0) * 0.4f) * fade;
            Color coreColor = (IsActiveLethal ? new Color(255, 220, 230, 0) : Color.Transparent) * fade;

            Vector2 prevPoint = StartPos;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                float envelope = MathF.Sin(t * MathF.PI);
                float offset = MathF.Sin(t * 10f - time) * waveAmp * envelope;
                Vector2 nextPoint = Vector2.Lerp(StartPos, EndPos, t) + perp * offset;

                DrawSegment(pixel, prevPoint, nextPoint, outerColor, baseWidth * 2.4f);
                DrawSegment(pixel, prevPoint, nextPoint, midColor, baseWidth * 1.15f);
                if (IsActiveLethal)
                    DrawSegment(pixel, prevPoint, nextPoint, coreColor, baseWidth * 0.45f);

                prevPoint = nextPoint;
            }

            return false;
        }

        private static void DrawSegment(Texture2D pixel, Vector2 a, Vector2 b, Color color, float thickness)
        {
            Vector2 delta = b - a;
            float dist = delta.Length();
            float rot = delta.ToRotation();
            Main.EntitySpriteDraw(
                pixel,
                a - Main.screenPosition,
                new Rectangle(0, 0, 1, 1),
                color,
                rot,
                new Vector2(0f, 0.5f),
                new Vector2(dist + 1f, thickness),
                SpriteEffects.None,
                0
            );
        }
    }
}
