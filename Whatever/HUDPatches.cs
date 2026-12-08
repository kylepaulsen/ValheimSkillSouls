using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Whatever
{
    [HarmonyPatch]
    internal static class HudPatches
    {
        private static TextMeshProUGUI PlayerXPLabel;
        private static float _displayedXP;
        private static bool _hasInitializedXP;

        [HarmonyPatch(typeof(Hud), "Awake")]
        [HarmonyPostfix]
        private static void AwakePostfix(Hud __instance)
        {
            _displayedXP = 0f;
            _hasInitializedXP = false;

            // Grab an existing TMP label so we inherit a valid font & shader
            TMP_Text template = __instance.m_staminaText ?? __instance.GetComponentInChildren<TMP_Text>(true);
            if (template == null)
            {
                return;
            }

            // Direct child named "hudroot" under Hud, with fallback to Hud itself
            Transform hudRoot = __instance.transform.Find("hudroot");
            if (hudRoot == null)
            {
                hudRoot = __instance.transform;
            }

            GameObject statObject = Object.Instantiate(template.gameObject, hudRoot);
            statObject.name = "SkillSoulsXPHUDLabel";

            // Remove any game scripts attached to the cloned object so Valheim doesn't overwrite it
            foreach (MonoBehaviour script in statObject.GetComponents<MonoBehaviour>())
            {
                if (!(script is TMP_Text))
                {
                    Object.Destroy(script);
                }
            }

            PlayerXPLabel = statObject.GetComponent<TextMeshProUGUI>();
            if (PlayerXPLabel == null)
            {
                return;
            }

            PlayerXPLabel.text = "Hello World";
            PlayerXPLabel.fontSize = 18f;
            PlayerXPLabel.alignment = TextAlignmentOptions.Left;

            RectTransform rect = PlayerXPLabel.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(50f, 16f);
            rect.sizeDelta = new Vector2(280f, 28f);

            statObject.SetActive(true);
        }

        [HarmonyPatch(typeof(Hud), "Update")]
        [HarmonyPostfix]
        private static void UpdatePostfix(Hud __instance)
        {
            if (PlayerXPLabel == null || Player.m_localPlayer == null)
            {
                return;
            }

            var player = Player.m_localPlayer;
            int targetXP = 0;
            if (player.m_customData.TryGetValue(Whatever.PlayerXPKey, out string raw))
            {
                int.TryParse(raw, out targetXP);
            }

            float delta = targetXP - _displayedXP;

            // Snap on first read so loading into a world doesn't count up from 0
            if (!_hasInitializedXP)
            {
                _displayedXP = targetXP;
                _hasInitializedXP = true;
            }
            else if (Mathf.Abs(delta) > 1.5f)
            {
                float diff = Mathf.Abs(delta);

                // ~3.0s for a 100,000 gap; >= diff / 1.0f keeps small diffs under ~1s
                float curveSpeed = (diff * 3.25f) + 10f;
                float oneSecondFloor = diff / 1.0f;
                float speed = Mathf.Max(curveSpeed, oneSecondFloor);

                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                _displayedXP = Mathf.MoveTowards(_displayedXP, targetXP, speed * dt);
            }
            else
            {
                _displayedXP = targetXP;
            }

            int shownXP = Mathf.RoundToInt(_displayedXP);
            PlayerXPLabel.text = $"<color=#fc5>☀ {shownXP:N0}";
        }
    }
}
