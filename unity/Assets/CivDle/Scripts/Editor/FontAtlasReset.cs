#nullable enable
using UnityEditor;

namespace CivDle.Editor
{
    /// <summary>
    /// Po konci hry v editoru (i po PlayMode testech) vyčistí dynamické atlasy
    /// písem UI, aby assety písem v gitu zůstaly beze změny
    /// (<see cref="ProjectSetup.ClearFontAtlases"/>).
    /// </summary>
    [InitializeOnLoad]
    internal static class FontAtlasReset
    {
        static FontAtlasReset()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    ProjectSetup.ClearFontAtlases();
                }
            };
        }
    }
}
