using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace Overpressure
{
    public class OverpressureWorldSystem : ModSystem
    {
        public static DifficultyTier CurrentTier { get; set; } = DifficultyTier.Dose;
        public static int SelectedGameMode { get; set; } = GameModeID.Master;
        public static bool IsOverdosePlus { get; set; } = false;

        public static bool IsLegendarySeed => Main.getGoodWorld || Main.zenithWorld;

        public override void Load()
        {
            On_AWorldListItem.GetDifficulty += (On_AWorldListItem.orig_GetDifficulty orig, AWorldListItem self, out string expertText, out Color gameModeColor) =>
            {
                orig(self, out expertText, out gameModeColor);

                if (self.Data != null && self.Data.TryGetHeaderData(this, out TagCompound headerData))
                {
                    if (headerData.ContainsKey("OverpressureTier"))
                    {
                        var tier = (DifficultyTier)headerData.GetInt("OverpressureTier");
                        bool isPlus = headerData.ContainsKey("OverpressurePlus") && headerData.GetBool("OverpressurePlus");

                        if (tier == DifficultyTier.None)
                            return;

                        switch (tier)
                        {
                            case DifficultyTier.Dose:
                                expertText = "Dose";
                                gameModeColor = new Color(120, 220, 120);
                                break;
                            case DifficultyTier.Spike:
                                expertText = "Spike";
                                gameModeColor = new Color(255, 165, 0);
                                break;
                            case DifficultyTier.Overdose:
                                if (isPlus)
                                {
                                    expertText = "Overdose+";
                                    gameModeColor = new Color(180, 30, 140);
                                }
                                else
                                {
                                    expertText = "Overdose";
                                    gameModeColor = new Color(220, 38, 38);
                                }
                                break;
                        }
                    }
                }
            };
        }

        public override void ClearWorld()
        {
            CurrentTier = DifficultyTier.Dose;
            SelectedGameMode = GameModeID.Master;
            IsOverdosePlus = false;
        }

        public override void SaveWorldData(TagCompound tag)
        {
            tag["OverpressureTier"] = (int)CurrentTier;
            tag["OverpressureGameMode"] = SelectedGameMode;
            tag["OverpressurePlus"] = IsOverdosePlus;
        }

        public override void LoadWorldData(TagCompound tag)
        {
            CurrentTier = tag.ContainsKey("OverpressureTier")
                ? (DifficultyTier)tag.GetInt("OverpressureTier")
                : DifficultyTier.Dose;

            SelectedGameMode = tag.ContainsKey("OverpressureGameMode")
                ? tag.GetInt("OverpressureGameMode")
                : GameModeID.Master;

            IsOverdosePlus = tag.ContainsKey("OverpressurePlus") && tag.GetBool("OverpressurePlus");

            if (!IsLegendarySeed)
                IsOverdosePlus = false;
        }

        public override void SaveWorldHeader(TagCompound tag)
        {
            tag["OverpressureTier"] = (int)CurrentTier;
            tag["OverpressurePlus"] = IsOverdosePlus;
        }

        public override void PreUpdateWorld()
        {
            if (!IsLegendarySeed)
                IsOverdosePlus = false;

            int targetGameMode;

            if (CurrentTier == DifficultyTier.None)
            {
                // Выбрана ванильная сложность (Классика / Эксперт / Мастер / Легендарный)
                targetGameMode = SelectedGameMode;
            }
            else if (IsLegendarySeed)
            {
                // На легендарном сиде:
                // Обычные Dose/Spike/Overdose ставят Expert (что в гфб/фтв соответствует Мастеру)
                // Только Overdose+ ставит Master (что в гфб/фтв включает Легендарную сложность)
                targetGameMode = IsOverdosePlus ? GameModeID.Master : GameModeID.Expert;
            }
            else
            {
                // На обычном сиде все модовые сложности ставят мир в Master
                targetGameMode = GameModeID.Master;
            }

            if (Main.GameMode != targetGameMode)
            {
                Main.GameMode = targetGameMode;
                if (Main.netMode == NetmodeID.Server)
                    NetMessage.SendData(MessageID.WorldData);
            }
        }

        public override void NetSend(BinaryWriter writer)
        {
            writer.Write((byte)CurrentTier);
            writer.Write((byte)SelectedGameMode);
            writer.Write(IsOverdosePlus);
        }

        public override void NetReceive(BinaryReader reader)
        {
            CurrentTier = (DifficultyTier)reader.ReadByte();
            SelectedGameMode = reader.ReadByte();
            IsOverdosePlus = reader.ReadBoolean();
        }
    }
}
