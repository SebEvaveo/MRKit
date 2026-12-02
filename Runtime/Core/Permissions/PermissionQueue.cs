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
    /// is dropped and reported denied, with no dialog. <c>SandboxRoom</c> (USE_SCENE) and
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

        /// <summary>
        /// Asks for <paramref name="permission"/> once the previous request is answered. Already granted: <paramref name="granted"/> runs now.
        /// <paramref name="denied"/> gets true when the user ticked "don't ask again" (only the system settings can grant it then).
        /// </summary>
        public static void Request(string permission, Action granted, Action<bool> denied = null)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission(permission))
            {
                granted?.Invoke();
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
            callbacks.PermissionGranted += _ => Done(() => p.Granted?.Invoke());
            // "Don't ask again": after a refusal Android no longer offers a rationale (the obsolete
            // PermissionDeniedAndDontAskAgain callback was unreliable, Unity says to query this instead).
            callbacks.PermissionDenied += _ => Done(() => p.Denied?.Invoke(!Permission.ShouldShowRequestPermissionRationale(p.Permission)));
            Permission.RequestUserPermission(p.Permission, callbacks);
        }

        static void Answer(Action answer)
        {
            s_Asking = false;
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
