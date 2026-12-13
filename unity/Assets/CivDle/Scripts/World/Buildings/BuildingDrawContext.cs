#nullable enable
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using UnityEngine;

namespace CivDle.World.Buildings
{
    /// <summary>
    /// Co mají všechny budovy jednoho snímku společné: atlas, čas animací,
    /// režim detailu, sníh, stupeň velkého díla, styly čtvrtí.
    ///
    /// <para>Obdoba polí, která si MonoGame <c>BuildingRenderer.Draw</c> četl
    /// jednou na začátku snímku. Navíc drží <b>předem vyhledané sprity podle
    /// typu budovy</b>: <c>$"building.{def.Id}"</c> v každém snímku u každé
    /// budovy by byla alokace řetězce, kterou CLAUDE.md zakazuje. Obnoví se,
    /// jen když atlas něco přidá (<see cref="RuntimeSpriteAtlas.Revision"/>).</para>
    /// </summary>
    internal sealed class BuildingDrawContext
    {
        private const string StarWellId = "building.star_well";

        private readonly GameContent _content;
        private readonly string[] _spriteIds;
        private readonly Sprite?[] _bodies;
        private readonly Sprite?[] _snowCaps;
        private Sprite? _starWell;
        private int _atlasRevision = -1;
        private Simulation? _simulation;

        public BuildingDrawContext(GameContent content, RuntimeSpriteAtlas atlas)
        {
            _content = content;
            Atlas = atlas;

            int count = content.Buildings.Count;
            _spriteIds = new string[count];
            _bodies = new Sprite?[count];
            _snowCaps = new Sprite?[count];
            for (int i = 0; i < count; i++)
            {
                _spriteIds[i] = "building." + content.Buildings[i].Id;
            }

            // Druhé slunce (Xeno): stín na druhou stranu, zabarvený doplňkem jeho
            // světla — teplé slunce dává studený stín a naopak.
            if (content.Atmosphere.SecondSun is { } sun)
            {
                SecondShadow = Rgba.Lerp(SceneLight.ShadowColor, new Rgba(255 - sun.R, 255 - sun.G, 255 - sun.B), 0.35f);
            }
        }

        public RuntimeSpriteAtlas Atlas { get; }

        /// <summary>Barva stínu druhého slunce; <c>null</c> = svět má jedno slunce.</summary>
        public Rgba? SecondShadow { get; }

        /// <summary>Čas animací (balon, jeřáb, prach, vlnka odrazu) v sekundách.</summary>
        public float Time { get; private set; }

        /// <summary>Sprity, stíny a doplňky; jinak jen barevné obdélníky z dálky.</summary>
        public bool Detailed { get; private set; }

        /// <summary>Propisuje se prosperita do obrazu (jen zblízka)?</summary>
        public bool ShowsProsperity => Detailed;

        /// <summary>Kreslí se stíny (nastavení hráče)?</summary>
        public bool ShadowsEnabled => SceneLight.Enabled;

        /// <summary>Kolik sněhu leží na střechách (0 = nic).</summary>
        public float Snow { get; private set; }

        /// <summary>Stupeň velkého díla (jáma roste po stupních).</summary>
        public int GrandWorkStage { get; private set; }

        /// <summary>Typ budovy, ve které velké dílo vzniká; −1 = žádná.</summary>
        public int GrandWorkBuildingIndex => _content.GrandWork.BuildingIndex;

        /// <summary>Hvězdná studna (odměna Velkého cíle Hloubka díla).</summary>
        public Sprite? StarWell => _starWell;

        /// <summary>Přečte stav snímku; volá se jednou za snímek před budovami.</summary>
        public void BeginFrame(Simulation simulation, float time, bool detailed)
        {
            _simulation = simulation;
            Time = time;
            Detailed = detailed;
            Snow = Logic.Scene.SeasonBlend.Of(simulation).SnowCover; // sníh na střechách taje a napadá postupně
            GrandWorkStage = simulation.GrandWorkStage;

            if (_atlasRevision != Atlas.Revision)
            {
                for (int i = 0; i < _spriteIds.Length; i++)
                {
                    _bodies[i] = Atlas.Get(_spriteIds[i]);
                    _snowCaps[i] = Atlas.SnowCap(_spriteIds[i]);
                }

                _starWell = Atlas.Get(StarWellId);
                _atlasRevision = Atlas.Revision;
            }
        }

        /// <summary>ID spritu budovy daného typu (bez skládání řetězce).</summary>
        public string SpriteId(int defIndex) => _spriteIds[defIndex];

        /// <summary>Sprite budovy; <c>null</c> = kreslí se obdélníkem z <c>mapColor</c>.</summary>
        public Sprite? Body(int defIndex) => _bodies[defIndex];

        /// <summary>Sněhová čepice; <c>null</c> u budov, které leží na zemi.</summary>
        public Sprite? SnowCap(int defIndex) => _snowCaps[defIndex];

        /// <summary>
        /// Nádech stylu čtvrti (endgame.md, B4): budova ve čtvrti, jejímuž druhu
        /// hráč přiřadil styl, dostane jeho tón. Násobí se s nádechem prosperity,
        /// takže dům zůstane domem, jen „srubovým" nebo „cihlovým".
        /// </summary>
        public Rgba StyleTint(int districtIndex, Rgba tint)
        {
            if (_simulation == null || districtIndex < 0 || districtIndex >= _simulation.Districts.Count)
            {
                return tint;
            }

            int style = _simulation.DistrictStyleOf(_simulation.Districts[districtIndex].TypeIndex);
            if (style < 0 || style >= _content.Districts.Styles.Count)
            {
                return tint;
            }

            var styleTint = _content.Districts.Styles[style].Tint;
            return new Rgba(tint.R * styleTint.R / 255, tint.G * styleTint.G / 255, tint.B * styleTint.B / 255, tint.A);
        }
    }
}
