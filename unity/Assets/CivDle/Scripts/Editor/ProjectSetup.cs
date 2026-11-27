#nullable enable
using System.IO;
using System.Linq;
using CivDle.App;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace CivDle.Editor
{
    /// <summary>
    /// Nastavení Unity projektu jako kód — co je tady, platí; ručně v Project
    /// Settings se to nemění.
    ///
    /// <para><b>Proč kódem:</b> nastavení je rozhodnutí (docs/unity/02-architektura.md
    /// §5.1) a má být čitelné a zopakovatelné, ne schované v YAML souborech.
    /// Metoda je idempotentní: druhé spuštění nic nezmění. Spouští se z menu
    /// <c>CivDle ▸ Nastavit projekt</c> nebo z příkazové řádky
    /// (<c>-executeMethod CivDle.Editor.ProjectSetup.ApplyFromCommandLine</c>).</para>
    /// </summary>
    public static class ProjectSetup
    {
        private const string RenderingFolder = "Assets/CivDle/Rendering";
        private const string ScenesFolder = "Assets/CivDle/Scenes";

        /// <summary>Scény v pořadí, v jakém jdou do buildu; první se spouští.</summary>
        public static readonly string[] Scenes = { "Boot", "Menu", "Game", "Galaxy" };

        /// <summary>Barva pod scénou — stejná jako v MonoGame verzi (24, 26, 32).</summary>
        private static readonly Color Background = new Color32(24, 26, 32, 255);

        [MenuItem("CivDle/Nastavit projekt")]
        public static void Apply()
        {
            ApplyPlayerSettings();
            ApplyRendering();
            EnsureSortingLayers();
            EnsureAlwaysIncludedShaders();
            EnsureFonts();
            EnsureUiAssets();
            EnsureScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("CivDle: nastavení projektu použito.");
        }

        /// <summary>Vstup pro <c>-executeMethod</c>; ukončí editor s návratovým kódem.</summary>
        public static void ApplyFromCommandLine()
        {
            try
            {
                Apply();
                EditorApplication.Exit(0);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "Star Software";
            PlayerSettings.productName = "CivDle";

            // Linear + HDR: Bloom z emisivních oken (02 §5.1).
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // Idle hra tiká i bez fokusu — MonoGame verze běží dál i v neaktivním okně.
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;

            // Okno: výchozí 1280×720 v okně, měnitelná velikost. Skutečné rozlišení
            // nastavuje hra z GameSettings, ne Unity z registru.
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.forceSingleInstance = false;
            PlayerSettings.usePlayerLog = true;

            // Unity 6 Personal úvodní obrazovku nevyžaduje.
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;

            // Mono + .NET Standard 2.1: jádro je DLL pro netstandard2.1 a System.Text.Json
            // serializuje přes reflexi (02 §3.2).
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Standard);

            // Jen nový Input System (02 §9.1). Hodnota 1 = Input System Package.
            // Unity na to nemá veřejné API; stejnou cestou to nastavuje i balíček Input System.
            var playerSettings = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
            var serialized = new SerializedObject(playerSettings);
            var inputHandler = serialized.FindProperty("activeInputHandler");
            if (inputHandler != null && inputHandler.intValue != 1)
            {
                inputHandler.intValue = 1;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            string icon = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "src", "CivDle", "Icon.png"));
            if (File.Exists(icon) && !File.Exists(Path.Combine(Application.dataPath, "CivDle", "Icon.png")))
            {
                File.Copy(icon, Path.Combine(Application.dataPath, "CivDle", "Icon.png"));
                AssetDatabase.ImportAsset("Assets/CivDle/Icon.png");
            }

            var iconTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/CivDle/Icon.png");
            if (iconTexture != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTexture }, IconKind.Any);
            }
        }

        private static void ApplyRendering()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>($"{RenderingFolder}/UniversalRP.asset");
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>($"{RenderingFolder}/Renderer2D.asset");
            // Typ UniversalRenderPipelineGlobalSettings je v URP interní; stačí veřejný předek.
            var globalSettings = AssetDatabase.LoadAssetAtPath<RenderPipelineGlobalSettings>(
                $"{RenderingFolder}/UniversalRenderPipelineGlobalSettings.asset");
            if (pipeline == null || renderer == null)
            {
                throw new FileNotFoundException(
                    $"Chybí nastavení URP v {RenderingFolder} (UniversalRP.asset, Renderer2D.asset).");
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, applyExpensiveChanges: false);
                QualitySettings.renderPipeline = pipeline;
            }

            QualitySettings.SetQualityLevel(current, applyExpensiveChanges: false);

            if (globalSettings != null)
            {
                EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<UniversalRenderPipeline>(globalSettings);
            }

            // Řazení podle osy Y: budova s pivotem na jižní hraně zakryje, co stojí za ní (02 §5.1).
            var serialized = new SerializedObject(renderer);
            serialized.FindProperty("m_TransparencySortMode").intValue = (int)TransparencySortMode.CustomAxis;
            serialized.FindProperty("m_TransparencySortAxis").vector3Value = new Vector3(0f, 1f, 0f);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EnsureTiltShift((ScriptableRendererData)renderer);
        }

        /// <summary>
        /// Tilt-shift fotorežimu jako renderer feature 2D rendereru — přidá se
        /// jednou (i se záznamem v mapě features, jak to dělá inspektor URP).
        /// </summary>
        private static void EnsureTiltShift(ScriptableRendererData renderer)
        {
            var shader = Shader.Find(World.Lighting.TiltShiftFeature.ShaderName)
                ?? throw new System.InvalidOperationException($"Shader {World.Lighting.TiltShiftFeature.ShaderName} se nenašel — chybí soubor v Assets/CivDle/Shaders?");
            foreach (var existing in renderer.rendererFeatures)
            {
                if (existing is World.Lighting.TiltShiftFeature tiltShift)
                {
                    if (tiltShift.Shader != shader)
                    {
                        tiltShift.Shader = shader;
                        EditorUtility.SetDirty(tiltShift);
                    }

                    return;
                }
            }

            var feature = ScriptableObject.CreateInstance<World.Lighting.TiltShiftFeature>();
            feature.name = "TiltShift";
            feature.Shader = shader;
            AssetDatabase.AddObjectToAsset(feature, renderer);
            renderer.rendererFeatures.Add(feature);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
            var serialized = new SerializedObject(renderer);
            var map = serialized.FindProperty("m_RendererFeatureMap");
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Vrstvy řazení světa zdola nahoru (docs/unity/02-architektura.md §7.4).
        /// Unity kreslí vrstvy v pořadí, v jakém jsou v seznamu.
        /// </summary>
        public static readonly string[] SortingLayers =
        {
            "Ground", "GroundOverlay", "Roads", "Shadows", "Objects", "Air", "Weather", "Overlay", "Lights", "WorldUI",
        };

        /// <summary>
        /// Založí chybějící vrstvy a srovná pořadí podle <see cref="SortingLayers"/>
        /// (hned za <c>Default</c>). Pořadí je to, podle čeho Unity kreslí, takže
        /// nová vrstva nesmí skončit na konci seznamu. ID vrstev se nemění.
        /// </summary>
        private static void EnsureSortingLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("m_SortingLayers");
            for (int target = 0; target < SortingLayers.Length; target++)
            {
                string name = SortingLayers[target];
                int wanted = target + 1; // za Default
                int index = IndexOfLayer(layers, name);
                if (index < 0)
                {
                    layers.InsertArrayElementAtIndex(layers.arraySize);
                    index = layers.arraySize - 1;
                    var layer = layers.GetArrayElementAtIndex(index);
                    layer.FindPropertyRelative("name").stringValue = name;
                    // Stabilní ID ze jména: stejné na každém stroji, bez náhody.
                    layer.FindPropertyRelative("uniqueID").longValue = StableId(name);
                    layer.FindPropertyRelative("locked").boolValue = false;
                }

                if (index != wanted)
                {
                    layers.MoveArrayElement(index, wanted);
                }
            }

            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        private static int IndexOfLayer(SerializedProperty layers, string name)
        {
            for (int i = 0; i < layers.arraySize; i++)
            {
                if (layers.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == name)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Shadery, které hra hledá podle jména (<c>Shader.Find</c>) a nepoužívá je
        /// žádný materiál v assetech — bez tohohle by v buildu chyběly. Osvětlený
        /// sprite URP mezi nimi je kvůli tomu, že svět kreslí jen za běhu
        /// (<see cref="World.Meshes.LitSprites"/>).
        /// </summary>
        public static readonly string[] AlwaysIncludedShaders =
        {
            World.Meshes.WorldMaterials.AdditiveShader, World.Meshes.WorldMaterials.MultiplyShader, World.Meshes.LitSprites.ShaderName,
            World.Meshes.LitSprites.TerrainShaderName,
        };

        private static void EnsureAlwaysIncludedShaders()
        {
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var list = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (string name in AlwaysIncludedShaders)
            {
                var shader = Shader.Find(name);
                if (shader == null)
                {
                    throw new System.InvalidOperationException($"Shader {name} se nenašel — chybí soubor v Assets/CivDle/Shaders?");
                }

                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                    {
                        present = true;
                        break;
                    }
                }

                if (!present)
                {
                    list.InsertArrayElementAtIndex(list.arraySize);
                    list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                }
            }

            graphics.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Složka UI assetů (téma, panel, později UXML a USS).</summary>
        public const string UiFolder = "Assets/CivDle/UI";

        /// <summary>Panel UI Toolkit, který dostane kompoziční kořen.</summary>
        public const string PanelPath = UiFolder + "/CivDlePanel.asset";

        /// <summary>Katalog UXML šablon (obrazovky, HUD).</summary>
        public const string CatalogPath = UiFolder + "/CivDleUiCatalog.asset";

        /// <summary>Obsah tématu: výchozí běhové téma Unity + styly hry.</summary>
        private const string ThemeContent = "@import url(\"unity-theme://default\");\n@import url(\"civdle.uss\");\n";

        private const string ThemePath = UiFolder + "/CivDleTheme.tss";

        /// <summary>
        /// Téma (výchozí běhové téma Unity + styly hry) a panel UI Toolkit.
        /// Panel kreslí v konstantních pixelech — měřítko nastavuje hra podle
        /// nastavení hráče, stejně jako MonoGame verze.
        /// </summary>
        private static void EnsureUiAssets()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "CivDle", "UI"));
            string themeFile = Path.Combine(Application.dataPath, "..", ThemePath);
            if (!File.Exists(themeFile) || File.ReadAllText(themeFile) != ThemeContent)
            {
                File.WriteAllText(themeFile, ThemeContent);
                AssetDatabase.ImportAsset(ThemePath);
            }

            var panel = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }

            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(ThemePath);
            panel.scaleMode = UnityEngine.UIElements.PanelScaleMode.ConstantPixelSize;
            panel.scale = 1f;
            panel.clearColor = false;
            EditorUtility.SetDirty(panel);

            // Katalog šablon: všechny UXML pod Assets/CivDle/UI, seřazené podle cesty.
            var catalog = AssetDatabase.LoadAssetAtPath<CivDle.UI.UiCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CivDle.UI.UiCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            var trees = AssetDatabase.FindAssets("t:VisualTreeAsset", new[] { UiFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>)
                .Where(tree => tree != null)
                .ToList();
            catalog.SetTrees(trees);
            EditorUtility.SetDirty(catalog);
        }

        /// <summary>Složka písem (TTF + licence OFL.txt, docs/unity/02-architektura.md §8).</summary>
        public const string FontsFolder = UiFolder + "/Fonts";

        /// <summary>Hlavní písmo UI; na něj odkazuje civdle.uss (<c>:root</c>).</summary>
        public const string RegularFontAssetPath = FontsFolder + "/NotoSans-Regular-SDF.asset";

        /// <summary>
        /// Písmo UI z Noto Sans: FontAsset s dynamickým atlasem (glyfy se
        /// dopékají za běhu, v repu je jen prázdná textura), tučný řez přes
        /// tabulku vah (váha 700) a záložní písma pro znaky, které Noto Sans
        /// nemá — Symbols 2 (▸ ★ ✓ ✦ 🔒) a Math (→ ≥).
        /// </summary>
        private static void EnsureFonts()
        {
            var regular = EnsureFontAsset("NotoSans-Regular");
            var bold = EnsureFontAsset("NotoSans-Bold");
            var symbols = EnsureFontAsset("NotoSansSymbols2-Regular");
            var math = EnsureFontAsset("NotoSansMath-Regular");
            if (regular == null || bold == null)
            {
                Debug.LogWarning($"CivDle: chybí písma Noto Sans v {FontsFolder} — UI zůstane ve výchozím písmu.");
                return;
            }

            var fallbacks = new System.Collections.Generic.List<UnityEngine.TextCore.Text.FontAsset>();
            if (symbols != null)
            {
                fallbacks.Add(symbols);
            }

            if (math != null)
            {
                fallbacks.Add(math);
            }

            foreach (var asset in new[] { regular, bold })
            {
                asset.fallbackFontAssetTable = fallbacks;
                EditorUtility.SetDirty(asset);
            }

            foreach (var asset in new[] { regular, bold, symbols, math })
            {
                if (asset != null)
                {
                    var serialized = new SerializedObject(asset); // vlastnost není veřejná, pole ano
                    serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = true;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            regular.fontWeightTable[7].regularTypeface = bold; // váha 700 = tučně (-unity-font-style: bold)
            EditorUtility.SetDirty(regular);
            AssetDatabase.SaveAssets();
            ClearFontAtlases();

            // Styl odkazuje na písmo cestou; když se importoval dřív, než písmo
            // vzniklo, zůstal odkaz prázdný — import znovu ho naváže.
            AssetDatabase.ImportAsset(UiFolder + "/civdle.uss", ImportAssetOptions.ForceUpdate);
        }

        /// <summary>
        /// Zahodí glyfy dopečené za běhu. Hra v editoru je do assetu ukládá —
        /// atlas by narostl na megabajty a měnil se v gitu po každém spuštění;
        /// build je nepřibalí (<c>m_ClearDynamicDataOnBuild</c>). Volá to
        /// nastavení projektu a <see cref="FontAtlasReset"/> po konci hry.
        /// </summary>
        public static void ClearFontAtlases()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:FontAsset", new[] { FontsFolder }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null || asset.atlasPopulationMode != UnityEngine.TextCore.Text.AtlasPopulationMode.Dynamic)
                {
                    continue;
                }

                asset.ClearFontAssetData(setAtlasSizeToZero: true);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }

        /// <summary>FontAsset k TTF stejného jména (založí ho jednou, pak jen vrátí).</summary>
        private static UnityEngine.TextCore.Text.FontAsset? EnsureFontAsset(string name)
        {
            string assetPath = $"{FontsFolder}/{name}-SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.TextCore.Text.FontAsset>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontsFolder}/{name}.ttf");
            if (font == null)
            {
                return null;
            }

            // 512×512 s více atlasy: v repu malá textura, za běhu se přidávají další stránky.
            var asset = UnityEngine.TextCore.Text.FontAsset.CreateFontAsset(
                font, 64, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 512, 512,
                UnityEngine.TextCore.Text.AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: true);
            asset.name = $"{name}-SDF";
            AssetDatabase.CreateAsset(asset, assetPath);
            asset.atlasTextures[0].name = $"{name} atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = $"{name} material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private static long StableId(string name)
        {
            uint hash = 2166136261;
            foreach (char c in name)
            {
                hash = (hash ^ c) * 16777619;
            }

            return hash & 0x7FFFFFFF;
        }

        private static void EnsureScenes()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "CivDle", "Scenes"));
            foreach (string name in Scenes)
            {
                string path = $"{ScenesFolder}/{name}.unity";
                var scene = File.Exists(Path.Combine(Application.dataPath, "..", path))
                    ? EditorSceneManager.OpenScene(path, OpenSceneMode.Single)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                bool changed = !scene.IsValid() || string.IsNullOrEmpty(scene.path);
                if (Object.FindAnyObjectByType<Camera>() == null)
                {
                    CreateCamera();
                    changed = true;
                }

                // Kořen scény, který převezme služby od Boot (IGameSceneEntry, IMenuSceneEntry).
                if (name == "Boot")
                {
                    changed |= EnsureRoot<GameBootstrap>("GameBootstrap");
                    changed |= AssignPanel(Object.FindAnyObjectByType<GameBootstrap>());
                }
                else if (name == "Menu")
                {
                    changed |= EnsureRoot<MenuScene>("MenuScene");
                }
                else if (name == "Game")
                {
                    changed |= EnsureRoot<GameScene>("GameScene");
                }

                if (changed)
                {
                    EditorSceneManager.SaveScene(scene, path);
                }
            }

            EditorBuildSettings.scenes = Scenes
                .Select(name => new EditorBuildSettingsScene($"{ScenesFolder}/{name}.unity", enabled: true))
                .ToArray();
        }

        /// <summary>Dá kořeni Boot panel a katalog UI; vrací, jestli se něco změnilo.</summary>
        private static bool AssignPanel(GameBootstrap bootstrap)
        {
            var serialized = new SerializedObject(bootstrap);
            var panelField = serialized.FindProperty("_panelSettings");
            var catalogField = serialized.FindProperty("_uiCatalog");
            var panel = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelPath);
            var catalog = AssetDatabase.LoadAssetAtPath<CivDle.UI.UiCatalog>(CatalogPath);
            if (panelField.objectReferenceValue == panel && catalogField.objectReferenceValue == catalog)
            {
                return false;
            }

            panelField.objectReferenceValue = panel;
            catalogField.objectReferenceValue = catalog;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>Založí kořenový objekt s komponentou, pokud ve scéně chybí; vrací, jestli něco přidal.</summary>
        private static bool EnsureRoot<T>(string objectName) where T : Component
        {
            if (Object.FindAnyObjectByType<T>() != null)
            {
                return false;
            }

            new GameObject(objectName).AddComponent<T>();
            return true;
        }

        private static void CreateCamera()
        {
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 12f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.transform.position = new Vector3(0f, 0f, -10f);
        }
    }
}
