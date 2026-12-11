using System;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SkillSouls
{
    [HarmonyPatch]
    internal static class HudPatches
    {
        private const float DiffFadeDuration = 4f;
        private const float ChaseStartDelay = 1.75f;

        private static TextMeshProUGUI PlayerXPLabel;
        private static TextMeshProUGUI XPDiffLabel;

        private static double _displayedXP;
        private static int _lastKnownTargetXP;
        private static bool _hasInitializedXP;
        private static float _chaseDelayTimer;

        private static int _pendingDelta;
        private static float _diffFadeTimer;
        private static float _XPDiffLabelXOffset;

        [HarmonyPatch(typeof(Hud), "Awake")]
        [HarmonyPostfix]
        private static void AwakePostfix(Hud __instance)
        {
            _displayedXP = 0;
            _lastKnownTargetXP = 0;
            _hasInitializedXP = false;
            _chaseDelayTimer = 0f;
            _pendingDelta = 0;
            _diffFadeTimer = 0f;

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

            PlayerXPLabel = CreateHudLabel(template, hudRoot, "SkillSoulsXPHUDLabel", 18f, new Vector2(50f, 12f), new Vector2(280f, 36f));
            if (PlayerXPLabel == null)
            {
                return;
            }

            // Second label placed to the right of PlayerXPLabel
            XPDiffLabel = CreateHudLabel(template, hudRoot, "SkillSoulsXPDiffLabel", 14f, new Vector2(220f, 17f), new Vector2(180f, 24f));
            if (XPDiffLabel != null)
            {
                XPDiffLabel.text = string.Empty;
                XPDiffLabel.alpha = 0f;
            }
        }

        private static TextMeshProUGUI CreateHudLabel(
            TMP_Text template,
            Transform parent,
            string objectName,
            float fontSize,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            GameObject statObject = UnityEngine.Object.Instantiate(template.gameObject, parent);
            statObject.name = objectName;

            // Remove any game scripts attached to the cloned object so Valheim doesn't overwrite it
            foreach (MonoBehaviour script in statObject.GetComponents<MonoBehaviour>())
            {
                if (!(script is TMP_Text))
                {
                    UnityEngine.Object.Destroy(script);
                }
            }

            TextMeshProUGUI label = statObject.GetComponent<TextMeshProUGUI>();
            if (label == null)
            {
                return null;
            }

            label.text = string.Empty;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Left;

            RectTransform rect = label.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;

            statObject.SetActive(true);
            return label;
        }

        private static float approximateNumberWidth(int num, float perCharWidth = 16f)
        {
            int digits = Mathf.Max(Mathf.FloorToInt(Mathf.Log10(num)) + 1, 1);
            int chars = digits + Mathf.FloorToInt((digits - 1) / 3);
            return chars * perCharWidth;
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
            if (player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw))
            {
                int.TryParse(raw, out targetXP);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // Snap on first read so loading into a world doesn't count up from 0 or show a startup diff
            if (!_hasInitializedXP)
            {
                _displayedXP = targetXP;
                _lastKnownTargetXP = targetXP;
                _chaseDelayTimer = 0f;
                _hasInitializedXP = true;
            }
            else if (targetXP != _lastKnownTargetXP)
            {
                // True only if already waiting on a delay or already chasing toward the previous target
                bool alreadyChasingOrDelayed = _chaseDelayTimer > 0f || Math.Abs(_lastKnownTargetXP - _displayedXP) > 1.5;

                int stepDelta = targetXP - _lastKnownTargetXP;
                _lastKnownTargetXP = targetXP;

                if (!alreadyChasingOrDelayed)
                {
                    _chaseDelayTimer = ChaseStartDelay;
                }

                // If previous delta had already finished fading, start fresh; otherwise stack
                if (_diffFadeTimer <= 0f)
                {
                    _pendingDelta = stepDelta;
                }
                else
                {
                    _pendingDelta += stepDelta;
                }

                // Reset fade timer whenever a new XP change arrives
                _diffFadeTimer = DiffFadeDuration;
                _XPDiffLabelXOffset = Mathf.Max(approximateNumberWidth(targetXP), approximateNumberWidth((int)Math.Round(_displayedXP))) + 90f;
            }

            if (_chaseDelayTimer > 0f)
            {
                _chaseDelayTimer = Mathf.Max(0f, _chaseDelayTimer - dt);
            }
            else
            {
                // Chase targetXP on the main label
                double diff = targetXP - _displayedXP;
                var absDiff = Math.Abs(diff);
                if (absDiff > 1.5f)
                {
                    var curveSpeed = (absDiff * 3.25) + 10;
                    var oneSecondFloor = absDiff / 1.0f;
                    var speed = Math.Max(curveSpeed, oneSecondFloor);
                    var maxDelta = speed * dt;
                    if (absDiff <= maxDelta) {
                        _displayedXP = targetXP;
                    } else {
                        _displayedXP += Math.Sign(diff) * maxDelta;
                    }
                }
                else
                {
                    _displayedXP = targetXP;
                }
            }

            int shownXP = (int)Math.Round(_displayedXP);
            PlayerXPLabel.text = $"<color=#fc5>☀ {shownXP:N0}";

            UpdateDiffLabel(dt, _XPDiffLabelXOffset);
        }

        private static void UpdateDiffLabel(float dt, float offset)
        {
            if (XPDiffLabel == null)
            {
                return;
            }

            XPDiffLabel.rectTransform.anchoredPosition = new Vector2(offset, XPDiffLabel.rectTransform.anchoredPosition.y);
            if (_diffFadeTimer > 0f && _pendingDelta != 0)
            {
                _diffFadeTimer = Mathf.Max(0f, _diffFadeTimer - dt);

                string sign = _pendingDelta > 0 ? "+" : "-";
                string hexColor = _pendingDelta > 0 ? "#fc5" : "#f66";
                int absDelta = Mathf.Abs(_pendingDelta);

                XPDiffLabel.text = $"<color={hexColor}>{sign}{absDelta:N0}";
                XPDiffLabel.alpha = Mathf.Clamp01(_diffFadeTimer / DiffFadeDuration);

                if (_diffFadeTimer <= 0f)
                {
                    _pendingDelta = 0;
                    XPDiffLabel.text = string.Empty;
                }
            }
            else
            {
                XPDiffLabel.alpha = 0f;
            }
        }
    }
}
