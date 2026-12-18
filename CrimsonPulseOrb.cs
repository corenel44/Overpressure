using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace Overpressure.Projectiles
{
    public class CrimsonPulseOrb : ModProjectile
    {
        public override string Texture => "Terraria/Images/MagicPixel";

        public override void SetStaticDefaults()
        {
            ProjectileID.Sets.TrailCacheLength[Type] = 10;
            ProjectileID.Sets.TrailingMode[Type] = 0;
        }

        public override void SetDefaults()
        {
            Projectile.width = 14;
            Projectile.height = 14;
            Projectile.hostile = true;
            Projectile.friendly = false;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.timeLeft = 180;
        }

        public override void AI()
        {
            Projectile.velocity *= 1.012f; // Плавный разгон
            if (Main.rand.NextBool(3))
            {
                Dust d = Dust.NewDustPerfect(Projectile.Center, DustID.CrimsonTorch, -Projectile.velocity * 0.2f, 0, default, 1.1f);
                d.noGravity = true;
            }
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Vector2 origin = new Vector2(0.5f, 0.5f);

            // Шлейф
            for (int i = Projectile.oldPos.Length - 1; i >= 0; i--)
            {
                float progress = 1f - (i / (float)Projectile.oldPos.Length);
                Vector2 drawPos = Projectile.oldPos[i] + Projectile.Size * 0.5f - Main.screenPosition;
                Color trailCol = new Color(220, 25, 55, 0) * (progress * 0.55f);
                float size = 16f * progress;
                Main.EntitySpriteDraw(pixel, drawPos, new Rectangle(0, 0, 1, 1), trailCol, Projectile.velocity.ToRotation(), origin, size, SpriteEffects.None, 0);
            }

            // Ядро сферы
            Vector2 center = Projectile.Center - Main.screenPosition;
            Main.EntitySpriteDraw(pixel, center, new Rectangle(0, 0, 1, 1), new Color(255, 60, 90, 0), 0f, origin, 18f, SpriteEffects.None, 0);
            Main.EntitySpriteDraw(pixel, center, new Rectangle(0, 0, 1, 1), new Color(255, 225, 235, 0), 0f, origin, 8f, SpriteEffects.None, 0);
            return false;
        }
    }
}
