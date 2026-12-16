using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace Overpressure.Comon
{
    public class OverpressureWikiReminderPlayer : ModPlayer
    {
        private const int ReminderDelayTicks = 1800; // 30 секунд
        private int ticksInWorld = 0;
        private bool reminderSent = false;

        public override void OnEnterWorld()
        {
            ticksInWorld = 0;
            reminderSent = false;
        }

        public override void PostUpdate()
        {
            if (reminderSent || Player.whoAmI != Main.myPlayer)
                return;

            ticksInWorld++;
            if (ticksInWorld >= ReminderDelayTicks)
            {
                reminderSent = true;

                string infoLine = Language.GetTextValue("Mods.Overpressure.Common.WikiReminderInfo");
                string url = Language.GetTextValue("Mods.Overpressure.Common.WikiUrl").Trim();
                string linkLine = Language.GetTextValue("Mods.Overpressure.Common.WikiReminderLink", url);

                Main.NewText(infoLine, new Color(255, 200, 70));
                Main.NewText(linkLine, new Color(90, 210, 255));

                if (!Main.dedServ)
                    SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.8f, Pitch = 0.25f });
            }
        }
    }
}
