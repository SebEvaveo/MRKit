using TMPro;

namespace Evaveo.MRKit.Localization
{
    /// <summary>
    /// TextMeshPro texts (3D keys, labels in the scene): the text goes through <see cref="ArabicShaper.ForTmp"/> and the
    /// language's TMP font (sheet of the XP, else the language's) replaces the text's own when one is given.
    /// </summary>
    public static class LocTmp
    {
        /// <summary>Shows <paramref name="text"/> (already translated) on <paramref name="label"/> in the current language.</summary>
        public static void Set(TMP_Text label, string text)
        {
            if (label == null)
                return;
            var font = KitLoc.TmpFont;
            if (font != null && label.font != font)
                label.font = font;
            label.text = ArabicShaper.ForTmp(text);
        }

        /// <summary>Text of <paramref name="key"/> of <paramref name="table"/> on <paramref name="label"/>.</summary>
        public static void Set(TMP_Text label, string table, string key) => Set(label, KitLoc.Get(table, key));
    }
}
