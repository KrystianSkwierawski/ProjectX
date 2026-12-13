using System.IO;
using System.Reflection;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Inventory;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Quest;
using Assets.Scripts.Areas.Quest.Enums;
using Assets.Scripts.Areas.Quest.Models;
using Assets.Scripts.Areas.Quest.Mono;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using System;
using Assets.Scripts.Areas.Quest.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectX.Editor
{
    public static class QuestDetailsAuthoring
    {
        public static void Build()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/UIScene.unity");
            var canvas = GameObject.Find("QuestCanvas");
            ((RectTransform)canvas.transform.Find("Quest")).sizeDelta = new Vector2(480, 500);
            var content = canvas.transform.Find("Quest/Description/Viewport/Content");
            var description = content.Find("Text").GetComponent<TextMeshProUGUI>();
            var layout = content.GetComponent<VerticalLayoutGroup>() ?? content.gameObject.AddComponent<VerticalLayoutGroup>();

            layout.spacing = 12;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = content.GetComponent<ContentSizeFitter>() ?? content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            var textFitter = description.GetComponent<ContentSizeFitter>();

            if (textFitter != null)
            {
                UnityEngine.Object.DestroyImmediate(textFitter);
            }

            description.rectTransform.sizeDelta = Vector2.zero;
            foreach (var name in new[] { "RequirementsTitle", "Objective", "Requirements", "RewardsTitle", "Rewards" })
            {
                var existing = content.Find(name);

                if (existing != null)
                {
                    UnityEngine.Object.DestroyImmediate(existing.gameObject);
                }
            }

            AddText(description, content, "RequirementsTitle");
            AddContainer(content, "Requirements");
            AddText(description, content, "RewardsTitle");
            AddContainer(content, "Rewards");

            var row = new GameObject("QuestItemRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rowLayout = row.GetComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 12;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            row.GetComponent<LayoutElement>().minHeight = 64;

            var slot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Inventory/InventorySlot.prefab"));
            slot.name = "Slot";
            slot.transform.SetParent(row.transform, false);
            var slotLayout = slot.GetComponent<LayoutElement>() ?? slot.AddComponent<LayoutElement>();
            slotLayout.minWidth = slotLayout.preferredWidth = 64;
            slotLayout.minHeight = slotLayout.preferredHeight = 64;
            slotLayout.flexibleWidth = 0;
            var label = AddText(description, row.transform, "Label");
            label.fontSize = 20;
            label.margin = Vector4.zero;
            var labelLayout = label.GetComponent<LayoutElement>() ?? label.gameObject.AddComponent<LayoutElement>();
            labelLayout.minWidth = 0;
            labelLayout.flexibleWidth = 1;

            var prefab = PrefabUtility.SaveAsPrefabAsset(row, "Assets/Prefabs/Quest/QuestItemRow.prefab");
            UnityEngine.Object.DestroyImmediate(row);
            var ui = UnityEngine.Object.FindFirstObjectByType<QuestUI>();
            var serialized = new SerializedObject(ui);
            serialized.FindProperty("_itemRowPrefab").objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("QUEST_DETAILS_AUTHORED");
        }

        public static void ValidateQuestRefresh()
        {
            var manager = new QuestManager();
            var applySnapshot = typeof(QuestManager).GetMethod("ApplyCharacterQuestSnapshot", BindingFlags.Instance | BindingFlags.NonPublic);
            var original = new CharacterQuestDto
            {
                Id = 42,
                QuestId = QuestEnum.FieldSupplies,
                Status = CharacterQuestStatusEnum.Accepted
            };
            applySnapshot.Invoke(manager, new object[] { 1, new[] { original } });

            var npcObject = new GameObject("QuestRefreshProbe");

            try
            {
                var npc = npcObject.AddComponent<QuestNpc>();
                npc.CharacterQuest = original;
                var previousStatus = original.Status;
                var finished = new CharacterQuestDto
                {
                    Id = 42,
                    QuestId = QuestEnum.FieldSupplies,
                    Status = CharacterQuestStatusEnum.Finished,
                    Progress = 5,
                    ObjectiveProgress = new System.Collections.Generic.Dictionary<string, int> { ["kill:Bean(Clone)"] = 2 }
                };

                applySnapshot.Invoke(manager, new object[] { 1, new[] { finished } });

                if (!ReferenceEquals(npc.CharacterQuest, manager.CharacterQuests[0])
                    || npc.CharacterQuest.Status != CharacterQuestStatusEnum.Finished
                    || npc.CharacterQuest.Progress != 5
                    || npc.CharacterQuest.ObjectiveProgress["kill:Bean(Clone)"] != 2
                    || previousStatus != CharacterQuestStatusEnum.Accepted)
                {
                    throw new InvalidOperationException("Quest refresh lost the NPC reference or progress transition.");
                }

                finished.Status = CharacterQuestStatusEnum.Accepted;
                finished.Progress = 2;
                applySnapshot.Invoke(manager, new object[] { 1, new[] { finished } });

                if (npc.CharacterQuest.Status != CharacterQuestStatusEnum.Accepted || npc.CharacterQuest.Progress != 2)
                {
                    throw new InvalidOperationException("NPC did not observe requirement regression.");
                }

                manager.CharacterQuests[0].Status = CharacterQuestStatusEnum.Finished;

                if (npc.CharacterQuest.Status != CharacterQuestStatusEnum.Finished)
                {
                    throw new InvalidOperationException("NPC did not observe progress after refresh.");
                }

                applySnapshot.Invoke(manager, new object[] { 2, new[] { finished } });

                if (ReferenceEquals(original, manager.CharacterQuests[0]))
                {
                    throw new InvalidOperationException("Quest identity leaked between characters.");
                }

                applySnapshot.Invoke(manager, new object[] { 2, Array.Empty<CharacterQuestDto>() });

                if (manager.CharacterQuests.Count != 0)
                {
                    throw new InvalidOperationException("Removed quests survived the snapshot.");
                }

                Debug.Log("QUEST_REFRESH_VALIDATED: NPC identity, status transitions, progress updates and character isolation.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(npcObject);
            }
        }

        public static void Validate()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/UIScene.unity");
            var ui = UnityEngine.Object.FindFirstObjectByType<QuestUI>();
            var inventory = UnityEngine.Object.FindFirstObjectByType<InventoryUI>();
            Invoke(ui, "Awake");
            Invoke(inventory, "Awake");
            Invoke(inventory, "InitTextures");
            typeof(QuestManager).GetProperty("CharacterQuests").SetValue(QuestManager.Instance, Array.Empty<CharacterQuestDto>());
            InventoryManager.Instance.Replace(new CharacterInventoryDto
            {
                Count = 15,
                Inventory = new InventoryDto { Items = new[] { new InventoryItemDto { Type = InventoryItemEnum.Can, Count = 1 }, new InventoryItemDto { Type = InventoryItemEnum.Fish, Count = 1 } } }
            });
            UserManager.Instance.SetCharacterLanguage(LanguageEnum.en);
            ui.Start();
            ui.Quest.SetActive(true);

            var voice = ui.QuestCanvas.GetComponent<QuestVoiceUI>();
            var voiceSource = ui.QuestCanvas.GetComponent<AudioSource>();
            var voicePanel = (RectTransform)ui.QuestCanvas.transform.Find("QuestVoice");
            var voiceText = voicePanel.Find("Description").GetComponent<TMP_Text>();
            var pauseLabel = voicePanel.Find("Pause/Text").GetComponent<TMP_Text>();
            var help = voicePanel.Find("Help").GetComponent<WindowHelpUI>();
            var close = voicePanel.Find("Close").GetComponent<Button>();

            var npc = new GameObject("QuestValidationNpc").AddComponent<QuestNpc>();
            npc.Quest = new QuestDto
            {
                Id = QuestEnum.FieldSupplies,
                Title = "Field supplies",
                Description = "Gather the field supplies.",
                CompleteDescription = "The field supplies are ready.",
                Requirements = new[]
                {
                    new QuestRequirementDto { Id = "item:100", Type = QuestTypeEnum.Collect,
                        Target = nameof(InventoryItemEnum.Can), ItemType = InventoryItemEnum.Can, Count = 2, StatusText = "Can" },
                    new QuestRequirementDto { Id = "kill:Bean(Clone)", Type = QuestTypeEnum.Kill,
                        Target = "Bean(Clone)", Count = 2, StatusText = "Killed {0}/{1} beans" },
                    new QuestRequirementDto { Id = "item:200", Type = QuestTypeEnum.Collect,
                        Target = nameof(InventoryItemEnum.Fish), ItemType = InventoryItemEnum.Fish, Count = 1, StatusText = "Fish" }
                },
                Reward = 1500,
                StatusText = "Collect cans: {0}/{1}",
                ItemRewards = new[]
                {
                    new InventoryItemDto { Type = InventoryItemEnum.Currency, Count = 40 },
                    new InventoryItemDto { Type = InventoryItemEnum.HealthPotion, Count = 3 }
                }
            };
            npc.CharacterQuest = new CharacterQuestDto { Status = CharacterQuestStatusEnum.Accepted, Progress = 1 };
            typeof(QuestUI).GetProperty("DisplayedNpc").SetValue(ui, npc);
            Invoke(ui, "ShowDetails", npc.Quest);

            var scroll = ui.Quest.transform.Find("Description").GetComponent<ScrollRect>();
            var content = scroll.content;
            Require(content.Find("Requirements").childCount == 3, "Mixed requirement rows");
            Require(content.Find("Rewards").childCount == 3, "EXP, currency and item slots");
            Require(!ui.QuestAcceptButton.interactable, "Accepted quest is read-only");
            Require(ui.QuestDescriptionText.text == npc.Quest.Description, "Accepted quest description");
            Require(!voicePanel.gameObject.activeSelf && voiceSource.clip == null, "Showing quest details does not enqueue voice");
            var logText = (string)typeof(QuestUI).GetMethod("FormatProgress", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { npc.Quest, npc.CharacterQuest });

            Require(logText.StartsWith("Field supplies\n<size=85%><color=#") && logText.Split('\n').Length == 4,
                "Quest log title and objective lines");
            var label = content.Find("Requirements").GetChild(0).Find("Label").GetComponent<TextMeshProUGUI>();
            Require(label.text.EndsWith("1/2") && label.color == ColorUI.White, "Missing requirements");

            InventoryManager.Instance.Dto.Inventory.Items[0].Count = 3;
            npc.CharacterQuest.Status = CharacterQuestStatusEnum.Finished;
            npc.CharacterQuest.Progress = 4;
            npc.CharacterQuest.ObjectiveProgress["kill:Bean(Clone)"] = 2;
            Invoke(ui, "RefreshRequirements");
            Require(label.text.EndsWith("2/2") && label.color == ColorUI.Green, "Requirement refresh and clamped count");
            Require(ui.QuestAcceptButton.interactable, "Finished quest can be completed");
            Require(ui.QuestDescriptionText.text == npc.Quest.CompleteDescription, "Completion description refresh");

            npc.CharacterQuest.Status = CharacterQuestStatusEnum.Accepted;
            Invoke(ui, "RefreshRequirements");

            Require(ui.QuestDescriptionText.text == npc.Quest.Description, "Description restored after regression");
            Require(!ui.QuestAcceptButton.interactable, "Regressed quest cannot be completed");
            Require(voiceSource.clip == null, "Refreshing quest progress does not enqueue voice");

            npc.CharacterQuest.Status = CharacterQuestStatusEnum.Finished;
            Invoke(ui, "RefreshRequirements");

            var canvas = ui.QuestCanvas.GetComponent<Canvas>();
            canvas.GetComponent<CanvasScaler>().enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            var canvasRect = (RectTransform)canvas.transform;
            voicePanel.gameObject.SetActive(true);

            foreach (var language in new[] { LanguageEnum.en, LanguageEnum.pl })
            {
                UserManager.Instance.SetCharacterLanguage(language);
                npc.Quest.CompleteDescription = TranslateManager.Instance.GetByKey("Collect2CansDescription");
                Invoke(ui, "RefreshRequirements");

                var expectedAction = TranslateManager.Instance.GetByKey(TranslateKeyEnum.QuestObjectiveCollect);
                var expectedTarget = TranslateManager.Instance.GetByKey(TranslateKeyEnum.CanObjectiveTarget);
                Require(label.text == $"{expectedAction} {expectedTarget} 2/2", "Localized objective");
                pauseLabel.text = TranslateManager.Instance.GetByKey(TranslateKeyEnum.QuestVoicePause);

                foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(720, 1280), new Vector2(480, 900) })
                {
                    canvasRect.sizeDelta = size;
                    Invoke(ui, "RefreshPanelBounds");
                    Invoke(voice, "RefreshLayout");
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)ui.Quest.transform);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                    var requirements = content.Find("Requirements");
                    var collectLabel = (RectTransform)requirements.GetChild(0).Find("Label");
                    var killLabel = (RectTransform)requirements.GetChild(1).Find("Label");
                    var collectBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, collectLabel);
                    var killBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, killLabel);
                    var killSlot = requirements.GetChild(1).Find("Slot");

                    Require(Mathf.Abs(collectBounds.min.x - killBounds.min.x) < 1, "Objective labels align");
                    Require(killSlot.Find("Background").GetComponent<RawImage>().texture != null
                        && !killSlot.GetComponent<HoverUI>().enabled, "Kill objective icon is visible and non-interactive");
                    Require(content.rect.height > scroll.viewport.rect.height, "Details remain scrollable");
                    var panelBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvasRect, ui.Quest.transform);
                    Require(panelBounds.min.x >= canvasRect.rect.xMin - 1 && panelBounds.max.x <= canvasRect.rect.xMax + 1,
                        "Panel stays inside narrow canvas");
                    var voiceBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvasRect, voicePanel);
                    Require(voiceBounds.min.x >= canvasRect.rect.xMin && voiceBounds.max.x <= canvasRect.rect.xMax
                        && voiceBounds.min.y >= canvasRect.rect.yMin && voiceBounds.max.y <= canvasRect.rect.yMax,
                        "Narration stays within the canvas");
                    Require(voiceText.rectTransform.rect.height > 0 && pauseLabel.preferredWidth <= pauseLabel.rectTransform.rect.width,
                        "Narration text and the localized pause control fit");
                    Require(help != null && close != null && voicePanel.GetComponentInChildren<ScrollRect>(true) == null,
                        "Narration uses the standard help tooltip, a close control, and a fixed text area");
                    Require(voicePanel.GetSiblingIndex() < ui.Quest.transform.GetSiblingIndex(),
                        "The narration panel cannot block quest actions when the two panels overlap");
                    var requirementsGap = SectionGap(content, "RequirementsTitle", "Requirements");
                    var rewardsGap = SectionGap(content, "RewardsTitle", "Rewards");
                    Require(Mathf.Abs(requirementsGap - rewardsGap) < 1, "Equal heading-to-content spacing");

                    foreach (Transform row in content.Find("Rewards"))
                    {
                        var slot = (RectTransform)row.Find("Slot");
                        var text = row.Find("Label").GetComponent<TextMeshProUGUI>();
                        Require(slot.rect.width >= 63 && slot.rect.height >= 63, "Readable slot size");
                        Require(text.rectTransform.rect.width > 80, "Responsive label width");
                        Require(text.preferredHeight <= ((RectTransform)row).rect.height + 1, "No clipped reward label");
                        var image = slot.Find("Background").GetComponent<RawImage>();
                        var amount = slot.Find("Text").GetComponent<TextMeshProUGUI>();

                        Require(image.texture != null && image.color == ColorUI.White, "Visible reward icon");
                        Require(amount.gameObject.activeInHierarchy && !string.IsNullOrEmpty(amount.text), "Prefab count is visible");
                        Require(!text.text.Contains("×") && !text.text.Contains(amount.text), "Name does not duplicate count");
                    }
                }
            }

            ValidateLootLayout(ui, inventory, canvasRect);
            ValidateVoiceActionBarLayout(voice, voicePanel, canvasRect);
            ValidateVoiceDocking(voice, voicePanel, canvasRect);
            ValidateVoiceHeader(voicePanel, canvasRect.Find("DamageMeter"));
            ValidateVoiceScreenScaling(voice, voicePanel, voiceText, canvas);
            ValidateQuestVoiceClips(voicePanel, voiceText);

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                UserManager.Instance.SetCharacterLanguage(LanguageEnum.en);
                ui.QuestTitleText.text = TranslateManager.Instance.GetByKey("FieldSuppliesTitle");
                ui.QuestDescriptionText.text = TranslateManager.Instance.GetByKey("FieldSuppliesDescription");
                canvasRect.sizeDelta = new Vector2(1280, 720);
                Invoke(ui, "RefreshPanelBounds");
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                scroll.verticalNormalizedPosition = 1;
                Capture((RectTransform)ui.Quest.transform, "Logs/quest-panel-top.png");
                scroll.verticalNormalizedPosition = 0;
                Capture((RectTransform)ui.Quest.transform, "Logs/quest-panel-bottom.png");
            }

            ui.Hide();
            Require(voicePanel.gameObject.activeSelf && !ui.Quest.activeSelf, "The narration panel is independent of the quest dialog");

            var untimedQuest = new QuestDto
            {
                Id = npc.Quest.Id,
                Title = npc.Quest.Title,
                Description = "First line.\nSecond line.\nThird line.\nFourth line.\nFifth line.\nLast line."
            };

            Invoke(voice, "Clear");
            Invoke(voice, "Enqueue", untimedQuest, false);
            voiceText.ForceMeshUpdate();

            Require(voiceSource.clip != null && voiceText.text == untimedQuest.Description
                && voiceText.overflowMode == TextOverflowModes.Page && voiceText.pageToDisplay == 1
                && voiceText.textInfo.pageCount > 1,
                "Narration displays the full untimed quest description in page mode");

            Invoke(voice, "Clear");

            Debug.Log("QUEST_DETAILS_VALIDATED: collect counts, rewards, button states, PL/EN voice clips, landscape and portrait layouts.");
        }

        private static void ValidateVoiceActionBarLayout(QuestVoiceUI voice, RectTransform voicePanel, RectTransform canvas)
        {
            var actionRoot = GameObject.Find("ActionBarsCanvas");
            var castRoot = GameObject.Find("ProgressBarCanvas");
            var actions = actionRoot.GetComponent<ActionBarsUI>();
            var bar = (RectTransform)actionRoot.transform.Find("ActionBars");
            var cast = (RectTransform)castRoot.transform.Find("ProgressBar");
            var border = (RectTransform)castRoot.transform.Find("ProgressBarBorder");
            var actionCanvas = actionRoot.GetComponent<Canvas>();
            var castCanvas = castRoot.GetComponent<Canvas>();
            var originalSize = canvas.sizeDelta;

            typeof(ActionBarsUI).GetField("_bar", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actions, bar);
            typeof(ActionBarsUI).GetField("_layout", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(actions, bar.GetComponent<GridLayoutGroup>());
            typeof(ActionBarsUI).GetField("_castBar", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actions, cast);
            typeof(ActionBarsUI).GetField("_castBarBorder", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actions, border);

            AlignValidationCanvas(actionCanvas, canvas);
            AlignValidationCanvas(castCanvas, canvas);

            foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(720, 1280), new Vector2(480, 900) })
            {
                canvas.sizeDelta = size;
                ((RectTransform)actionCanvas.transform).sizeDelta = size;
                ((RectTransform)castCanvas.transform).sizeDelta = size;
                Invoke(actions, "RefreshLayout");
                Canvas.ForceUpdateCanvases();

                var actionBounds = BoundsInCanvas(canvas, bar);
                var castBounds = BoundsInCanvas(canvas, cast);
                var borderBounds = BoundsInCanvas(canvas, border);

                Require(Vector3.Distance(castBounds.min, borderBounds.min) < 1
                    && Vector3.Distance(castBounds.max, borderBounds.max) < 1,
                    $"Cast fill and border stay aligned at {size}");
                Require(borderBounds.min.y >= actionBounds.max.y + 1,
                    $"Cast bar stays above action bars at {size}");

                foreach (var castVisible in new[] { true, false })
                {
                    castRoot.SetActive(castVisible);
                    Invoke(voice, "RefreshLayout");
                    Canvas.ForceUpdateCanvases();

                    var voiceBounds = BoundsInCanvas(canvas, voicePanel);

                    Require(Mathf.Abs(voiceBounds.center.x - canvas.rect.center.x) < 1,
                        $"Narration stays centered at {size}, cast visible={castVisible}");
                    Require(voiceBounds.min.y >= borderBounds.max.y + 1,
                        $"Narration reserves space above the cast bar at {size}, cast visible={castVisible}");
                    Require(voiceBounds.min.x >= canvas.rect.xMin && voiceBounds.max.x <= canvas.rect.xMax
                        && voiceBounds.max.y <= canvas.rect.yMax,
                        $"Narration fits within the canvas at {size}, cast visible={castVisible}");
                }
            }

            castRoot.SetActive(true);
            canvas.sizeDelta = originalSize;
        }

        private static void AlignValidationCanvas(Canvas other, RectTransform canvas)
        {
            var rect = (RectTransform)other.transform;

            other.GetComponent<CanvasScaler>().enabled = false;
            other.renderMode = RenderMode.WorldSpace;
            rect.anchorMin = canvas.anchorMin;
            rect.anchorMax = canvas.anchorMax;
            rect.pivot = canvas.pivot;
            rect.localPosition = canvas.localPosition;
            rect.localRotation = canvas.localRotation;
            rect.localScale = canvas.localScale;
            rect.sizeDelta = canvas.sizeDelta;
        }

        private static Bounds BoundsInCanvas(RectTransform canvas, RectTransform rect)
        {
            var corners = new Vector3[4];

            rect.GetWorldCorners(corners);
            var min = canvas.InverseTransformPoint(corners[0]);
            var max = canvas.InverseTransformPoint(corners[2]);

            return new Bounds((min + max) / 2f, max - min);
        }

        private static void ValidateVoiceDocking(QuestVoiceUI voice, RectTransform voicePanel, RectTransform canvas)
        {
            var blockerObject = new GameObject("NarrationHudProbe", typeof(RectTransform));
            var blocker = (RectTransform)blockerObject.transform;
            var originalSize = canvas.sizeDelta;
            var actions = GameObject.Find("ActionBarsCanvas").GetComponent<ActionBarsUI>();
            var actionCanvas = (RectTransform)actions.transform;
            var castCanvas = (RectTransform)GameObject.Find("ProgressBarCanvas").transform;

            blocker.SetParent(canvas, false);
            blocker.anchorMin = blocker.anchorMax = blocker.pivot = Vector2.zero;
            Invoke(voice, "TrackHudPanel", blocker);

            try
            {
                canvas.sizeDelta = new Vector2(1280, 720);
                actionCanvas.sizeDelta = canvas.sizeDelta;
                castCanvas.sizeDelta = canvas.sizeDelta;
                Invoke(actions, "RefreshLayout");
                blocker.anchoredPosition = new Vector2(680, 80);
                blocker.sizeDelta = new Vector2(360, 248);
                Invoke(voice, "RefreshLayout");
                Require(voicePanel.anchoredPosition.y >= 336, "Narration docks above an open inventory");

                canvas.sizeDelta = new Vector2(480, 900);
                actionCanvas.sizeDelta = canvas.sizeDelta;
                castCanvas.sizeDelta = canvas.sizeDelta;
                Invoke(actions, "RefreshLayout");
                blockerObject.SetActive(false);
                Invoke(voice, "RefreshLayout");
                var restingInset = voicePanel.anchoredPosition.y;

                blocker.anchoredPosition = new Vector2(16, 80);
                blocker.sizeDelta = new Vector2(416, 248);
                blockerObject.SetActive(true);
                Invoke(voice, "RefreshLayout");
                Require(voicePanel.anchoredPosition.y >= 336, "Narration docks above chat on a narrow canvas");

                blockerObject.SetActive(false);
                Invoke(voice, "RefreshLayout");
                Require(Mathf.Approximately(voicePanel.anchoredPosition.y, restingInset), "Narration restores its resting position when the HUD closes");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(blockerObject);
                canvas.sizeDelta = originalSize;
            }
        }

        private static void ValidateVoiceHeader(RectTransform voicePanel, Transform meter)
        {
            foreach (var button in new[] { "Help", "Close" })
            {
                var glyph = voicePanel.Find(button).GetComponentInChildren<TMP_Text>();
                var standardGlyph = meter.Find(button).GetComponentInChildren<TMP_Text>(true);

                glyph.ForceMeshUpdate();

                Require(glyph.text == standardGlyph.text && glyph.font == standardGlyph.font
                    && glyph.textInfo.characterCount == 1 && glyph.textInfo.characterInfo[0].isVisible
                    && !glyph.isTextOverflowing, $"Narration {button} uses the visible standard header glyph");
            }

            var title = voicePanel.Find("Title").GetComponent<TMP_Text>();
            var help = (RectTransform)voicePanel.Find("Help");
            var helpLabel = (RectTransform)help.Find("Label");
            var dialogue = (RectTransform)voicePanel.Find("Description");
            var titleBounds = BoundsInCanvas(voicePanel, title.rectTransform);
            var helpBounds = BoundsInCanvas(voicePanel, help);

            Require(title.horizontalAlignment == HorizontalAlignmentOptions.Left, "Narration title is left aligned");
            Require(Mathf.Abs(BoundsInCanvas(voicePanel, helpLabel).min.x - BoundsInCanvas(voicePanel, dialogue).min.x) < 1f
                && Mathf.Abs(titleBounds.min.x - helpBounds.max.x - 8f) < 1f,
                "Narration help aligns with the dialogue and has the standard gap before the title");
        }

        private static void ValidateVoiceScreenScaling(QuestVoiceUI voice, RectTransform panel, TMP_Text text, Canvas canvas)
        {
            var rect = (RectTransform)canvas.transform;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var originalSize = rect.sizeDelta;
            var originalScale = canvas.scaleFactor;

            Require(scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
                && scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand, "Quest canvas uses expand scaling");

            try
            {
                foreach (var screenSize in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(480, 900), new Vector2(320, 640) })
                {
                    // Reproduce the scene's CanvasScaler output without depending on the editor window size.
                    var canvasScale = Mathf.Min(screenSize.x / scaler.referenceResolution.x, screenSize.y / scaler.referenceResolution.y);
                    canvas.scaleFactor = canvasScale;
                    rect.sizeDelta = screenSize / canvasScale;
                    Invoke(voice, "RefreshLayout");
                    Canvas.ForceUpdateCanvases();

                    var effectiveScale = panel.localScale.x * canvasScale;
                    var panelBounds = BoundsInCanvas(rect, panel);

                    Require(text.fontSize * effectiveScale >= 14f - 0.01f, $"Readable narration text at {screenSize}");
                    Require(panelBounds.min.x >= rect.rect.xMin && panelBounds.max.x <= rect.rect.xMax
                        && panelBounds.min.y >= rect.rect.yMin && panelBounds.max.y <= rect.rect.yMax,
                        $"Scaled narration stays within the canvas at {screenSize}");
                }
            }
            finally
            {
                canvas.scaleFactor = originalScale;
                rect.sizeDelta = originalSize;
                Invoke(voice, "RefreshLayout");
            }
        }

        private static void ValidateQuestVoiceClips(RectTransform voicePanel, TMP_Text pageText)
        {
            var originalSize = voicePanel.sizeDelta;
            voicePanel.sizeDelta = new Vector2(320f, originalSize.y);
            Canvas.ForceUpdateCanvases();

            var loadTiming = typeof(QuestVoiceUI).GetMethod("LoadTiming", BindingFlags.Static | BindingFlags.NonPublic);
            var translationDirectory = FindQuestVoiceTranslationDirectory();
            var stages = new[] { (Clip: "offer", Suffix: "Description"), (Clip: "complete", Suffix: "CompleteDescription") };

            foreach (LanguageEnum language in Enum.GetValues(typeof(LanguageEnum)))
            {
                var translationPath = Path.Combine(translationDirectory, $"{language}.json");
                var translations = JObject.Parse(File.ReadAllText(translationPath));

                foreach (QuestEnum quest in Enum.GetValues(typeof(QuestEnum)))
                {
                    if (quest == QuestEnum.None)
                    {
                        continue;
                    }

                    foreach (var stage in stages)
                    {
                        var path = $"QuestVoice/{language}/{(short)quest}-{stage.Clip}";
                        var clip = Resources.Load<AudioClip>(path);
                        var timing = Resources.Load<TextAsset>($"{path}-timing");

                        Require(clip != null && clip.channels == 1 && clip.length > 1, $"Playable quest voice at {path}");
                        Require(timing != null, $"Subtitle timing at {path}");

                        var key = $"{quest}{stage.Suffix}";
                        var expectedText = translations.Value<string>(key);

                        Require(!string.IsNullOrWhiteSpace(expectedText), $"Quest dialogue key {key} exists in {translationPath}");
                        Require(loadTiming.Invoke(null, new object[] { path, clip, expectedText }) != null,
                            $"Timing matches the recording and API dialogue {key} at {path}");

                        var json = JObject.Parse(timing.text);

                        foreach (var page in json["pages"])
                        {
                            pageText.text = page.Value<string>("text");
                            pageText.ForceMeshUpdate();

                            Require(!pageText.isTextOverflowing && pageText.textInfo.characterCount > 0,
                                $"Subtitle page fits the compact panel at {path}: {pageText.text}");
                        }
                    }
                }
            }

            voicePanel.sizeDelta = originalSize;
            pageText.text = string.Empty;
        }

        private static string FindQuestVoiceTranslationDirectory()
        {
            for (var directory = new DirectoryInfo(Application.dataPath).Parent; directory != null; directory = directory.Parent)
            {
                var path = Path.Combine(directory.FullName, "API", "src", "API", "wwwroot", "i18n");

                if (Directory.Exists(path))
                {
                    return path;
                }
            }

            throw new DirectoryNotFoundException($"Could not find the ProjectX API translation directory above {Application.dataPath}.");
        }

        private static void ValidateLootLayout(QuestUI ui, InventoryUI inventory, RectTransform canvas)
        {
            var lootProperty = typeof(InventoryUI).GetProperty("Loot");
            var originalLoot = inventory.Loot;
            var originalCanvasSize = canvas.sizeDelta;
            var lootCanvasObject = new GameObject("QuestLootCanvasProbe", typeof(RectTransform), typeof(Canvas));
            var lootCanvas = (RectTransform)lootCanvasObject.transform;
            var loot = new GameObject("QuestLootLayoutProbe", typeof(RectTransform));
            var lootRect = (RectTransform)loot.transform;
            var panel = (RectTransform)ui.Quest.transform;
            var panelCorners = new Vector3[4];
            var lootCorners = new Vector3[4];

            lootCanvas.SetParent(canvas.parent, false);
            lootCanvas.anchorMin = canvas.anchorMin;
            lootCanvas.anchorMax = canvas.anchorMax;
            lootCanvas.pivot = canvas.pivot;
            lootCanvas.localPosition = canvas.localPosition;
            lootCanvas.localRotation = canvas.localRotation;
            lootCanvas.localScale = canvas.localScale;
            lootCanvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            lootRect.SetParent(lootCanvas, false);
            lootRect.anchorMin = lootRect.anchorMax = Vector2.zero;
            lootRect.pivot = Vector2.zero;
            lootRect.sizeDelta = new Vector2(86, 216);
            lootProperty.SetValue(inventory, loot);

            try
            {
                foreach (var size in new[] { new Vector2(655, 917), new Vector2(480, 900), new Vector2(1280, 720), new Vector2(1920, 1080) })
                {
                    canvas.sizeDelta = size;
                    lootCanvas.sizeDelta = size;
                    lootRect.anchoredPosition = new Vector2(Mathf.Min(704, size.x - 102), 270);
                    loot.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                    Invoke(ui, "RefreshPanelBounds");
                    Canvas.ForceUpdateCanvases();
                    panel.GetWorldCorners(panelCorners);
                    lootRect.GetWorldCorners(lootCorners);

                    var panelMin = canvas.InverseTransformPoint(panelCorners[0]);
                    var panelMax = canvas.InverseTransformPoint(panelCorners[2]);
                    var lootMin = canvas.InverseTransformPoint(lootCorners[0]);
                    var lootMax = canvas.InverseTransformPoint(lootCorners[2]);

                    Require(panel.rect.width > 0 && panel.rect.height > 0 && lootRect.rect.width > 0 && lootRect.rect.height > 0,
                        $"Positive panel and loot dimensions at {size}");
                    Require(panelMax.x <= lootMin.x - 7 || panelMin.x >= lootMax.x + 7
                        || panelMin.y >= lootMax.y + 7 || panelMax.y <= lootMin.y - 7,
                        $"Quest and loot do not overlap at {size}");

                    loot.SetActive(false);
                    Invoke(ui, "RefreshPanelBounds");
                    Require(Mathf.Abs(panel.rect.width - Mathf.Min(480, size.x - 32)) < 1
                        && Mathf.Abs(panel.rect.height - Mathf.Min(500, size.y - 32)) < 1,
                        $"Quest size is restored after hiding loot at {size}");
                }
            }
            finally
            {
                lootProperty.SetValue(inventory, originalLoot);
                UnityEngine.Object.DestroyImmediate(lootCanvasObject);
                canvas.sizeDelta = originalCanvasSize;
                Invoke(ui, "RefreshPanelBounds");
            }
        }

        private static float SectionGap(RectTransform content, string heading, string rows)
        {
            var headingBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, content.Find(heading));
            var rowBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, content.Find(rows).GetChild(0));

            return headingBounds.min.y - rowBounds.max.y;
        }

        private static void Capture(RectTransform panel, string path)
        {
            Canvas.ForceUpdateCanvases();
            var camera = new GameObject("QuestCapture").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = panel.rect.height / 2 + 16;
            camera.transform.position = panel.TransformPoint(panel.rect.center) + Vector3.back * 100;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ColorUI.Background;
            var target = new RenderTexture(800, 850, 24);
            camera.targetTexture = target;
            camera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(800, 850, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 800, 850), 0, 0);
            image.Apply();
            System.IO.File.WriteAllBytes(path, image.EncodeToPNG());

            RenderTexture.active = previous;
            camera.targetTexture = null;
            target.Release();
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }

        private static void Invoke(object target, string method, params object[] args)
        {
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(target, args);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static TextMeshProUGUI AddText(TextMeshProUGUI source, Transform parent, string name)
        {
            var text = UnityEngine.Object.Instantiate(source, parent);
            text.name = name;
            text.text = string.Empty;
            text.rectTransform.sizeDelta = Vector2.zero;
            text.raycastTarget = false;

            return text;
        }

        private static void AddContainer(Transform parent, string name)
        {
            var container = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            container.transform.SetParent(parent, false);
            var layout = container.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }
    }
}
