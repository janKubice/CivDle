#nullable enable
using System.IO;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Archiv měst (endgame.md C3; převod MonoGame <c>ArchiveScreen</c>):
    /// města odložená Novou hrou+. Kterékoli jde vrátit do hlavního slotu —
    /// to, co se právě hrálo, se samo archivuje, takže výměna nikdy nic nesmaže.
    /// Archivované město se po návratu nedohání offline.
    /// </summary>
    public sealed class ArchiveScreen : DialogScreen
    {
        private string? _status;

        public ArchiveScreen(UiContext ui)
            : base(ui, 620f)
        {
            Rebuild();
        }

        public override bool IsOverlay => false;

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["archive.title"]);
            Line(Body, loc["archive.desc"], UiPalette.Text);
            var list = RememberScroll(320f);
            foreach (string path in Ui.Saves.ArchivedFiles())
            {
                string captured = path;
                var button = SmallButton(list, loc.Format("archive.play", Path.GetFileNameWithoutExtension(path)), () =>
                {
                    _status = Ui.Flow.RestoreArchive(captured);
                    if (_status != null)
                    {
                        Rebuild();
                    }
                });
                button.style.marginBottom = 6f;
            }

            Body.Add(list);
            if (_status != null)
            {
                Line(Body, _status, UiPalette.Bad);
            }

            AddButton(loc["newgame.back"], Close);
        }
    }
}
