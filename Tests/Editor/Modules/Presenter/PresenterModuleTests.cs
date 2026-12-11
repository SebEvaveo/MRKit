using Evabox;
using NUnit.Framework;
using UnityEngine;

namespace Evaveo.MRKit.Presenter.Tests
{
    public class PresenterModuleTests
    {
        [Test]
        public void Config_CreatesModule_WithMatchingId()
        {
            var config = new PresenterConfig();
            Assert.AreEqual(config.ModuleId, config.CreateModule().Id);
        }

        [Test]
        public void Config_WithoutPrefab_IsInvalid()
        {
            Assert.IsNotNull(new PresenterConfig().Validate());
        }

        static readonly Rect Top = new Rect(-1f, -0.5f, 2f, 1f);

        [Test]
        public void Spot_PresenterEdge_IsOutsideMinusZ_FacingTable()
        {
            var p = PresenterLayout.Position(Top, new PresenterSpot(TableEdge.Presenter, 0f, 0.3f), out float yaw);
            Assert.AreEqual(0f, p.x, 1e-5f);
            Assert.AreEqual(-0.8f, p.y, 1e-5f);
            Assert.AreEqual(0f, yaw, 1e-5f);
        }

        [Test]
        public void Spot_Along_GoesToCorners_SeenFromOutside()
        {
            // Bord du présentateur, face à +Z : la gauche est -X.
            Assert.AreEqual(-1f, PresenterLayout.Position(Top, new PresenterSpot(TableEdge.Presenter, -1f, 0f), out _).x, 1e-5f);
            // Bord opposé, face à -Z : la gauche est +X.
            Assert.AreEqual(1f, PresenterLayout.Position(Top, new PresenterSpot(TableEdge.Opposite, -1f, 0f), out _).x, 1e-5f);
            // Bord gauche (-X), face à +X : la gauche est +Z.
            Assert.AreEqual(0.5f, PresenterLayout.Position(Top, new PresenterSpot(TableEdge.Left, -1f, 0f), out _).y, 1e-5f);
            // Bord droit (+X), face à -X : la gauche est -Z.
            Assert.AreEqual(-0.5f, PresenterLayout.Position(Top, new PresenterSpot(TableEdge.Right, -1f, 0f), out _).y, 1e-5f);
        }

        [Test]
        public void Spot_EveryEdge_FacesTableCentre()
        {
            foreach (TableEdge e in System.Enum.GetValues(typeof(TableEdge)))
            {
                var p = PresenterLayout.Position(Top, new PresenterSpot(e, 0f, 0.4f), out float yaw);
                Assert.AreEqual(0f, Mathf.DeltaAngle(yaw, PresenterLayout.YawTowards(p, Top.center)), 1e-3f, e.ToString());
            }
        }

        [Test]
        public void Voices_Name_IsNormalized()
        {
            Assert.AreEqual("VO_LeNotable_03_fr", PresenterVoices.Name("le notable", 3, "fr-FR"));
            Assert.IsTrue(PresenterVoices.IsNormalized("VO_Notable_01_en"));
            Assert.IsFalse(PresenterVoices.IsNormalized("temp_ElevenLabs_Guillaume"));
            Assert.AreEqual("en", PresenterVoices.LanguageOf("VO_Notable_01_en"));
            Assert.AreEqual("Medecin", PresenterVoices.Clean("Médecin"));
        }

        [Test]
        public void Voices_Sapi_IsDetectedAndConverted()
        {
            const string sapi = "0;0;100\n137;21;100\n274;3;145\n";
            Assert.IsTrue(PresenterVoices.IsSapi(sapi));
            Assert.IsFalse(PresenterVoices.IsSapi("Bonjour ! Bienvenue."));
            var keys = PresenterVoices.FromSapi(sapi, 0.838f);
            Assert.AreEqual(EvaboxViseme.PP, keys[1].viseme);    // SAPI 21 (p b m)
            Assert.AreEqual(EvaboxViseme.OH, keys[2].viseme);    // SAPI 3 (ao)
            Assert.AreEqual(0.274f * 2f, keys[2].time, 1e-3f);   // recalé : fin SAPI 0,419 s → 0,838 s
            Assert.AreEqual(EvaboxViseme.Sil, keys[keys.Count - 1].viseme);
        }

        [Test]
        public void Beat_PicksLineOfCurrentLanguage()
        {
            var fr = ScriptableObject.CreateInstance<EvaboxVisemeTrack>();
            var en = ScriptableObject.CreateInstance<EvaboxVisemeTrack>();
            fr.language = "fr"; en.language = "en";
            fr.clip = en.clip = AudioClip.Create("t", 100, 1, 8000, false);
            var beat = new PresenterBeat { lines = new[] { fr, en } };
            Assert.AreSame(en, beat.LineFor("en-GB"));
            Assert.AreSame(fr, beat.LineFor("mt"));
            Object.DestroyImmediate(fr.clip);
            Object.DestroyImmediate(fr);
            Object.DestroyImmediate(en);
        }
    }
}
