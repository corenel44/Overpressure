using System.Diagnostics;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Localization;
using Terraria.UI.Chat;

namespace Overpressure.Comon
{
    public class WikiUrlTagHandler : ITagHandler
    {
        private sealed class WikiLinkSnippet : TextSnippet
        {
            private readonly string url;

            public WikiLinkSnippet(string text, string url, Color color) : base(text, color, 1f)
            {
                this.url = url;
            }

            public override void OnClick()
            {
                if (Main.dedServ || string.IsNullOrWhiteSpace(url))
                    return;

                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                Main.NewText(Language.GetTextValue("Mods.Overpressure.Common.WikiOpened", url), new Color(150, 230, 150));
            }
        }

        public TextSnippet Parse(string text, Color baseColor = default, string options = null)
        {
            string url = string.IsNullOrWhiteSpace(options) ? text : options.Trim();
            string label = string.IsNullOrWhiteSpace(text) ? url : text;
            Color linkColor = baseColor == default ? new Color(90, 210, 255) : baseColor;
            return new WikiLinkSnippet(label, url, linkColor);
        }
    }
}