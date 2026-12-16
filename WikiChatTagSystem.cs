using Terraria.ModLoader;
using Terraria.UI.Chat;

namespace Overpressure.Comon
{
    public class WikiChatTagSystem : ModSystem
    {
        public override void Load()
        {
            ChatManager.Register<WikiUrlTagHandler>("wikiurl", "wurl");
        }
    }
}
