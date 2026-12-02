using System.Globalization;
using System.Text;
using Evaveo.MRKit.Core.Modules;
using UnityEditor;
using UnityEngine;

namespace Evaveo.MRKit.Hands.Editor
{
    /// <summary>
    /// Live tuning of the physics hands on a headset build, over the local Wi-Fi (see <see cref="HandsLiveTuning"/>).
    /// Edit PF_PhysicsHands as usual (Inspector: PhysicsHands numbers, each joint's type / locks / limits): every
    /// change is saved in the prefab AND sent to the headset, which applies it at once on the real hand.
    /// </summary>
    public sealed class HandsLiveTuningWindow : EditorWindow
    {
        const string k_Prefab = "Packages/com.evaveo.mrkit/Runtime/Modules/Hands/Prefabs/PF_PhysicsHands.prefab";

        ILineLink m_Link;
        string m_Last = string.Empty;
        double m_NextCheck;
        string m_Status = "Déconnecté";
        int m_Sent;

        [MenuItem("MRKit/Mains physiques/Réglage en direct (Wi-Fi)")]
        static void Open() => GetWindow<HandsLiveTuningWindow>("Mains en direct");

        void OnDisable() => Disconnect();

        void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "1. Casque et PC sur le même Wi-Fi, build lancé sur le casque.\n" +
                "2. Connecter, puis modifier PF_PhysicsHands dans l'Inspector : chaque changement part au casque " +
                "et reste enregistré dans le prefab.", MessageType.Info);
            EditorGUILayout.LabelField("État", m_Status);
            EditorGUILayout.LabelField("Envois", m_Sent.ToString());
            using (new EditorGUILayout.HorizontalScope())
            {
                if (m_Link == null)
                {
                    if (GUILayout.Button("Connecter"))
                        Connect();
                }
                else
                {
                    if (GUILayout.Button("Déconnecter"))
                        Disconnect();
                    if (GUILayout.Button("Renvoyer tout"))
                        m_Last = string.Empty;
                }
                if (GUILayout.Button("Ouvrir le prefab"))
                    AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(k_Prefab));
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Enregistrer le suivi des mains (pour mesurer dans l'Editor)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Pendant l'enregistrement : main libre immobile, gestes lents puis rapides, poing / ouvrir, pincer, " +
                "poser la main à plat sur la table et appuyer, saisir un aliment. Fichier dans Library/HandRecordings, " +
                "mesuré par le test HandsReplayTests.", MessageType.None);
            using (new EditorGUI.DisabledScope(m_Link == null || !m_Link.Connected || m_Recording != null))
            using (new EditorGUILayout.HorizontalScope())
            {
                m_RecordSeconds = EditorGUILayout.IntSlider("Durée (s)", m_RecordSeconds, 5, 60);
                if (GUILayout.Button("Enregistrer", GUILayout.Width(100)))
                    StartRecording();
            }
            if (!string.IsNullOrEmpty(m_RecordStatus))
                EditorGUILayout.LabelField(m_RecordStatus, EditorStyles.wordWrappedLabel);
        }

        // ------------------------------------------------------------ recording

        public static string RecordingsFolder => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Library", "HandRecordings"));

        int m_RecordSeconds = 20;
        System.IO.StreamWriter m_Recording;
        string m_RecordingPath;
        int m_RecordedLines;
        string m_RecordStatus;

        void StartRecording()
        {
            System.IO.Directory.CreateDirectory(RecordingsFolder);
            m_RecordingPath = System.IO.Path.Combine(RecordingsFolder, $"hands-{System.DateTime.Now:yyyyMMdd-HHmmss}.txt");
            m_Recording = new System.IO.StreamWriter(m_RecordingPath);
            m_RecordedLines = 0;
            m_RecordStatus = $"Enregistrement {m_RecordSeconds} s… fais les gestes maintenant.";
            m_Link.Send($"R|{m_RecordSeconds}");
        }

        void OnLine(string line)
        {
            if (m_Recording == null)
                return;
            if (line.StartsWith("H|"))
                m_Recording.WriteLine("#" + line);
            else if (line.StartsWith("S|"))
            {
                m_Recording.WriteLine(line.Substring(2));
                m_RecordedLines++;
            }
            else if (line.StartsWith("E|"))
            {
                m_Recording.Dispose();
                m_Recording = null;
                m_RecordStatus = $"Enregistré : {m_RecordedLines} échantillons -> {m_RecordingPath}";
                Debug.Log("[Mains en direct] " + m_RecordStatus);
            }
            Repaint();
        }

        void Connect()
        {
            m_Link = LineLinks.Create(HandsLiveTuning.Service, HandsLiveTuning.BeaconPort, HandsLiveTuning.TcpPort,
                message => Debug.Log("[Mains en direct] " + message));
            m_Link.StartClient();
            m_Last = string.Empty;
            EditorApplication.update += Tick;
        }

        void Disconnect()
        {
            EditorApplication.update -= Tick;
            m_Link?.Stop();
            m_Link = null;
            if (m_Recording != null)
            {
                m_Recording.Dispose();
                m_Recording = null;
                m_RecordStatus = $"Coupé en cours : {m_RecordedLines} échantillons gardés -> {m_RecordingPath}";
            }
            m_Status = "Déconnecté";
            Repaint();
        }

        void Tick()
        {
            if (m_Link == null)
                return;
            m_Link.Pump();
            while (m_Link.TryReceive(out _, out var received))
                OnLine(received);
            var status = m_Link.Connected ? $"Connecté au casque {m_Link.HostAddress}" : "Recherche du casque…";
            if (status != m_Status)
            {
                m_Status = status;
                if (m_Link.Connected)
                    m_Last = string.Empty;   // New connection: send everything.
                Repaint();
            }
            if (!m_Link.Connected || EditorApplication.timeSinceStartup < m_NextCheck)
                return;
            m_NextCheck = EditorApplication.timeSinceStartup + 0.25;
            var snapshot = Snapshot();
            if (snapshot == null || snapshot == m_Last)
                return;
            m_Last = snapshot;
            foreach (var line in snapshot.Split('\n'))
                m_Link.Send(line);
            m_Sent++;
            Repaint();
        }

        /// <summary>The prefab as it is now (open in prefab mode: the stage being edited), as protocol lines.</summary>
        static string Snapshot()
        {
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            var root = stage != null && stage.assetPath == k_Prefab ? stage.prefabContentsRoot : AssetDatabase.LoadAssetAtPath<GameObject>(k_Prefab);
            if (root == null)
                return null;
            var hands = root.GetComponentInChildren<PhysicsHands>(true);
            if (hands == null)
                return null;
            var c = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            var property = new SerializedObject(hands).GetIterator();
            for (var enter = true; property.NextVisible(enter); enter = false)
            {
                var value = property.propertyType switch
                {
                    SerializedPropertyType.Float => property.floatValue.ToString("R", c),
                    SerializedPropertyType.Integer => property.intValue.ToString(c),
                    SerializedPropertyType.Boolean => property.boolValue ? "1" : "0",
                    _ => null,
                };
                if (value != null)
                    text.Append("F|").Append(property.name).Append('|').Append(value).Append('\n');
            }
            foreach (var body in hands.GetComponentsInChildren<ArticulationBody>(true))
            {
                if (body.isRoot)
                    continue;
                var path = AnimationUtility.CalculateTransformPath(body.transform, hands.transform);
                text.Append("J|").Append(path)
                    .Append('|').Append((int)body.jointType)
                    .Append('|').Append((int)body.twistLock).Append('|').Append((int)body.swingYLock).Append('|').Append((int)body.swingZLock)
                    .Append('|').Append(body.xDrive.lowerLimit.ToString("R", c)).Append('|').Append(body.xDrive.upperLimit.ToString("R", c))
                    .Append('|').Append(body.yDrive.lowerLimit.ToString("R", c)).Append('|').Append(body.yDrive.upperLimit.ToString("R", c))
                    .Append('|').Append(body.zDrive.lowerLimit.ToString("R", c)).Append('|').Append(body.zDrive.upperLimit.ToString("R", c))
                    .Append('\n');
            }
            text.Append('A');
            return text.ToString();
        }
    }
}
