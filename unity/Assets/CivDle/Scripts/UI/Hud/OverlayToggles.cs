#nullable enable
using CivDle.Core.Content;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using CivDle.World.Overlays;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Překryvy, které si hráč zapnul (klávesa nebo tlačítko), a z nich
    /// a z nástroje v ruce stav světa pro <see cref="WorldOverlays"/>.
    ///
    /// <para>Dvě různé věci, které MonoGame držel zvlášť: <b>přepínač hráče</b>
    /// (legenda, zvýrazněné tlačítko) a <b>co se kreslí</b> — síť se ukáže
    /// i sama, když má hráč v ruce budovu, která na ní závisí (studna vodu,
    /// dílna proud), a podmoří u budovy na dno. Kdyby to byl jeden stav, výběr
    /// budovy by hráči přepínal jeho volbu.</para>
    /// </summary>
    public sealed class OverlayToggles
    {
        /// <summary>Inspektor úzkých hrdel (B).</summary>
        public bool Bottlenecks { get; private set; }

        /// <summary>Síť zapnutá hráčem; −1 = vypnuto (E přepíná proud → voda → vypnuto).</summary>
        public int Network { get; private set; } = -1;

        /// <summary>Dosah podmořské sítě zapnutý hráčem (M).</summary>
        public bool Subsea { get; private set; }

        public void ToggleBottlenecks() => Bottlenecks = !Bottlenecks;

        public void ToggleNetwork(GameContent content) => Network = OverlayNetworks.Next(content, Network);

        public void ToggleSubsea() => Subsea = !Subsea;

        /// <summary>Promítne přepínače a nástroj v ruce do stavu světa (každý snímek).</summary>
        public void Apply(WorldOverlays overlays, GameContent content, MapTools tools)
        {
            overlays.Bottlenecks = Bottlenecks;

            int network = Network;
            bool subsea = Subsea;
            if (tools.SelectedBuilding >= 0)
            {
                var def = content.Buildings[tools.SelectedBuilding];
                if (network < 0)
                {
                    network = OverlayNetworks.NetworkOf(content, def);
                }

                subsea |= def.IsSubsea;
            }

            overlays.Network = network;
            overlays.Subsea = subsea;

            if (tools.ZonePreviewActive)
            {
                var preview = tools.ZonePreview;
                overlays.ZonePreviewType = tools.ZonePaintTypeIndex;
                overlays.ZonePreview = (preview.X, preview.Y, preview.Width, preview.Height);
            }
            else
            {
                overlays.ZonePreviewType = -1;
            }
        }
    }
}
