using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SkillSouls
{
    [HarmonyPatch(typeof(SkillsDialog), nameof(SkillsDialog.Setup))]
    public static class SkillsDialogRowControlsPatch
    {
        private const float ExtraRowHeight = 36f;
        private const float StripHeight = 22f;
        private const float StripBottomMargin = 4f;
        private const float HorizontalEdgeMargin = 6f;
        private const float ButtonWidth = 24f;
        private const float LabelGap = 6f;

        private const string VanillaGroupName = "Mod_VanillaGroup";
        private const string ControlsGroupName = "Mod_ControlsGroup";

        private static readonly Dictionary<int, float> BaseRowHeights = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> BaseSpacings = new Dictionary<int, float>();
        private static Dictionary<Skills.SkillType, int> currentSkillLevels = new Dictionary<Skills.SkillType, int>();
        private static Dictionary<Skills.SkillType, int> stagedSkillDeltas = new Dictionary<Skills.SkillType, int>();
        private static int totalStagedCost = 0;

        [HarmonyPostfix]
        private static void Postfix(SkillsDialog __instance, Player player)
        {
            if (__instance == null || player == null)
                return;

            var skills = player.GetSkills();
            if (skills == null)
                return;

            var skillsFrame = __instance.transform.Find("SkillsFrame");

            List<Skills.Skill> skillList = skills.GetSkillList();
            var tr = Traverse.Create(__instance);
            List<GameObject> elements = tr.Field<List<GameObject>>("m_elements").Value;
            if (skillList == null || elements == null || skillsFrame == null)
                return;

            int currentXP = 0;
            if (player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw)) {
                int.TryParse(raw, out currentXP);
            }

            TMP_Text frameRefTmp = __instance.GetComponentInChildren<TMP_Text>(true);
            RectTransform frameRect = skillsFrame as RectTransform;
            TMP_Text frameExpLabel = EnsureTextLabel(frameRect, "Mod_SkillsFrameExpLabel", frameRefTmp);
            frameExpLabel.alignment = TextAlignmentOptions.Right;
            RectTransform labelRect = frameExpLabel.rectTransform;
            labelRect.anchorMin = new Vector2(0f, 1f);
            labelRect.anchorMax = new Vector2(0f, 1f);
            labelRect.pivot = new Vector2(0f, 1f);
            labelRect.sizeDelta = new Vector2(90f, 45f);
            labelRect.anchoredPosition = new Vector2(0f, 0f);
            frameExpLabel.text = $"☀ {currentXP:N0}";
            frameExpLabel.fontSize = 17f;

            totalStagedCost = 0;

            int instanceId = __instance.GetInstanceID();
            float spacing = tr.Field<float>("m_spacing").Value;
            if (!BaseSpacings.ContainsKey(instanceId))
                BaseSpacings[instanceId] = spacing;

            float baseSpacing = BaseSpacings[instanceId];
            float rowMargin = -8f;
            float effectiveSpacing = Mathf.Max(baseSpacing, 40f + rowMargin + ExtraRowHeight);

            int count = Mathf.Min(skillList.Count, elements.Count);
            for (int i = 0; i < count; i++)
            {
                Skills.Skill skill = skillList[i];
                GameObject row = elements[i];
                if (row == null || !row.activeSelf)
                    continue;

                RectTransform rowRect = row.transform as RectTransform;
                if (rowRect != null)
                {
                    int rowKey = row.GetInstanceID();
                    if (!BaseRowHeights.ContainsKey(rowKey))
                        BaseRowHeights[rowKey] = rowRect.rect.height;

                    // Expand downward from top edge so extra space sits below existing UI
                    Vector2 pivot = rowRect.pivot;
                    pivot.y = 1f;
                    rowRect.pivot = pivot;

                    float targetHeight = BaseRowHeights[rowKey] + ExtraRowHeight;
                    rowRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
                    rowRect.anchoredPosition = new Vector2(rowRect.anchoredPosition.x, -i * effectiveSpacing);

                    EnsureVanillaGroup(row.transform, rowRect);
                }

                RectTransform controlsGroup = EnsureControlsGroup(row.transform);

                Skills.SkillType skillType = skill.m_info.m_skill;
                int level = Mathf.FloorToInt(skill.m_level);

                currentSkillLevels[skillType] = level;
                stagedSkillDeltas[skillType] = 0;

                int nextLevelCost = GetUpgradeCost(level);
                TMP_Text refTmp = row.transform.GetComponentInChildren<TMP_Text>(true);

                Button minusBtn = EnsureSideButton(controlsGroup, "Mod_MinusBtn", "-", isLeft: true, refTmp);
                Button plusBtn = EnsureSideButton(controlsGroup, "Mod_PlusBtn", "+", isLeft: false, refTmp);
                TMP_Text costText = EnsureTextLabel(controlsGroup, "Mod_CostText", refTmp);
                Button applyBtn = EnsureApplyButton(skillsFrame, frameRefTmp, () => ApplyStagedSkills(__instance, player));

                costText.text = level >= 100 ? "MAX" : $"Lv. {level}                ☀ {nextLevelCost:N0}";

                SetButtonInteractable(minusBtn, false);
                SetButtonInteractable(plusBtn, level < 100);

                minusBtn.onClick.RemoveAllListeners();
                minusBtn.onClick.AddListener(() => AdjustSkill(row, costText, frameExpLabel, minusBtn, plusBtn, player, skillType, -1));

                plusBtn.onClick.RemoveAllListeners();
                plusBtn.onClick.AddListener(() => AdjustSkill(row, costText, frameExpLabel, minusBtn, plusBtn, player, skillType, 1));
            }

            UpdatePlusButtons(__instance, player);

            RectTransform listRoot = tr.Field<RectTransform>("m_listRoot").Value;
            float baseListSize = tr.Field<float>("m_baseListSize").Value;
            if (listRoot != null)
            {
                float totalHeight = Mathf.Max(baseListSize, skillList.Count * effectiveSpacing + ExtraRowHeight);
                listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, totalHeight);
            }

            ScrollRect scrollRect = tr.Field<ScrollRect>("skillListScrollRect").Value;
            Scrollbar scrollbar = tr.Field<Scrollbar>("scrollbar").Value;
            // if (scrollRect != null)
            // {
            //     scrollRect.scrollSensitivity = 30f;
            //     scrollRect.movementType = ScrollRect.MovementType.Clamped;
            // }
            if (scrollRect != null && scrollbar != null && listRoot != null)
            {
                RectTransform scrollRectTransform = scrollRect.transform as RectTransform;
                if (scrollRectTransform != null && listRoot.rect.height > 0f)
                    scrollbar.size = scrollRectTransform.rect.height / listRoot.rect.height;
            }
        }

        private static RectTransform EnsureControlsGroup(Transform rowTransform)
        {
            Transform existing = rowTransform.Find(ControlsGroupName);
            RectTransform groupRect;

            if (existing != null)
            {
                groupRect = existing as RectTransform;
            }
            else
            {
                var groupGo = new GameObject(ControlsGroupName, typeof(RectTransform));
                groupGo.transform.SetParent(rowTransform, false);
                groupRect = groupGo.GetComponent<RectTransform>();
            }

            // Span the full width of the row along the bottom margin
            groupRect.anchorMin = new Vector2(0f, 0f);
            groupRect.anchorMax = new Vector2(1f, 0f);
            groupRect.pivot = new Vector2(0.5f, 0f);
            groupRect.anchoredPosition = new Vector2(0f, StripBottomMargin);
            groupRect.sizeDelta = new Vector2(0f, StripHeight);

            return groupRect;
        }

        private static RectTransform EnsureVanillaGroup(Transform rowTransform, RectTransform rowRect)
        {
            int rowKey = rowRect.gameObject.GetInstanceID();
            float baseHeight = BaseRowHeights.TryGetValue(rowKey, out float h) ? h : rowRect.rect.height;

            Transform existing = rowTransform.Find(VanillaGroupName);
            if (existing != null)
            {
                RectTransform existingRect = existing as RectTransform;
                existingRect.anchorMin = new Vector2(0f, 1f);
                existingRect.anchorMax = new Vector2(1f, 1f);
                existingRect.pivot = new Vector2(0f, 1f);
                existingRect.sizeDelta = new Vector2(0f, baseHeight);
                existingRect.anchoredPosition = new Vector2(0f, -8f);
                return existingRect;
            }

            // Collect existing children first before mutating child hierarchy
            var toMove = new List<Transform>();
            for (int i = 0; i < rowTransform.childCount; i++)
            {
                Transform child = rowTransform.GetChild(i);
                if (child.name == VanillaGroupName ||
                    child.name == ControlsGroupName ||
                    child.name.StartsWith("Mod_") ||
                    child.name == "bkg")
                    continue;
                toMove.Add(child);
                if (child.name == "currentlevel")
                {
                    child.gameObject.SetActive(false);
                }
            }

            var groupGo = new GameObject(VanillaGroupName, typeof(RectTransform));
            var groupRect = groupGo.GetComponent<RectTransform>();
            groupRect.SetParent(rowTransform, false);

            groupRect.anchorMin = new Vector2(0f, 1f);
            groupRect.anchorMax = new Vector2(1f, 1f);
            groupRect.pivot = new Vector2(0f, 1f);
            groupRect.sizeDelta = new Vector2(0f, baseHeight);
            groupRect.anchoredPosition = new Vector2(0f, -8f);

            // Preserve local positions relative to the top-left of the group
            for (int i = 0; i < toMove.Count; i++)
            {
                toMove[i].SetParent(groupRect, worldPositionStays: false);
            }

            groupRect.SetSiblingIndex(1);
            return groupRect;
        }

        private static int GetUpgradeCost(int currentLevel)
        {
            return Mathf.RoundToInt(30f + 5.4f * Mathf.Pow(currentLevel, 2.58f));
        }

        private static Button EnsureSideButton(
            RectTransform parentRect,
            string objName,
            string label,
            bool isLeft,
            TMP_Text refTmp)
        {
            Transform existing = parentRect.Find(objName);
            Button btn;
            RectTransform rect;

            if (existing != null)
            {
                rect = existing as RectTransform;
                btn = existing.GetComponent<Button>();
                var existingText = existing.GetComponentInChildren<TMP_Text>(true);
                if (existingText != null)
                    existingText.text = label;
            }
            else
            {
                var btnGo = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(parentRect, false);

                rect = btnGo.GetComponent<RectTransform>();
                var img = btnGo.GetComponent<Image>();
                img.color = new Color(0.20f, 0.20f, 0.20f, 0.95f);

                btn = btnGo.GetComponent<Button>();
                btn.targetGraphic = img;

                var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                textGo.transform.SetParent(btnGo.transform, false);

                var textRect = textGo.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;

                var tmp = textGo.GetComponent<TextMeshProUGUI>();
                if (refTmp != null)
                    tmp.font = refTmp.font;
                tmp.text = label;
                tmp.fontSize = 15f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;
            }

            // Pin to left or right edge of controlsGroup and stretch vertically to match StripHeight
            float edgeAnchorX = isLeft ? 0f : 1f;
            rect.anchorMin = new Vector2(edgeAnchorX, 0f);
            rect.anchorMax = new Vector2(edgeAnchorX, 1f);
            rect.pivot = new Vector2(edgeAnchorX, 0.5f);
            rect.sizeDelta = new Vector2(ButtonWidth, 0f);
            rect.anchoredPosition = new Vector2(isLeft ? 0f : -HorizontalEdgeMargin + 2f, 0f);

            return btn;
        }

        private static TMP_Text EnsureTextLabel(
            RectTransform parentRect,
            string objName,
            TMP_Text refTmp)
        {
            Transform existing = parentRect.Find(objName);
            TMP_Text tmp;
            RectTransform rect;

            if (existing != null)
            {
                rect = existing as RectTransform;
                tmp = existing.GetComponent<TMP_Text>();
            }
            else
            {
                var labelGo = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(parentRect, false);

                rect = labelGo.GetComponent<RectTransform>();
                tmp = labelGo.GetComponent<TextMeshProUGUI>();
                if (refTmp != null)
                    tmp.font = refTmp.font;
                tmp.fontSize = 13f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = new Color(1f, 0.85f, 0.4f, 1f);
                tmp.raycastTarget = false;
            }

            // Stretch across the full container and inset past the left/right buttons
            float inset = HorizontalEdgeMargin + ButtonWidth + LabelGap;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(inset, 0f);
            rect.offsetMax = new Vector2(-inset, 0f);

            return tmp;
        }

        private static Button EnsureApplyButton(
            Transform skillsFrame,
            TMP_Text refTmp,
            UnityEngine.Events.UnityAction onApplyClick)
        {
            if (skillsFrame == null)
                return null;

            const string applyBtnName = "Mod_ApplyButton";
            Transform existing = skillsFrame.Find(applyBtnName);
            Button applyBtn;

            if (existing != null)
            {
                applyBtn = existing.GetComponent<Button>();
            }
            else
            {
                Transform closeTransform = skillsFrame.Find("Closebutton");
                if (closeTransform == null)
                    return null;

                GameObject cloneGo = Object.Instantiate(closeTransform.gameObject, skillsFrame, false);
                cloneGo.name = applyBtnName;

                // Remove any extra child objects you don't want (keep text/graphics as needed)
                applyBtn = cloneGo.GetComponent<Button>();
            }

            // Clear CloseButton's original listeners so it doesn't close the dialog
            applyBtn.onClick.RemoveAllListeners();
            if (onApplyClick != null)
                applyBtn.onClick.AddListener(onApplyClick);

            // Position and shrink to fit next to the top-left XP label
            RectTransform rect = applyBtn.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(44f, 30f);
            rect.anchoredPosition = new Vector2(104f, -9f);

            // Update or create the button text ("Apply")
            TMP_Text label = applyBtn.GetComponentInChildren<TMP_Text>(true);
            if (label == null)
            {
                var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                textGo.transform.SetParent(applyBtn.transform, false);

                var textRect = textGo.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;

                var tmp = textGo.GetComponent<TextMeshProUGUI>();
                if (refTmp != null)
                    tmp.font = refTmp.font;
                label = tmp;
            }

            label.text = "Apply";
            label.fontSize = 13f;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;

            return applyBtn;
        }

        private static bool HasAnyStagedDelta()
        {
            foreach (int delta in stagedSkillDeltas.Values)
            {
                if (delta != 0)
                    return true;
            }
            return false;
        }

        private static void ApplyStagedSkills(
            SkillsDialog dialog,
            Player player,
            Button closeButton = null)
        {
            if (player == null)
                return;

            SEMan seMan = player.GetSEMan();
            var isResting = seMan != null && seMan.HaveStatusEffect(SEMan.s_statusEffectResting);
            var byCampfire = seMan != null && seMan.HaveStatusEffect(SEMan.s_statusEffectCampFire);
            var isAllowedToLevelUp = (isResting && byCampfire) || !SkillSouls.GetRestingRequiredToLevelUp;

            if (!isAllowedToLevelUp)
            {
                MessageHud.instance.ShowMessage(MessageHud.MessageType.Center, "Must be resting to level up.");
                return;
            }

            if (totalStagedCost <= 0 && !HasAnyStagedDelta())
                return;

            int currentXP = 0;
            if (player.m_customData != null &&
                player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw))
            {
                int.TryParse(raw, out currentXP);
            }

            if (totalStagedCost > currentXP)
                return;

            Skills skills = player.GetSkills();
            List<Skills.Skill> skillList = skills?.GetSkillList();
            if (skillList == null)
                return;

            Skills.SkillType lastSkillType = Skills.SkillType.Axes;
            int lastSkillLv = 0;
            foreach (var kvp in stagedSkillDeltas)
            {
                Skills.SkillType skillType = kvp.Key;
                lastSkillType = skillType;
                int delta = kvp.Value;
                if (delta == 0)
                    continue;

                Skills.Skill target = skillList.Find(s => s != null && s.m_info.m_skill == skillType);
                if (target == null)
                    continue;

                int baseLevel = currentSkillLevels.TryGetValue(skillType, out int savedBase)
                    ? savedBase
                    : Mathf.FloorToInt(target.m_level);
                int finalLevel = Mathf.Clamp(baseLevel + delta, 0, 100);

                target.m_level = finalLevel;
                target.m_accumulator = 0f;
                lastSkillLv = finalLevel;
                currentSkillLevels[skillType] = finalLevel;
            }

            player.OnSkillLevelup(lastSkillType, lastSkillLv);

            int newXP = Mathf.Max(0, currentXP - totalStagedCost);
            player.m_customData[SkillSouls.PlayerXPKey] = newXP.ToString();

            totalStagedCost = 0;
            foreach (var skillType in new List<Skills.SkillType>(stagedSkillDeltas.Keys))
            {
                stagedSkillDeltas[skillType] = 0;
            }

            // Close the dialog via CloseButton's existing click handler
            Button targetClose = closeButton;
            if (targetClose == null && dialog != null)
            {
                Transform closeTr = dialog.transform.Find("SkillsFrame/Closebutton") ?? dialog.transform.Find("Closebutton");
                if (closeTr != null)
                    targetClose = closeTr.GetComponent<Button>();
            }

            targetClose?.onClick?.Invoke();
        }

        private static void SetButtonInteractable(Button btn, bool interactable)
        {
            if (btn == null)
                return;

            btn.interactable = interactable;

            // Fade the button background Image
            if (btn.targetGraphic is Graphic graphic)
            {
                Color c = graphic.color;
                c.a = interactable ? 0.95f : 0.25f;
                graphic.color = c;
            }

            // Fade the "+" or "-" label text inside the button
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                Color tc = label.color;
                tc.a = interactable ? 1.0f : 0.15f;
                label.color = tc;
            }
        }

        private static void UpdatePlusButtons(SkillsDialog dialog, Player player)
        {
            if (dialog == null || player == null)
                return;

            List<Skills.Skill> skillList = player.GetSkills()?.GetSkillList();
            List<GameObject> elements = Traverse.Create(dialog).Field<List<GameObject>>("m_elements").Value;
            if (skillList == null || elements == null)
                return;

            int currentXP = 0;
            if (player.m_customData != null &&
                player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw))
            {
                int.TryParse(raw, out currentXP);
            }

            int remainingXP = currentXP - totalStagedCost;
            int count = Mathf.Min(skillList.Count, elements.Count);

            SEMan seMan = player.GetSEMan();
            var isResting = seMan != null && seMan.HaveStatusEffect(SEMan.s_statusEffectResting);
            var byCampfire = seMan != null && seMan.HaveStatusEffect(SEMan.s_statusEffectCampFire);
            var isAllowedToLevelUp = (isResting && byCampfire) || !SkillSouls.GetRestingRequiredToLevelUp;

            for (int i = 0; i < count; i++)
            {
                Skills.Skill skill = skillList[i];
                GameObject row = elements[i];
                if (skill == null || row == null || !row.activeSelf)
                    continue;

                Skills.SkillType skillType = skill.m_info.m_skill;
                int baseLevel = currentSkillLevels.TryGetValue(skillType, out int savedLevel)
                    ? savedLevel
                    : Mathf.FloorToInt(skill.m_level);
                int stagedDelta = stagedSkillDeltas.TryGetValue(skillType, out int savedDelta)
                    ? savedDelta
                    : 0;
                int currentDisplayedLevel = Mathf.Clamp(baseLevel + stagedDelta, 0, 100);

                Button plusBtn = null;
                foreach (Button btn in row.GetComponentsInChildren<Button>(true))
                {
                    if (btn.gameObject.name == "Mod_PlusBtn")
                    {
                        plusBtn = btn;
                        break;
                    }
                }

                if (plusBtn == null)
                    continue;

                if (!isAllowedToLevelUp || currentDisplayedLevel >= 100)
                {
                    SetButtonInteractable(plusBtn, false);
                    continue;
                }

                int nextStepCost = GetUpgradeCost(currentDisplayedLevel);
                SetButtonInteractable(plusBtn, nextStepCost <= remainingXP);
            }
        }

        private static void AdjustSkill(
            GameObject row,
            TMP_Text costText,
            TMP_Text frameExpLabel,
            Button minusBtn,
            Button plusBtn,
            Player player,
            Skills.SkillType skillType,
            int delta)
        {
            Skills.Skill target = player?.GetSkills()?.GetSkillList()?.Find(s => s.m_info.m_skill == skillType);
            if (target == null || (delta != 1 && delta != -1))
                return;

            var baseLevel = currentSkillLevels[skillType];
            stagedSkillDeltas[skillType] += delta;
            var newLevel = Mathf.Clamp(baseLevel + stagedSkillDeltas[skillType], 0, 100);
            int nextLevelCost = GetUpgradeCost(newLevel);
            var levelChangeText = newLevel == baseLevel ? "       " : $"  →  {newLevel}";

            var cost = delta == 1 ? GetUpgradeCost(newLevel - 1) : -nextLevelCost;
            totalStagedCost += cost;

            int currentXP = 0;
            if (player.m_customData.TryGetValue(SkillSouls.PlayerXPKey, out string raw)) {
                int.TryParse(raw, out currentXP);
            }

            costText.text = newLevel >= 100 ? "MAX" : $"Lv. {baseLevel}{levelChangeText}         ☀ {nextLevelCost:N0}";
            var expCostText = totalStagedCost > 0 ? $"\n<color=#f66>-{totalStagedCost:N0}" : "";
            frameExpLabel.text = $"☀ {currentXP:N0}{expCostText}";
            SetButtonInteractable(minusBtn, stagedSkillDeltas[skillType] > 0);

            if (row == null) return;

            SkillsDialog dialog = row.GetComponentInParent<SkillsDialog>();
            if (dialog != null)
            {
                UpdatePlusButtons(dialog, player);
            }

            foreach (TMP_Text tmp in row.GetComponentsInChildren<TMP_Text>(true))
            {
                if (tmp.gameObject.name == "leveltext")
                {
                    tmp.text = newLevel.ToString();
                    break;
                }
            }

            float baseBarValue = Mathf.Clamp01(newLevel / 100f);
            float totalSkill = player.GetSkills().GetSkillLevel(skillType) + stagedSkillDeltas[skillType];
            float totalBarValue = Mathf.Clamp01(totalSkill / 100f);
            foreach (GuiBar bar in row.GetComponentsInChildren<GuiBar>(true))
            {
                if (bar.gameObject.name == "levelbar") {
                    bar.SetMaxValue(1f);
                    bar.SetValue(baseBarValue);
                } else if (bar.gameObject.name == "levelbar_total") {
                    bar.SetMaxValue(1f);
                    bar.SetValue(totalBarValue);
                }
            }
        }
    }
}
