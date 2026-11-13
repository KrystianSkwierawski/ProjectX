using System;
using System.Reflection;
using System.IO;
using System.Collections.Generic;
using Assets.Scripts.Areas.Character.UI;
using Unity.Netcode;
using TMPro;
using UnityEngine.UI;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;
using Assets.Scripts.Areas.Inventory.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ProfessionToolUiAuthoring
{
    private const string ScenePath = "Assets/Scenes/UIScene.unity";
    private static readonly string[] Slots = { "FishingTool", "HerbalismTool", "LumberjackTool", "MiningTool" };

    [MenuItem("ProjectX/Author profession tool slots")]
    public static void Author()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gear = FindGear(scene);
        var armor = gear.Find("LeftPanel");
        var stats = (RectTransform)gear.Find("RightPanel");
        var oldPanel = gear.Find("ToolPanel");

        if (oldPanel != null)
        {
            UnityEngine.Object.DestroyImmediate(oldPanel.gameObject);
        }

        var panel = UnityEngine.Object.Instantiate(armor.gameObject, gear);
        panel.name = "ToolPanel";

        while (panel.transform.childCount > 0)
        {
            UnityEngine.Object.DestroyImmediate(panel.transform.GetChild(0).gameObject);
        }

        foreach (var name in Slots)
        {
            var slot = UnityEngine.Object.Instantiate(armor.Find("Helmet").gameObject, panel.transform);
            slot.name = name;
        }

        var armorRect = (RectTransform)armor;
        var toolRect = (RectTransform)panel.transform;
        armorRect.anchorMax = new Vector2(.25f, 1);
        toolRect.anchorMin = new Vector2(.25f, .2f);
        toolRect.anchorMax = new Vector2(.5f, 1);
        stats.anchorMin = new Vector2(.5f, 0);
        toolRect.anchoredPosition = new Vector2(armorRect.anchoredPosition.x, -38.4f);
        toolRect.sizeDelta = new Vector2(armorRect.sizeDelta.x, -67.2f);

        var statsText = stats.GetComponent<TextMeshProUGUI>();
        statsText.enableAutoSizing = true;
        statsText.fontSizeMin = 12;
        statsText.fontSizeMax = 16;
        statsText.lineSpacing = 120;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Profession tool slots authored in UIScene.");
    }

    [MenuItem("ProjectX/Validate profession tool slots")]
    public static void Validate()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gear = FindGear(scene);
        var panel = gear.Find("ToolPanel");

        if (panel == null || panel.childCount != Slots.Length)
        {
            throw new InvalidOperationException("ToolPanel must contain four slots.");
        }

        foreach (var name in Slots)
        {
            var slot = panel.Find(name);

            if (slot == null || slot.Find("Background") == null || slot.Find("Preview/Title") == null
                || slot.Find("Preview/Description") == null || slot.Find("Text") == null)
            {
                throw new InvalidOperationException($"Incomplete tool slot: {name}");
            }
        }

        foreach (var name in new[] { "BasicFishingRod", "FineFishingRod", "BasicSickle", "FineSickle", "BasicAxe", "FineAxe", "BasicPickaxe", "FinePickaxe", "FishingToolTemplate", "HerbalismToolTemplate", "LumberjackToolTemplate", "MiningToolTemplate" })
        {
            if (Resources.Load<Texture>($"Icons/{name}") == null)
            {
                throw new InvalidOperationException($"Missing icon: {name}");
            }
        }

        var armorRect = (RectTransform)gear.Find("LeftPanel");
        var toolRect = (RectTransform)panel;
        var statsRect = (RectTransform)gear.Find("RightPanel");

        if (armorRect.anchorMax.x > toolRect.anchorMin.x || toolRect.anchorMax.x > statsRect.anchorMin.x)
        {
            throw new InvalidOperationException("Gear panel anchors overlap.");
        }

        var character = new CharacterDto
        {
            FishingToolType = InventoryItemEnum.BasicFishingRod,
            HerbalismToolType = InventoryItemEnum.BasicSickle,
            LumberjackToolType = InventoryItemEnum.BasicAxe,
            MiningToolType = InventoryItemEnum.BasicPickaxe,
        };
        var fine = new[] { InventoryItemEnum.FineFishingRod, InventoryItemEnum.FineSickle, InventoryItemEnum.FineAxe, InventoryItemEnum.FinePickaxe };
        var basic = new[] { character.FishingToolType, character.HerbalismToolType, character.LumberjackToolType, character.MiningToolType };
        var statKeys = new[] { TranslateKeyEnum.StatFishing, TranslateKeyEnum.StatHerbalism, TranslateKeyEnum.StatLumberjack, TranslateKeyEnum.StatMining };
        var inventory = new GameObject("InventoryUIValidation").AddComponent<InventoryUI>();
        typeof(InventoryUI).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(inventory, null);

        foreach (var language in new[] { LanguageEnum.en, LanguageEnum.pl })
        {
            UserManager.Instance.SetCharacterLanguage(language);

            for (var i = 0; i < fine.Length; i++)
            {
                if (ItemComparisonUI.EquippedFor(fine[i], character) != basic[i])
                {
                    throw new InvalidOperationException($"Incorrect equipped tool comparison for {fine[i]}.");
                }

                var description = inventory.PrepareDescription(new InventoryItemDto { Type = fine[i], Count = 1 }, basic[i]);

                var label = TranslateManager.Instance.GetByKey(statKeys[i]);

                if (!description.Contains($"{label}: 30") || !description.Contains("(+20)") || description.Contains("30%"))
                {
                    throw new InvalidOperationException($"Incorrect profession stat comparison for {fine[i]} in {language}.");
                }
            }
        }

        var environment = EditorSceneManager.OpenScene("Assets/Scenes/EnvironmentScene.unity", OpenSceneMode.Single);
        var merchants = UnityEngine.Object.FindObjectsByType<MerchantNpc>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var found = new bool[8];

        foreach (var merchant in merchants)
        {
            var items = new SerializedObject(merchant).FindProperty("_items");

            for (var i = 0; i < items.arraySize; i++)
            {
                var type = items.GetArrayElementAtIndex(i).FindPropertyRelative("_type").intValue;

                if (type >= 1031 && type <= 1038)
                {
                    found[type - 1031] = true;
                }
            }
        }

        foreach (var present in found)
        {
            if (!present) throw new InvalidOperationException("Merchant offer missing a profession tool.");
        }

        Debug.Log("Profession tool slots, icon resources, same-profession comparisons, PL/EN profession stat deltas and merchant offers validated. Rendered layout and interactions still need verification.");
    }

    [MenuItem("ProjectX/Render and validate profession tool layouts")]
    public static void RenderAndValidateLayouts()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var gear = FindGear(scene);
        var gearCanvas = gear.GetComponentInParent<Canvas>();
        var inventory = UnityEngine.Object.FindFirstObjectByType<InventoryUI>();
        var gearUI = UnityEngine.Object.FindFirstObjectByType<GearUI>();
        var buffUI = UnityEngine.Object.FindFirstObjectByType<BuffUI>();
        var buffCanvas = buffUI.GetComponentInParent<Canvas>();
        InvokePrivate(inventory, "Awake");
        InvokePrivate(inventory, "InitTextures");
        InvokePrivate(gearUI, "Awake");
        gearUI.Start();
        InvokePrivate(buffUI, "Awake");
        InvokePrivate(buffUI, "Start");
        var buffs = new[] { InventoryItemEnum.StrengthPotion, InventoryItemEnum.SpeedPotion, InventoryItemEnum.FishingPotion,
            InventoryItemEnum.HerbalismPotion, InventoryItemEnum.LumberjackPotion, InventoryItemEnum.MiningPotion };

        foreach (var buff in buffs)
        {
            buffUI.ShowOrRefresh(buff, 60);
        }

        var network = new GameObject("ToolLayoutNetwork").AddComponent<NetworkManager>();
        typeof(NetworkManager).GetProperty("Singleton").SetValue(null, network);
        UserManager.Instance.Characters[network.LocalClientId] = new CharacterDto
        {
            HelmetType = InventoryItemEnum.IronHelmet,
            ChestType = InventoryItemEnum.IronChest,
            BootsType = InventoryItemEnum.IronBoots,
            WeaponType = InventoryItemEnum.IronBow,
            AmmoType = InventoryItemEnum.AmmoArrow3,
            AmmoCount = 1024,
            FishingToolType = InventoryItemEnum.BasicFishingRod,
            HerbalismToolType = InventoryItemEnum.FineSickle,
            LumberjackToolType = InventoryItemEnum.BasicAxe,
            MiningToolType = InventoryItemEnum.FinePickaxe,
        };
        gear.gameObject.SetActive(true);
        gearUI.UpdateLeftPanel();
        gearUI.UpdateRightPanel();

        var slots = new[] { gearUI.Helmet, gearUI.Chest, gearUI.Boots, gearUI.Weapon, gearUI.Ammo,
            gearUI.FishingTool, gearUI.HerbalismTool, gearUI.LumberjackTool, gearUI.MiningTool };

        foreach (var slot in slots)
        {
            if (slot == null || !slot.HasItem || !slot.Button.interactable || !slot.HoverUI.enabled
                || slot.DragTrigger == null || !slot.DragTrigger.enabled || slot.DragTrigger.triggers.Count < 3
                || slot.Image.texture == null)
            {
                throw new InvalidOperationException("Gear slot binding, icon, hover or drag setup is incomplete.");
            }

            slot.HoverUI.Start();
            slot.HoverUI.OnPointerEnter(null);

            if (!slot.Preview.activeSelf)
            {
                throw new InvalidOperationException($"Hover did not show preview for {slot.GameObject.name}.");
            }

            slot.HoverUI.OnPointerExit(null);

            if (slot.Preview.activeSelf)
            {
                throw new InvalidOperationException($"Hover exit did not hide preview for {slot.GameObject.name}.");
            }
        }

        foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.isRootCanvas && canvas != gearCanvas)
            {
                canvas.gameObject.SetActive(false);
            }
        }

        var camera = new GameObject("ToolLayoutCamera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.transform.position = Vector3.back * 100;
        var scaler = gearCanvas.GetComponent<CanvasScaler>();

        if (scaler != null) scaler.enabled = false;

        gearCanvas.renderMode = RenderMode.WorldSpace;
        gearCanvas.worldCamera = camera;
        gearCanvas.transform.position = Vector3.zero;
        gearCanvas.transform.localScale = Vector3.one;
        var canvasRect = (RectTransform)gearCanvas.transform;
        var gearRect = (RectTransform)gear;
        var stats = (RectTransform)gear.Find("RightPanel");
        Directory.CreateDirectory("Logs");

        foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(720, 1280) })
        {
            canvasRect.sizeDelta = size;
            camera.orthographicSize = size.y / 2;
            camera.aspect = size.x / size.y;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(gearRect);
            Canvas.ForceUpdateCanvases();
            var panelBounds = Corners(gearRect);
            var statsBounds = Corners(stats);
            var backgroundBounds = new List<Vector3[]>();

            for (var i = 0; i < Slots.Length; i++)
            {
                var armorBounds = Corners((RectTransform)slots[i].GameObject.transform);
                var toolBounds = Corners((RectTransform)slots[i + 5].GameObject.transform);

                if (Mathf.Abs(armorBounds[0].y - toolBounds[0].y) > .1f || Mathf.Abs(armorBounds[2].y - toolBounds[2].y) > .1f)
                {
                    throw new InvalidOperationException($"Tool row {i} does not align with armor at {size}.");
                }
            }

            foreach (var language in new[] { LanguageEnum.en, LanguageEnum.pl })
            {
                UserManager.Instance.SetCharacterLanguage(language);
                gearUI.UpdateRightPanel();
                var statsText = stats.GetComponent<TextMeshProUGUI>();
                statsText.ForceMeshUpdate();

                if (statsText.textInfo.lineCount != 10 || statsText.isTextOverflowing || !Contains(statsBounds, TextBounds(statsText)))
                {
                    throw new InvalidOperationException($"Gear stats do not fit at {size} in {language}.");
                }

                var lines = statsText.textInfo.lineInfo;
                var firstBaseline = lines[0].baseline;
                var lastBaseline = lines[9].baseline;
                var expectedGap = (firstBaseline - lastBaseline) / 9f;

                if (firstBaseline - lastBaseline < stats.rect.height * .75f)
                {
                    throw new InvalidOperationException($"Gear stats do not span the panel at {size} in {language}.");
                }

                for (var i = 1; i < 10; i++)
                {
                    if (Mathf.Abs(lines[i - 1].baseline - lines[i].baseline - expectedGap) > .5f)
                    {
                        throw new InvalidOperationException($"Gear stat spacing is uneven at {size} in {language}.");
                    }
                }
            }

            foreach (var slot in slots)
            {
                var bounds = Corners((RectTransform)slot.Image.transform);

                if (!Contains(panelBounds, bounds) || Overlaps(bounds, statsBounds))
                {
                    throw new InvalidOperationException($"Slot {slot.GameObject.name} exceeds gear or overlaps stats at {size}.");
                }

                foreach (var other in backgroundBounds)
                {
                    if (Overlaps(bounds, other))
                    {
                        throw new InvalidOperationException($"Gear slots overlap at {size}.");
                    }
                }

                backgroundBounds.Add(bounds);
            }

            if (!Contains(Corners(canvasRect), panelBounds))
            {
                throw new InvalidOperationException($"Gear exceeds screen bounds at {size}.");
            }

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Capture(camera, (int)size.x, (int)size.y, $"Logs/profession-tools-{(int)size.x}x{(int)size.y}.png");
            }
        }

        gearCanvas.gameObject.SetActive(false);
        buffCanvas.gameObject.SetActive(true);
        var buffScaler = buffCanvas.GetComponent<CanvasScaler>();

        if (buffScaler != null) buffScaler.enabled = false;

        buffCanvas.renderMode = RenderMode.WorldSpace;
        buffCanvas.worldCamera = camera;
        buffCanvas.transform.position = Vector3.zero;
        buffCanvas.transform.localScale = Vector3.one;
        var buffCanvasRect = (RectTransform)buffCanvas.transform;
        var bar = buffUI.transform.Find("BuffBar");

        foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(720, 1280) })
        {
            buffCanvasRect.sizeDelta = size;
            camera.orthographicSize = size.y / 2;
            camera.aspect = size.x / size.y;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)bar);
            Canvas.ForceUpdateCanvases();
            var bounds = new List<Vector3[]>();

            foreach (var buff in buffs)
            {
                var slot = bar.Find(buff.ToString());

                if (slot == null || !slot.gameObject.activeSelf)
                {
                    throw new InvalidOperationException($"Buff slot {buff} is not active.");
                }

                var slotBounds = Corners((RectTransform)slot);

                if (!Contains(Corners(buffCanvasRect), slotBounds))
                {
                    throw new InvalidOperationException($"Buff slot {buff} exceeds screen at {size}.");
                }

                foreach (var other in bounds)
                {
                    if (Overlaps(slotBounds, other))
                    {
                        throw new InvalidOperationException($"Buff slots overlap at {size}.");
                    }
                }

                bounds.Add(slotBounds);
            }

            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Capture(camera, (int)size.x, (int)size.y, $"Logs/profession-buffs-{(int)size.x}x{(int)size.y}.png");
            }
        }

        buffCanvas.gameObject.SetActive(false);
        gearCanvas.gameObject.SetActive(true);

        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            var bounds = Corners(gearRect);
            camera.transform.position = (bounds[0] + bounds[2]) * .5f + Vector3.back * 100;
            camera.aspect = 1;
            camera.orthographicSize = Mathf.Max(bounds[2].y - bounds[0].y, bounds[2].x - bounds[0].x) * .55f;
            Capture(camera, 1000, 1000, "Logs/profession-tools-gear-detail.png");
        }

        Debug.Log("PROFESSION_TOOL_LAYOUTS_VALIDATED: authored bindings, hover visibility, drag setup, slot and six-buff bounds and overlap at three sizes; pointer drag and input remain manual.");
    }

    private static void InvokePrivate(object target, string name)
    {
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }

    private static Vector3[] Corners(RectTransform rect)
    {
        var result = new Vector3[4];
        rect.GetWorldCorners(result);
        return result;
    }

    private static Vector3[] TextBounds(TMP_Text text)
    {
        var bounds = text.textBounds;
        var min = text.transform.TransformPoint(bounds.min);
        var max = text.transform.TransformPoint(bounds.max);

        return new[] { min, new Vector3(min.x, max.y), max, new Vector3(max.x, min.y) };
    }

    private static bool Contains(Vector3[] outer, Vector3[] inner)
    {
        const float tolerance = .1f;
        return inner[0].x >= outer[0].x - tolerance && inner[0].y >= outer[0].y - tolerance
            && inner[2].x <= outer[2].x + tolerance && inner[2].y <= outer[2].y + tolerance;
    }

    private static bool Overlaps(Vector3[] a, Vector3[] b)
    {
        const float tolerance = .1f;
        return a[0].x < b[2].x - tolerance && a[2].x > b[0].x + tolerance
            && a[0].y < b[2].y - tolerance && a[2].y > b[0].y + tolerance;
    }

    private static void Capture(Camera camera, int width, int height, string path)
    {
        var target = new RenderTexture(width, height, 24);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.08f, .1f, .13f);
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        RenderTexture.active = previousActive;
        camera.targetTexture = previousTarget;
        target.Release();
        UnityEngine.Object.DestroyImmediate(image);
        UnityEngine.Object.DestroyImmediate(target);
    }

    private static Transform FindGear(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "GearCanvas")
            {
                return root.transform.Find("Gear");
            }
        }

        throw new InvalidOperationException("GearCanvas not found.");
    }
}
