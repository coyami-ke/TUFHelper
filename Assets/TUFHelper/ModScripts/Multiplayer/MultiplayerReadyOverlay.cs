using System;
using UnityEngine;

namespace TUFHelper.Multiplayer
{
    internal sealed class MultiplayerReadyOverlay : MonoBehaviour
    {
        private static MultiplayerReadyOverlay instance;
        public static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("Multiplayer countdown"); DontDestroyOnLoad(go);
            instance = go.AddComponent<MultiplayerReadyOverlay>();
        }
        private void LateUpdate()
        {
            var session = SteamMultiplayerSession.Instance;
            if (session?.MatchActive != true) { Destroy(gameObject); return; }
            if (!ADOBase.isScnGame) return;
            var ui = scrUIController.instance; if (ui == null) return;
            // Reuse the original game's prompt and font, without an extra top banner.
            if (ui.txtPressToStart != null)
                ui.txtPressToStart.text = session.Phase == "countdown" && !session.HasLocalResult
                    ? string.Format(MultiplayerText.Get("{0}초 후에 시작됩니다"), Mathf.Clamp(Mathf.CeilToInt(session.SecondsUntilStart), 1, 3)) : "";
            if (!session.HasLocalResult) return;
            if (ui.txtCongrats != null) ui.txtCongrats.text = "";
            if (ui.txtAprilCongrats != null) ui.txtAprilCongrats.text = "";
        }
        private void OnDestroy() { if (instance == this) instance = null; }
    }
}
