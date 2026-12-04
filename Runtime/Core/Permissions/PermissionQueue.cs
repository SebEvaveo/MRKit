using System;
using System.Collections.Generic;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Evaveo.MRKit.Permissions
{
    /// <summary>
    /// Asks Android runtime permissions one at a time.
    /// <para>
    /// Android shows a single permission dialog at a time: a request made while another one is on screen
    /// is dropped and reported denied, with no dialog. <c>RoomScan</c> (USE_SCENE) and
    /// <c>WifiAwareLink</c> (NEARBY_WIFI_DEVICES) both ask at startup, so on a fresh headset one of the two
    /// was silently refused. Every runtime request goes through here instead.
    /// </para>
    /// </summary>
    public static class PermissionQueue
    {
        readonly struct Pending
        {
            public readonly string Permission;
            public readonly Action Granted;
            public readonly Action<bool> Denied;

            public Pending(string permission, Action granted, Action<bool> denied)
            {
                Permission = permission;
                Granted = granted;
                Denied = denied;
            }
        }

        static readonly Queue<Pending> s_Queue = new();
        static bool s_Asking;
        // Refus de cette session (true = « ne plus demander ») : une permission refusée n'est plus redemandée d'elle-même.
        // Sans ça, une demande refaite à chaque retour de pause rouvre la fenêtre système, qui remet l'app en pause :
        // boucle infinie (Hub du 2026-12-03 : 4 fois par seconde, image qui clignote, plus de passthrough).
        static readonly Dictionary<string, bool> s_Denied = new();

        /// <summary>Une fenêtre d'autorisation système est ouverte (l'app passe en pause à cause d'elle).</summary>
        public static bool IsAsking => s_Asking;

        /// <summary>Instant (temps réel) de la dernière réponse à une fenêtre d'autorisation, -1 si aucune.</summary>
        public static float LastAnsweredAt { get; private set; } = -1f;

        /// <summary>
        /// Asks for <paramref name="permission"/> once the previous request is answered. Already granted: <paramref name="granted"/> runs now.
        /// <paramref name="denied"/> gets true when the user ticked "don't ask again" (only the system settings can grant it then).
        /// </summary>
        /// <param name="askAgain">
        /// Redemander même si l'utilisateur a déjà refusé pendant cette session (action explicite : un bouton). Sans
        /// effet après « ne plus demander » : seuls les Paramètres du casque peuvent alors l'accorder.
        /// </param>
        public static void Request(string permission, Action granted, Action<bool> denied = null, bool askAgain = false)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission(permission))
            {
                s_Denied.Remove(permission);
                granted?.Invoke();
                return;
            }
            if (s_Denied.TryGetValue(permission, out var forGood) && (forGood || !askAgain))
            {
                // Déjà refusée : réponse immédiate, sans rouvrir la fenêtre système.
                denied?.Invoke(forGood);
                return;
            }
            s_Queue.Enqueue(new Pending(permission, granted, denied));
            Next();
#else
            granted?.Invoke();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static void Next()
        {
            if (s_Asking || s_Queue.Count == 0)
                return;
            var p = s_Queue.Dequeue();
            if (Permission.HasUserAuthorizedPermission(p.Permission))
            {
                p.Granted?.Invoke();
                Next();
                return;
            }

            s_Asking = true;
            UnityEngine.Debug.Log($"[PermissionQueue] asking the user for {p.Permission}...");
            var answered = false;
            void Done(Action answer)
            {
                if (answered)
                    return;   // One answer per request, whichever callbacks the platform fires.
                answered = true;
                Answer(answer);
            }

            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => Done(() => { s_Denied.Remove(p.Permission); p.Granted?.Invoke(); });
            // "Don't ask again": after a refusal Android no longer offers a rationale (the obsolete
            // PermissionDeniedAndDontAskAgain callback was unreliable, Unity says to query this instead).
            callbacks.PermissionDenied += _ => Done(() =>
            {
                var forGood = !Permission.ShouldShowRequestPermissionRationale(p.Permission);
                s_Denied[p.Permission] = forGood;
                p.Denied?.Invoke(forGood);
            });
            Permission.RequestUserPermission(p.Permission, callbacks);
        }

        static void Answer(Action answer)
        {
            s_Asking = false;
            LastAnsweredAt = UnityEngine.Time.realtimeSinceStartup;
            try
            {
                answer();
            }
            finally
            {
                Next();
            }
        }
#endif
    }
}
