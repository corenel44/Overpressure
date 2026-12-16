using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace Overpressure
{
    public class Overpressure : Mod
    {
        public const byte PacketSyncDifficulty = 1;

        public override void HandlePacket(BinaryReader reader, int whoAmI)
        {
            byte msgType = reader.ReadByte();

            if (msgType == PacketSyncDifficulty)
            {
                var tier = (DifficultyTier)reader.ReadByte();
                int gameMode = reader.ReadByte();
                bool isPlus = reader.ReadBoolean();
                string locKey = reader.ReadString();

                OverpressureWorldSystem.CurrentTier = tier;
                OverpressureWorldSystem.SelectedGameMode = gameMode;
                OverpressureWorldSystem.IsOverdosePlus = isPlus;

                if (Main.netMode == NetmodeID.Server)
                {
                    // Сервер применяет сложность и рассылает всем клиентам
                    OverpressureWorldSystem.ApplyTargetGameMode();
                    NetMessage.SendData(MessageID.WorldData);

                    SendDifficultyPacket(tier, gameMode, isPlus, locKey);

                    // Пишем в чат всем игрокам
                    if (!string.IsNullOrEmpty(locKey))
                    {
                        string textKey = tier != DifficultyTier.None ? "TierChanged" : "ModeChanged";
                        string displayName = Language.GetTextValue($"Mods.Overpressure.UI.{locKey}");
                        string msg = Language.GetTextValue($"Mods.Overpressure.UI.{textKey}", displayName);
                        Terraria.Chat.ChatHelper.BroadcastChatMessage(NetworkText.FromLiteral(msg), Color.White);
                    }
                }
                else
                {
                    // Клиент обновляет у себя
                    Main.GameMode = gameMode;
                }
            }
        }

        public static void SendDifficultyPacket(DifficultyTier tier, int gameMode, bool isPlus, string locKey, int ignoreClient = -1)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
                return;

            ModPacket packet = ModContent.GetInstance<Overpressure>().GetPacket();
            packet.Write(PacketSyncDifficulty);
            packet.Write((byte)tier);
            packet.Write((byte)gameMode);
            packet.Write(isPlus);
            packet.Write(locKey ?? "");
            packet.Send(-1, ignoreClient);
        }
    }
}
