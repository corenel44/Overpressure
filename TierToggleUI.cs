using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using System.Collections.Generic;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace Overpressure.Comon
{
    public class TierToggleUI : ModSystem
    {
        private static bool isMenuOpen = false;
        private static float menuAnimProgress = 0f;

        private struct DifficultyOption
        {
            public DifficultyTier Tier;
            public int GameMode;
            public bool IsOverdosePlus;
            public string TexturePath;
            public string LocKey;
            public string DisplayName;
            public bool IsModTier;
        }

        public override void ClearWorld()
        {
            isMenuOpen = false;
            menuAnimProgress = 0f;
        }

        public override void OnWorldUnload()
        {
            isMenuOpen = false;
            menuAnimProgress = 0f;
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int invIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Inventory"));
            if (invIndex == -1)
                return;

            layers.Insert(invIndex + 1, new LegacyGameInterfaceLayer(
                "Overpressure: Tier Toggle",
                delegate
                {
                    if (Main.playerInventory)
                    {
                        DrawToggleButton();
                    }
                    else
                    {
                        isMenuOpen = false;
                        menuAnimProgress = 0f;
                    }

                    return true;
                },
                InterfaceScaleType.UI));
        }

        private static string Loc(string key) =>
            Language.GetTextValue($"Mods.Overpressure.UI.{key}");

        private static List<DifficultyOption> BuildOptionsList(bool isLegendarySeed)
        {
            var vanillaOptions = new List<DifficultyOption>
            {
                new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Normal,
                    TexturePath = "Overpressure/Assets/Tier_Classic",
                    LocKey = "Classic",
                    DisplayName = Loc("Classic"),
                    IsModTier = false
                },
                new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Expert,
                    TexturePath = "Overpressure/Assets/Tier_Expert",
                    LocKey = "Expert",
                    DisplayName = Loc("Expert"),
                    IsModTier = false
                },
                new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Master,
                    TexturePath = "Overpressure/Assets/Tier_Master",
                    LocKey = "Master",
                    DisplayName = Loc("Master"),
                    IsModTier = false
                }
            };

            if (isLegendarySeed)
            {
                vanillaOptions[1] = new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Normal,
                    TexturePath = "Overpressure/Assets/Tier_Expert",
                    LocKey = "Expert",
                    DisplayName = Loc("Expert"),
                    IsModTier = false
                };
                vanillaOptions[2] = new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Expert,
                    TexturePath = "Overpressure/Assets/Tier_Master",
                    LocKey = "Master",
                    DisplayName = Loc("Master"),
                    IsModTier = false
                };
                vanillaOptions.Add(new DifficultyOption
                {
                    Tier = DifficultyTier.None,
                    GameMode = GameModeID.Master,
                    TexturePath = "Overpressure/Assets/Tier_Legendary",
                    LocKey = "Legendary",
                    DisplayName = Loc("Legendary"),
                    IsModTier = false
                });
            }

            var modOptions = new List<DifficultyOption>
            {
                new DifficultyOption
                {
                    Tier = DifficultyTier.Dose,
                    GameMode = isLegendarySeed ? GameModeID.Expert : GameModeID.Master,
                    IsOverdosePlus = false,
                    TexturePath = "Overpressure/Assets/Tier_Dose",
                    LocKey = "Dose",
                    DisplayName = Loc("Dose"),
                    IsModTier = true
                },
                new DifficultyOption
                {
                    Tier = DifficultyTier.Spike,
                    GameMode = isLegendarySeed ? GameModeID.Expert : GameModeID.Master,
                    IsOverdosePlus = false,
                    TexturePath = "Overpressure/Assets/Tier_Spike",
                    LocKey = "Spike",
                    DisplayName = Loc("Spike"),
                    IsModTier = true
                },
                new DifficultyOption
                {
                    Tier = DifficultyTier.Overdose,
                    GameMode = isLegendarySeed ? GameModeID.Expert : GameModeID.Master,
                    IsOverdosePlus = false,
                    TexturePath = "Overpressure/Assets/Tier_Overdose",
                    LocKey = "Overdose",
                    DisplayName = Loc("Overdose"),
                    IsModTier = true
                }
            };

            if (isLegendarySeed)
            {
                modOptions.Add(new DifficultyOption
                {
                    Tier = DifficultyTier.Overdose,
                    GameMode = GameModeID.Master,
                    IsOverdosePlus = true,
                    TexturePath = "Overpressure/Assets/Tier_OverdosePlus",
                    LocKey = "OverdosePlus",
                    DisplayName = Loc("OverdosePlus"),
                    IsModTier = true
                });
            }

            var combined = new List<DifficultyOption>(vanillaOptions.Count + modOptions.Count);
            combined.AddRange(vanillaOptions);
            combined.AddRange(modOptions);
            return combined;
        }

        private static bool IsOptionActive(DifficultyOption opt, bool isLegendarySeed)
        {
            if (opt.IsModTier)
            {
                return OverpressureWorldSystem.CurrentTier == opt.Tier
                    && OverpressureWorldSystem.IsOverdosePlus == opt.IsOverdosePlus;
            }

            if (OverpressureWorldSystem.CurrentTier != DifficultyTier.None)
                return false;

            if (isLegendarySeed && opt.TexturePath.EndsWith("Tier_Classic"))
                return false;

            return OverpressureWorldSystem.SelectedGameMode == opt.GameMode;
        }

        private static void DrawToggleButton()
        {
            bool isLegendarySeed = OverpressureWorldSystem.IsLegendarySeed;

            float targetProgress = isMenuOpen ? 1f : 0f;
            menuAnimProgress = MathHelper.Lerp(menuAnimProgress, targetProgress, 0.16f);
            if (System.Math.Abs(menuAnimProgress - targetProgress) < 0.005f)
                menuAnimProgress = targetProgress;

            var options = BuildOptionsList(isLegendarySeed);
            int rowsPerCol = isLegendarySeed ? 4 : 3;

            DifficultyOption activeOption = options[rowsPerCol];
            foreach (var opt in options)
            {
                if (IsOptionActive(opt, isLegendarySeed))
                {
                    activeOption = opt;
                    break;
                }
            }

            Texture2D mainTex = ModContent.Request<Texture2D>(activeOption.TexturePath, AssetRequestMode.ImmediateLoad).Value;

            float time = Main.GlobalTimeWrappedHourly;
            float bobY = (float)System.Math.Sin(time * 1.6f) * 4f;

            Rectangle mainHitbox = new Rectangle(640, 18, 92, 92);
            bool mainHovered = mainHitbox.Contains(Main.MouseScreen.ToPoint());

            float mainScale = mainHovered ? 98f / mainTex.Width : 92f / mainTex.Width;
            Vector2 mainOrigin = new Vector2(mainTex.Width / 2f, mainTex.Height / 2f);
            Vector2 mainDrawPos = new Vector2(mainHitbox.Center.X, mainHitbox.Center.Y + bobY);

            Color mainColor = mainHovered ? Color.White : Color.White * 0.92f;
            Main.spriteBatch.Draw(mainTex, mainDrawPos, null, mainColor, 0f, mainOrigin, mainScale, SpriteEffects.None, 0f);

            if (mainHovered)
            {
                Main.LocalPlayer.mouseInterface = true;
                string prefix = activeOption.IsModTier ? Loc("ModPrefix") : Loc("WorldPrefix");
                string hint = isMenuOpen ? Loc("CloseHint") : Loc("OpenHint");
                Main.hoverItemName = $"{prefix} {activeOption.DisplayName}\n{hint}";

                if (Main.mouseLeft && Main.mouseLeftRelease)
                {
                    isMenuOpen = !isMenuOpen;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                }
            }

            if (menuAnimProgress <= 0.01f)
                return;

            const int iconSize = 72;
            const int gapX = 16;
            const int gapY = 12;
            int startY = mainHitbox.Bottom + 12;
            int leftColX = mainHitbox.Center.X - iconSize - (gapX / 2);
            int rightColX = mainHitbox.Center.X + (gapX / 2);

            Vector2 originCenter = mainDrawPos;

            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                int col = i / rowsPerCol;
                int row = i % rowsPerCol;

                int x = (col == 0) ? leftColX : rightColX;
                int y = startY + row * (iconSize + gapY);
                Rectangle box = new Rectangle(x, y, iconSize, iconSize);

                float delay = row * 0.08f + col * 0.04f;
                float adjusted = MathHelper.Clamp((menuAnimProgress - delay) / (1f - delay), 0f, 1f);
                float animEase = MathHelper.SmoothStep(0f, 1f, adjusted);

                bool active = IsOptionActive(opt, isLegendarySeed);
                string prefix = opt.IsModTier ? Loc("ModPrefix") : Loc("WorldPrefix");
                string hoverTitle = $"{prefix} {opt.DisplayName}";

                DrawIconButton(
                    opt.TexturePath,
                    box,
                    originCenter,
                    bobY,
                    animEase,
                    isActive: active,
                    hoverText: hoverTitle,
                    onClick: () =>
                    {
                        OverpressureWorldSystem.CurrentTier = opt.Tier;
                        OverpressureWorldSystem.SelectedGameMode = opt.GameMode;
                        OverpressureWorldSystem.IsOverdosePlus = opt.IsOverdosePlus;
                        Main.GameMode = opt.GameMode;

                        SoundEngine.PlaySound(SoundID.Item4);

                        if (Main.netMode == NetmodeID.SinglePlayer)
                        {
                            string key = opt.IsModTier ? "TierChanged" : "ModeChanged";
                            string msg = Language.GetTextValue($"Mods.Overpressure.UI.{key}", opt.DisplayName);
                            Main.NewText(msg, Color.White);
                        }
                        else if (Main.netMode == NetmodeID.MultiplayerClient)
                        {
                            Overpressure.SendDifficultyPacket(opt.Tier, opt.GameMode, opt.IsOverdosePlus, opt.LocKey);
                        }
                    }
                );
            }
        }

        private static void DrawIconButton(string texturePath, Rectangle targetHitbox, Vector2 startCenter, float bobY, float animEase, bool isActive, string hoverText, System.Action onClick)
        {
            if (animEase <= 0.01f)
                return;

            Texture2D tex = ModContent.Request<Texture2D>(texturePath, AssetRequestMode.ImmediateLoad).Value;

            bool interactive = animEase > 0.85f;
            bool hovered = interactive && targetHitbox.Contains(Main.MouseScreen.ToPoint());

            float hoverBonus = hovered ? 8f : 0f;
            float animScaleFactor = MathHelper.Lerp(0.45f, 1f, animEase);
            float targetSize = (targetHitbox.Width + hoverBonus) * animScaleFactor;

            float scale = targetSize / tex.Width;
            Vector2 origin = new Vector2(tex.Width / 2f, tex.Height / 2f);

            Vector2 targetCenterWithBob = new Vector2(targetHitbox.Center.X, targetHitbox.Center.Y + bobY);
            Vector2 drawPos = Vector2.Lerp(startCenter, targetCenterWithBob, animEase);

            Color baseColor = (isActive || hovered) ? Color.White : Color.Gray * 0.72f;
            Color finalColor = baseColor * animEase;

            Main.spriteBatch.Draw(tex, drawPos, null, finalColor, 0f, origin, scale, SpriteEffects.None, 0f);

            if (hovered)
            {
                Main.LocalPlayer.mouseInterface = true;
                Main.hoverItemName = hoverText;

                if (Main.mouseLeft && Main.mouseLeftRelease)
                    onClick?.Invoke();
            }
        }
    }
}
