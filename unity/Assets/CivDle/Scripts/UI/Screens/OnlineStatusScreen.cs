#nullable enable
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Stav online funkcí (převod MonoGame <c>OnlineStatusScreen</c>): co
    /// běží, co ne a co z toho plyne. Tichá degradace je horší než hláška —
    /// hra bez Steamu má vypadat offline, ne rozbitě.
    ///
    /// <para>Každý řádek říká, co to znamená, ne jen ano/ne: „Steam: ne"
    /// hráči neřekne nic; „achievementy se ukládají jen k tobě do počítače"
    /// ano. Čte <see cref="UiContext.Platform"/>.</para>
    /// </summary>
    public sealed class OnlineStatusScreen : DialogScreen
    {
        public OnlineStatusScreen(UiContext ui)
            : base(ui, 620f)
        {
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var platform = Ui.Platform;
            SetTitle(loc["online.title"]);
            Status(loc["online.platform"], platform.IsAvailable, platform.IsAvailable ? "online.platform.on" : "online.platform.off");
            Status(loc["online.achievements"], platform.IsAvailable, platform.IsAvailable ? "online.achievements.on" : "online.achievements.off");

            // Žebříčky zvlášť: i s běžícím Steamem jsou lokální a slibovat
            // porovnání s ostatními by byla lež.
            Status(loc["online.leaderboards"], platform.HasOnlineLeaderboards,
                platform.HasOnlineLeaderboards ? "online.leaderboards.on" : "online.leaderboards.off");
            Status(loc["online.workshop"], platform.IsAvailable, platform.IsAvailable ? "online.workshop.on" : "online.workshop.off");
            Status(loc["online.friends"], platform.IsAvailable, platform.IsAvailable ? "online.friends.on" : "online.friends.off");
            Line(Body, loc.Format("online.playerName", platform.PlayerName), UiPalette.TextDim);

            // Věta, která uklidní: nic z toho hru neomezuje. Bez ní vypadá
            // seznam křížků jako seznam chyb.
            Line(Body, loc["online.noWorries"], UiPalette.Text);
            AddButton(loc["panel.close"], Close);
        }

        private void Status(string caption, bool on, string meaningKey)
        {
            var card = Card(Body);
            var header = Row(card);
            Line(header, on ? "●" : "○", on ? UiPalette.Good : UiPalette.TextDim).style.marginRight = 8f;
            Line(header, caption, UiPalette.TextBright);
            Line(card, Ui.Loc[meaningKey], UiPalette.Text);
        }
    }
}
