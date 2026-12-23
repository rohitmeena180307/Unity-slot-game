#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using SlotMachine.Core;
using SlotMachine.Data;
using SlotMachine.Reels;
using SlotMachine.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SlotMachine.Editor
{
    /// <summary>
    /// One-click Unity Editor utility that configures sprite imports/slicing, creates the
    /// 4 <see cref="SymbolData"/> assets, builds the pooled <c>SymbolSlot.prefab</c>, and
    /// generates the playable <c>Assets/Scenes/SlotMachine.unity</c> scene registered at
    /// Build Settings index 0.
    /// </summary>
    public static class SlotMachineSceneSetup
    {
        private const string MenuPath = "Tools/Slot Machine/Build Complete Scene and Assets";

        private const string UiFolder = "Assets/UI";
        private const string SymbolsFolder = "Assets/Data/Symbols";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string ScenesFolder = "Assets/Scenes";

        private const string SymbolSlotPrefabPath = PrefabsFolder + "/SymbolSlot.prefab";
        private const string ScenePath = ScenesFolder + "/SlotMachine.unity";
        private const string DefaultTmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private struct SliceDefinition
        {
            public readonly string Name;
            public readonly Rect Rect;

            public SliceDefinition(string name, Rect rect)
            {
                Name = name;
                Rect = rect;
            }
        }

        private struct SymbolDefinition
        {
            public readonly string AssetName;
            public readonly string SpriteFileName;
            public readonly string SymbolId;
            public readonly string DisplayName;
            public readonly int Multiplier;
            public readonly int SpawnWeight;
            public readonly bool IsWild;
            public readonly bool IsBonusScatter;

            public SymbolDefinition(
                string assetName,
                string spriteFileName,
                string symbolId,
                string displayName,
                int multiplier,
                int spawnWeight,
                bool isWild,
                bool isBonusScatter)
            {
                AssetName = assetName;
                SpriteFileName = spriteFileName;
                SymbolId = symbolId;
                DisplayName = displayName;
                Multiplier = multiplier;
                SpawnWeight = spawnWeight;
                IsWild = isWild;
                IsBonusScatter = isBonusScatter;
            }
        }

        private static string[] GetSingleSpriteFiles()
        {
            return new[]
            {
                "bg_gradient.png",
                "popup.png",
                "slot-machine2.png",
                "slot-machine3.png",
                "slot-machine4.png",
                "slot-machine5.png",
                "slot_machine_Middle_box.png",
                "slot-symbol1.png",
                "slot-symbol2.png",
                "slot-symbol3.png",
                "slot-symbol4.png"
            };
        }

        private static SymbolDefinition[] GetSymbolDefinitions()
        {
            // Matched to actual sprite artwork in Assets/UI/:
            // slot-symbol2 = Cherry, slot-symbol3 = Bell, slot-symbol4 = Triple BAR, slot-symbol1 = Red 7.
            return new[]
            {
                new SymbolDefinition("Symbol_1", "slot-symbol2.png", "sym_cherry", "Cherry", 3, 45, false, false),
                new SymbolDefinition("Symbol_2", "slot-symbol3.png", "sym_bell", "Bell", 5, 30, false, false),
                new SymbolDefinition("Symbol_3", "slot-symbol4.png", "sym_bar", "Triple BAR", 12, 20, false, true),
                new SymbolDefinition("Symbol_4", "slot-symbol1.png", "sym_lucky7", "Lucky 7", 30, 5, false, false)
            };
        }

        /// <summary>
        /// Imports/slices UI sprites, creates SymbolData assets and the SymbolSlot prefab,
        /// and builds/saves the complete playable SlotMachine scene.
        /// </summary>
        [MenuItem(MenuPath)]
        public static void BuildCompleteSceneAndAssets()
        {
            try
            {
                EnsureFolder(SymbolsFolder);
                EnsureFolder(PrefabsFolder);
                EnsureFolder(ScenesFolder);

                ConfigureAndSliceUiSprites();

                // Create/repair and flush all persistent assets BEFORE opening the new scene.
                bool symbolsReady = CreateOrUpdateSymbolAssets();
                bool prefabReady = CreateOrUpdateSymbolSlotPrefab();
                AssetDatabase.SaveAssets();

                if (!symbolsReady || !prefabReady)
                {
                    Debug.LogError("[SlotMachineSceneSetup] Aborting scene build because required symbol assets or SymbolSlot.prefab could not be created.");
                    return;
                }

                // BuildAndSaveScene calls NewScene(EmptyScene, Single), which unloads unreferenced
                // assets from memory; it therefore reloads SymbolData and SymbolSlot.prefab AFTER
                // creating the new scene so no stale/unloaded object references are serialized.
                BuildAndSaveScene(out bool validationPassed);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (validationPassed)
                {
                    Debug.Log("[SlotMachineSceneSetup] Complete scene and assets built and validated successfully at " + ScenePath);
                }
                else
                {
                    Debug.LogError("[SlotMachineSceneSetup] Scene built with validation errors. Check the Console errors above.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SlotMachineSceneSetup] Setup failed: {ex.Message}\n{ex.StackTrace}");
            }
        }

        // --- Step 1: Sprite Import & Slicing ---

        private static void ConfigureAndSliceUiSprites()
        {
            string[] singleSpriteFiles = GetSingleSpriteFiles();
            for (int i = 0; i < singleSpriteFiles.Length; i++)
            {
                string path = $"{UiFolder}/{singleSpriteFiles[i]}";
                ConfigureSingleSprite(path);
            }

            SliceVerticalFourStateSheet($"{UiFolder}/slot_machine_buttons-03.png", "Btn_Next");
            SliceVerticalFourStateSheet($"{UiFolder}/slot_machine_buttons-04.png", "Btn_Prev");
        }

        private static void ConfigureSingleSprite(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[SlotMachineSceneSetup] Missing texture at '{assetPath}'.");
                return;
            }

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                dirty = true;
            }

            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                dirty = true;
            }

            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }

            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static void SliceVerticalFourStateSheet(string assetPath, string prefix)
        {
            // 256x1024 vertical stack ordered top-to-bottom: Normal, Highlighted, Pressed, Disabled.
            SliceDefinition[] slices =
            {
                new SliceDefinition($"{prefix}_Normal", new Rect(0f, 768f, 256f, 256f)),
                new SliceDefinition($"{prefix}_Highlighted", new Rect(0f, 512f, 256f, 256f)),
                new SliceDefinition($"{prefix}_Pressed", new Rect(0f, 256f, 256f, 256f)),
                new SliceDefinition($"{prefix}_Disabled", new Rect(0f, 0f, 256f, 256f))
            };

            SliceMultipleSprite(assetPath, slices);
        }

        private static void SliceMultipleSprite(string assetPath, SliceDefinition[] slices)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[SlotMachineSceneSetup] Missing sprite sheet at '{assetPath}'.");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;

            // Use SerializedObject against m_SpriteSheet.m_Sprites so slicing compiles cleanly
            // with zero CS0618 deprecation warnings even when com.unity.2d.sprite is not installed.
            SerializedObject serializedImporter = new SerializedObject(importer);
            SerializedProperty spritesProp = serializedImporter.FindProperty("m_SpriteSheet.m_Sprites");
            if (spritesProp == null)
            {
                Debug.LogError($"[SlotMachineSceneSetup] Could not access m_SpriteSheet.m_Sprites on '{assetPath}'.");
                return;
            }

            // Preserve existing sprite IDs/internalIDs by name so re-running setup keeps asset references intact.
            Dictionary<string, string> existingSpriteIds = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, long> existingInternalIds = new Dictionary<string, long>(StringComparer.Ordinal);
            for (int i = 0; i < spritesProp.arraySize; i++)
            {
                SerializedProperty existing = spritesProp.GetArrayElementAtIndex(i);
                SerializedProperty nameProp = existing.FindPropertyRelative("m_Name");
                if (nameProp == null || string.IsNullOrEmpty(nameProp.stringValue))
                {
                    continue;
                }

                SerializedProperty idProp = existing.FindPropertyRelative("m_SpriteID");
                if (idProp != null && !string.IsNullOrEmpty(idProp.stringValue))
                {
                    existingSpriteIds[nameProp.stringValue] = idProp.stringValue;
                }

                SerializedProperty internalIdProp = existing.FindPropertyRelative("m_InternalID");
                if (internalIdProp != null && internalIdProp.longValue != 0)
                {
                    existingInternalIds[nameProp.stringValue] = internalIdProp.longValue;
                }
            }

            spritesProp.arraySize = slices.Length;
            for (int i = 0; i < slices.Length; i++)
            {
                SliceDefinition slice = slices[i];
                SerializedProperty element = spritesProp.GetArrayElementAtIndex(i);

                SetStringProp(element, "m_Name", slice.Name);

                SerializedProperty rectProp = element.FindPropertyRelative("m_Rect");
                if (rectProp != null)
                {
                    rectProp.rectValue = slice.Rect;
                }

                SerializedProperty alignmentProp = element.FindPropertyRelative("m_Alignment");
                if (alignmentProp != null)
                {
                    alignmentProp.intValue = (int)SpriteAlignment.Center;
                }

                SerializedProperty pivotProp = element.FindPropertyRelative("m_Pivot");
                if (pivotProp != null)
                {
                    pivotProp.vector2Value = new Vector2(0.5f, 0.5f);
                }

                SerializedProperty borderProp = element.FindPropertyRelative("m_Border");
                if (borderProp != null)
                {
                    borderProp.vector4Value = Vector4.zero;
                }

                string spriteId = existingSpriteIds.TryGetValue(slice.Name, out string savedGuid)
                    ? savedGuid
                    : CreateDeterministicHexId($"{assetPath}:{slice.Name}");
                SetStringProp(element, "m_SpriteID", spriteId);

                long internalId = existingInternalIds.TryGetValue(slice.Name, out long savedInternalId)
                    ? savedInternalId
                    : CreateDeterministicInternalId($"{assetPath}:{slice.Name}");
                SerializedProperty internalProp = element.FindPropertyRelative("m_InternalID");
                if (internalProp != null)
                {
                    internalProp.longValue = internalId;
                }
            }

            serializedImporter.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(importer);
            AssetDatabase.WriteImportSettingsIfDirty(assetPath);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        // --- Step 2: SymbolData ScriptableObjects ---

        private static bool CreateOrUpdateSymbolAssets()
        {
            bool allValid = true;
            SymbolDefinition[] symbolDefinitions = GetSymbolDefinitions();

            for (int i = 0; i < symbolDefinitions.Length; i++)
            {
                SymbolDefinition def = symbolDefinitions[i];
                string assetPath = $"{SymbolsFolder}/{def.AssetName}.asset";
                SymbolData symbol = AssetDatabase.LoadAssetAtPath<SymbolData>(assetPath);

                // Repair corrupted/empty/wrong-type files at the target path by recreating cleanly.
                if (symbol == null)
                {
                    if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath)))
                    {
                        AssetDatabase.DeleteAsset(assetPath);
                    }

                    symbol = ScriptableObject.CreateInstance<SymbolData>();
                    AssetDatabase.CreateAsset(symbol, assetPath);
                }

                if (symbol == null)
                {
                    Debug.LogError($"[SlotMachineSceneSetup] Failed to create SymbolData asset at '{assetPath}'.");
                    allValid = false;
                    continue;
                }

                Sprite sprite = LoadSingleSprite($"{UiFolder}/{def.SpriteFileName}");

                SerializedObject so = new SerializedObject(symbol);
                SetString(so, "symbolId", def.SymbolId);
                SetString(so, "displayName", def.DisplayName);
                SetObject(so, "sprite", sprite);
                SetInt(so, "threeOfAKindMultiplier", def.Multiplier);
                SetInt(so, "spawnWeight", def.SpawnWeight);
                SetBool(so, "isWild", def.IsWild);
                SetBool(so, "isBonusScatter", def.IsBonusScatter);
                so.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(symbol);
            }

            return allValid;
        }

        private static List<SymbolData> LoadSymbolAssets()
        {
            SymbolDefinition[] symbolDefinitions = GetSymbolDefinitions();
            List<SymbolData> results = new List<SymbolData>(symbolDefinitions.Length);

            for (int i = 0; i < symbolDefinitions.Length; i++)
            {
                string assetPath = $"{SymbolsFolder}/{symbolDefinitions[i].AssetName}.asset";
                SymbolData symbol = AssetDatabase.LoadAssetAtPath<SymbolData>(assetPath);
                if (symbol == null)
                {
                    Debug.LogError($"[SlotMachineSceneSetup] Failed to load SymbolData asset at '{assetPath}'.");
                }

                results.Add(symbol);
            }

            return results;
        }

        // --- Step 3: SymbolSlot Prefab ---

        private static bool CreateOrUpdateSymbolSlotPrefab()
        {
            if (!SaveSymbolSlotPrefabInternal())
            {
                return false;
            }

            // Verify the saved prefab contains a valid ReelSymbolView with wired symbolImage.
            // If an older corrupted prefab asset existed on disk, delete and recreate it cleanly.
            ReelSymbolView loaded = LoadSymbolSlotPrefab();
            if (loaded == null || !IsValidSymbolSlotPrefab(loaded))
            {
                Debug.LogWarning($"[SlotMachineSceneSetup] Repairing invalid prefab at '{SymbolSlotPrefabPath}'.");
                AssetDatabase.DeleteAsset(SymbolSlotPrefabPath);

                if (!SaveSymbolSlotPrefabInternal())
                {
                    return false;
                }

                loaded = LoadSymbolSlotPrefab();
            }

            if (loaded == null || !IsValidSymbolSlotPrefab(loaded))
            {
                Debug.LogError($"[SlotMachineSceneSetup] SymbolSlot.prefab at '{SymbolSlotPrefabPath}' is invalid after save/repair.");
                return false;
            }

            return true;
        }

        private static bool SaveSymbolSlotPrefabInternal()
        {
            GameObject temp = new GameObject("SymbolSlot", typeof(RectTransform), typeof(Image), typeof(ReelSymbolView));
            try
            {
                RectTransform rect = temp.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(96f, 96f);

                Image img = temp.GetComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;

                ReelSymbolView view = temp.GetComponent<ReelSymbolView>();
                SerializedObject so = new SerializedObject(view);
                SetObject(so, "symbolImage", img);
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(temp, SymbolSlotPrefabPath, out bool saveSuccess);
                if (!saveSuccess)
                {
                    Debug.LogError($"[SlotMachineSceneSetup] Failed to save prefab at '{SymbolSlotPrefabPath}'.");
                    return false;
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(SymbolSlotPrefabPath, ImportAssetOptions.ForceUpdate);
            return true;
        }

        private static ReelSymbolView LoadSymbolSlotPrefab()
        {
            ReelSymbolView prefabComponent = AssetDatabase.LoadAssetAtPath<ReelSymbolView>(SymbolSlotPrefabPath);
            if (prefabComponent == null)
            {
                GameObject prefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(SymbolSlotPrefabPath);
                prefabComponent = prefabGo != null ? prefabGo.GetComponent<ReelSymbolView>() : null;
            }

            return prefabComponent;
        }

        private static bool IsValidSymbolSlotPrefab(ReelSymbolView prefabView)
        {
            if (prefabView == null || !AssetDatabase.Contains(prefabView))
            {
                return false;
            }

            SerializedObject so = new SerializedObject(prefabView);
            SerializedProperty imgProp = so.FindProperty("symbolImage");
            return imgProp != null && imgProp.objectReferenceValue != null;
        }

        // --- Step 4: Scene Construction ---

        private static void BuildAndSaveScene(out bool validationPassed)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Load persistent assets AFTER NewScene(EmptyScene, Single) because NewScene triggers
            // UnloadUnusedAssets(), which destroys any previously loaded unreferenced asset objects.
            List<SymbolData> symbolAssets = LoadSymbolAssets();
            ReelSymbolView symbolSlotPrefab = LoadSymbolSlotPrefab();
            if (symbolSlotPrefab == null)
            {
                Debug.LogError($"[SlotMachineSceneSetup] Could not load ReelSymbolView from '{SymbolSlotPrefabPath}' after creating scene.");
            }

            TMP_FontAsset fontAsset = LoadDefaultTmpFont();

            // Load single sprites.
            Sprite bgSprite = LoadSingleSprite($"{UiFolder}/bg_gradient.png");
            Sprite popupSprite = LoadSingleSprite($"{UiFolder}/popup.png");
            Sprite leverUpSprite = LoadSingleSprite($"{UiFolder}/slot-machine2.png");
            Sprite leverDownSprite = LoadSingleSprite($"{UiFolder}/slot-machine3.png");
            Sprite cabinetFrameSprite = LoadSingleSprite($"{UiFolder}/slot-machine4.png");
            Sprite cabinetBackSprite = LoadSingleSprite($"{UiFolder}/slot-machine5.png");
            Sprite middleBoxSprite = LoadSingleSprite($"{UiFolder}/slot_machine_Middle_box.png");

            // Load sliced multi-state button sprites.
            Dictionary<string, Sprite> nextSprites = LoadSubSprites($"{UiFolder}/slot_machine_buttons-03.png");
            Dictionary<string, Sprite> prevSprites = LoadSubSprites($"{UiFolder}/slot_machine_buttons-04.png");

            // Camera (2D orthographic, dark casino backdrop).
            GameObject cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);
            Camera cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.05f, 0.14f, 1f);

            // EventSystem using StandaloneInputModule (com.unity.inputsystem is not installed).
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            // Canvas.
            GameObject canvasGo = new GameObject(
                "Canvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(PopupController),
                typeof(CelebrationPopupController),
                typeof(UIManager));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();

            // Full-screen Background.
            CreateUiImage("Background", canvasRect, bgSprite, Vector2.zero, Vector2.zero, false, stretch: true);

            // SlotMachineRoot (816x624, anchored pos (0, 40), scale 1.15).
            RectTransform cabinetRoot = CreateUiRect("SlotMachineRoot", canvasRect, new Vector2(0f, 40f), new Vector2(816f, 624f));
            cabinetRoot.localScale = new Vector3(1.15f, 1.15f, 1f);

            // CabinetBack.
            CreateUiImage("CabinetBack", cabinetRoot, cabinetBackSprite, Vector2.zero, new Vector2(816f, 624f), false);

            // ReelMaskWindow with RectMask2D matching the slot-machine4 cutout.
            RectTransform reelWindow = CreateUiRect("ReelMaskWindow", cabinetRoot, new Vector2(4.5f, -38.5f), new Vector2(368f, 210f));
            reelWindow.gameObject.AddComponent<RectMask2D>();

            List<ReelController> reels = new List<ReelController>(3);
            // -130 / 0 / +130 aligns the three reels dead-center inside the slot-machine4.png window cutouts.
            float[] reelPositionsX = { -130f, 0f, 130f };
            for (int i = 0; i < reelPositionsX.Length; i++)
            {
                RectTransform reelRect = CreateUiRect($"Reel_{i}", reelWindow, new Vector2(reelPositionsX[i], 0f), new Vector2(110f, 210f));
                ReelController reel = reelRect.gameObject.AddComponent<ReelController>();
                SerializedObject reelSo = new SerializedObject(reel);
                SetObject(reelSo, "symbolSlotPrefab", symbolSlotPrefab);
                reelSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(reel);
                reels.Add(reel);
            }

            // CabinetFrame on top of reels so borders frame the spinning strips cleanly.
            CreateUiImage("CabinetFrame", cabinetRoot, cabinetFrameSprite, Vector2.zero, new Vector2(816f, 624f), false);

            // MiddlePaylineBox centered over the middle row of ReelMaskWindow (transparent while idle; pulses gold on win).
            Image middlePaylineHighlight = CreateUiImage(
                "MiddlePaylineBox",
                cabinetRoot,
                middleBoxSprite,
                new Vector2(4.5f, -38.5f),
                new Vector2(380f, 108f),
                raycastTarget: false);
            middlePaylineHighlight.preserveAspect = false;
            middlePaylineHighlight.color = new Color(1f, 1f, 1f, 0f);

            // LeverImage with LeverAnimator wired to slot-machine2 (up) and slot-machine3 (down).
            Image leverImage = CreateUiImage("LeverImage", cabinetRoot, leverUpSprite, Vector2.zero, new Vector2(816f, 624f), false);
            LeverAnimator leverAnimator = leverImage.gameObject.AddComponent<LeverAnimator>();
            SerializedObject leverSo = new SerializedObject(leverAnimator);
            SetObject(leverSo, "leverImage", leverImage);
            SetObject(leverSo, "leverUpSprite", leverUpSprite);
            SetObject(leverSo, "leverDownSprite", leverDownSprite);
            SetFloat(leverSo, "holdDownDuration", 0.25f);
            leverSo.ApplyModifiedPropertiesWithoutUndo();

            // Clickable transparent LeverHitbox directly over the measured red knob & arm bounds of slot-machine2.png
            // (opaque bbox 92x270 centered at (310.5, -119.0) inside 816x624 cabinet, padded slightly for easy clicking).
            Image leverHitboxImage = CreateUiImage("LeverHitbox", cabinetRoot, null, new Vector2(310.5f, -119f), new Vector2(108f, 286f), raycastTarget: true);
            leverHitboxImage.color = new Color(1f, 1f, 1f, 0f);
            Button leverButton = leverHitboxImage.gameObject.AddComponent<Button>();
            leverButton.targetGraphic = leverHitboxImage;
            leverButton.transition = Selectable.Transition.None;

            // Reel2AnticipationGlow: bold multi-layered glowing gold border placed in front of CabinetFrame
            // and MiddlePaylineBox over Reel 2's cutout (134.5, -38.5), hidden until near-miss anticipation.
            RectTransform anticipationGlowRect = CreateHollowGlowFrame(
                "Reel2AnticipationGlow",
                cabinetRoot,
                new Vector2(134.5f, -38.5f),
                innerSize: new Vector2(108f, 210f),
                rimThickness: 8f,
                haloThickness: 16f,
                out CanvasGroup anticipationCanvasGroup);
            anticipationGlowRect.gameObject.SetActive(false);

            // FloatingWinText centered just above the middle payline with dark outline + shadow for legibility.
            TMP_Text floatingWinText = CreateTmpText(
                "FloatingWinText",
                cabinetRoot,
                fontAsset,
                string.Empty,
                46f,
                FontStyles.Bold,
                new Color(0.5f, 1f, 0.62f, 1f),
                new Vector2(4.5f, 40f),
                new Vector2(360f, 64f));
            Outline floatingOutline = floatingWinText.gameObject.AddComponent<Outline>();
            floatingOutline.effectColor = new Color(0.05f, 0.04f, 0.12f, 0.96f);
            floatingOutline.effectDistance = new Vector2(2.5f, -2.5f);
            Shadow floatingShadow = floatingWinText.gameObject.AddComponent<Shadow>();
            floatingShadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            floatingShadow.effectDistance = new Vector2(3f, -4f);
            floatingWinText.gameObject.SetActive(false);

            // --- HUD ---
            RectTransform hudRoot = CreateUiRect("HUD", canvasRect, Vector2.zero, Vector2.zero, stretch: true);

            // Top-left Stats button mirroring top-right SFX pill button.
            Button statsButton = CreateStyledPillButton(
                "StatsButton",
                hudRoot,
                new Vector2(-848f, 474f),
                new Vector2(132f, 56f),
                fontAsset,
                "STATS",
                24f,
                out _);

            // Free-spins banner positioned cleanly in the left top bay so it never collides with JackpotBanner or StatsButton.
            TMP_Text freeSpinsText = CreateTmpText(
                "FreeSpinsText",
                hudRoot,
                fontAsset,
                string.Empty,
                32f,
                FontStyles.Bold,
                new Color(1f, 0.86f, 0.28f, 1f),
                new Vector2(-498f, 474f),
                new Vector2(420f, 48f));
            freeSpinsText.gameObject.SetActive(false);

            // Centered Progressive Mini-Jackpot banner above the cabinet (clear of SlotMachineRoot top edge ~+399).
            Image jackpotBorder = CreateUiImage("JackpotBanner", hudRoot, null, new Vector2(0f, 474f), new Vector2(440f, 74f), raycastTarget: false);
            jackpotBorder.color = new Color(0.96f, 0.78f, 0.25f, 1f);
            RectTransform jackpotBannerTransform = jackpotBorder.rectTransform;

            RectTransform jackpotInner = CreateUiRect("JackpotFill", jackpotBannerTransform, Vector2.zero, Vector2.zero, stretch: true);
            jackpotInner.offsetMin = new Vector2(3f, 3f);
            jackpotInner.offsetMax = new Vector2(-3f, -3f);
            Image jackpotFill = jackpotInner.gameObject.AddComponent<Image>();
            jackpotFill.color = new Color(0.09f, 0.08f, 0.24f, 0.96f);
            jackpotFill.raycastTarget = false;

            CreateTmpText(
                "JackpotLabel",
                jackpotInner,
                fontAsset,
                "MINI JACKPOT",
                18f,
                FontStyles.Bold,
                new Color(1f, 0.86f, 0.35f, 1f),
                new Vector2(0f, 18f),
                new Vector2(400f, 24f));
            TMP_Text jackpotValueText = CreateTmpText(
                "JackpotValueText",
                jackpotInner,
                fontAsset,
                "5,000",
                36f,
                FontStyles.Bold,
                Color.white,
                new Vector2(0f, -12f),
                new Vector2(400f, 40f));

            // Top-right Mute/SFX styled pill button.
            Button muteButton = CreateStyledPillButton(
                "MuteButton",
                hudRoot,
                new Vector2(848f, 474f),
                new Vector2(132f, 56f),
                fontAsset,
                "SFX",
                24f,
                out TMP_Text muteButtonLabel);

            // Status banner directly below cabinet.
            TMP_Text statusText = CreateTmpText(
                "StatusText",
                hudRoot,
                fontAsset,
                "READY",
                32f,
                FontStyles.Bold,
                new Color(1f, 0.94f, 0.72f, 1f),
                new Vector2(0f, -356f),
                new Vector2(1050f, 48f));

            // Bottom control bar backdrop for readability over the gradient.
            Image controlBar = CreateUiImage(
                "ControlBarBackdrop",
                hudRoot,
                null,
                new Vector2(0f, -456f),
                new Vector2(1780f, 128f),
                raycastTarget: false);
            controlBar.color = new Color(0.05f, 0.04f, 0.12f, 0.72f);

            // Balance readout.
            CreateTmpText(
                "BalanceLabel",
                hudRoot,
                fontAsset,
                "BALANCE",
                22f,
                FontStyles.Bold,
                new Color(0.76f, 0.8f, 0.96f, 1f),
                new Vector2(-710f, -424f),
                new Vector2(240f, 32f));
            TMP_Text balanceText = CreateTmpText(
                "BalanceText",
                hudRoot,
                fontAsset,
                "1,000",
                40f,
                FontStyles.Bold,
                Color.white,
                new Vector2(-710f, -468f),
                new Vector2(240f, 52f));

            // Bet selector (- [BET] +).
            Button betDownButton = CreateSpriteSwapButton(
                "BetDownButton",
                hudRoot,
                prevSprites,
                "Btn_Prev",
                new Vector2(-470f, -456f),
                new Vector2(74f, 74f),
                fontAsset,
                string.Empty,
                20f,
                Vector2.zero,
                out _);
            CreateTmpText(
                "BetLabel",
                hudRoot,
                fontAsset,
                "BET",
                22f,
                FontStyles.Bold,
                new Color(0.76f, 0.8f, 0.96f, 1f),
                new Vector2(-360f, -424f),
                new Vector2(140f, 32f));
            TMP_Text betText = CreateTmpText(
                "BetText",
                hudRoot,
                fontAsset,
                "10",
                40f,
                FontStyles.Bold,
                new Color(1f, 0.9f, 0.45f, 1f),
                new Vector2(-360f, -468f),
                new Vector2(140f, 52f));
            Button betUpButton = CreateSpriteSwapButton(
                "BetUpButton",
                hudRoot,
                nextSprites,
                "Btn_Next",
                new Vector2(-250f, -456f),
                new Vector2(74f, 74f),
                fontAsset,
                string.Empty,
                20f,
                Vector2.zero,
                out _);

            // Spin button (center, larger and prominent).
            Button spinButton = CreateSpriteSwapButton(
                "SpinButton",
                hudRoot,
                nextSprites,
                "Btn_Next",
                new Vector2(0f, -444f),
                new Vector2(116f, 116f),
                fontAsset,
                "SPIN",
                26f,
                new Vector2(0f, -60f),
                out _);

            // Win readout.
            CreateTmpText(
                "WinLabel",
                hudRoot,
                fontAsset,
                "WIN",
                22f,
                FontStyles.Bold,
                new Color(0.76f, 0.8f, 0.96f, 1f),
                new Vector2(280f, -424f),
                new Vector2(200f, 32f));
            TMP_Text winText = CreateTmpText(
                "WinText",
                hudRoot,
                fontAsset,
                "0",
                40f,
                FontStyles.Bold,
                new Color(0.45f, 1f, 0.62f, 1f),
                new Vector2(280f, -468f),
                new Vector2(200f, 52f));

            // Auto-Spin toggle styled pill button.
            Button autoSpinButton = CreateStyledPillButton(
                "AutoSpinButton",
                hudRoot,
                new Vector2(560f, -456f),
                new Vector2(160f, 64f),
                fontAsset,
                "AUTO",
                24f,
                out TMP_Text autoSpinButtonLabel);

            // Paytable styled pill button.
            Button paytableButton = CreateStyledPillButton(
                "PaytableButton",
                hudRoot,
                new Vector2(752f, -456f),
                new Vector2(180f, 64f),
                fontAsset,
                "PAYTABLE",
                24f,
                out _);

            // --- PopupOverlay (inactive initially; controller stays on active Canvas so coroutines run) ---
            RectTransform popupOverlay = CreateUiRect("PopupOverlay", canvasRect, Vector2.zero, Vector2.zero, stretch: true);
            CanvasGroup popupCanvasGroup = popupOverlay.gameObject.AddComponent<CanvasGroup>();
            popupCanvasGroup.alpha = 0f;
            popupCanvasGroup.interactable = false;
            popupCanvasGroup.blocksRaycasts = false;

            Image popupBackdrop = CreateUiImage("Backdrop", popupOverlay, null, Vector2.zero, Vector2.zero, true, stretch: true);
            popupBackdrop.color = new Color(0f, 0f, 0f, 0.72f);

            Image popupPanel = CreateUiImage("PopupPanel", popupOverlay, popupSprite, Vector2.zero, new Vector2(1040f, 525f), true);
            popupPanel.preserveAspect = true;
            RectTransform popupPanelRect = popupPanel.rectTransform;

            TMP_Text popupTitle = CreateTmpText(
                "TitleText",
                popupPanelRect,
                fontAsset,
                "TITLE",
                42f,
                FontStyles.Bold,
                new Color(1f, 0.88f, 0.35f, 1f),
                new Vector2(0f, 182f),
                new Vector2(860f, 58f));

            TMP_Text popupMessage = CreateTmpText(
                "MessageText",
                popupPanelRect,
                fontAsset,
                string.Empty,
                24f,
                FontStyles.Normal,
                Color.white,
                new Vector2(0f, 20f),
                new Vector2(860f, 260f));
            popupMessage.textWrappingMode = TextWrappingModes.Normal;
            popupMessage.lineSpacing = 6f;
            popupMessage.enableAutoSizing = true;
            popupMessage.fontSizeMin = 15f;
            popupMessage.fontSizeMax = 24f;

            // Styled gold-bordered dark navy pill buttons with dynamic TMP labels (replacing baked YES/NO sprites).
            Button yesButton = CreateSelfContainedPillButton(
                "YesButton",
                popupPanelRect,
                new Vector2(-150f, -168f),
                new Vector2(210f, 68f),
                fontAsset,
                "YES",
                26f,
                out TMP_Text yesButtonLabel);
            Button noButton = CreateSelfContainedPillButton(
                "NoButton",
                popupPanelRect,
                new Vector2(150f, -168f),
                new Vector2(210f, 68f),
                fontAsset,
                "NO",
                26f,
                out TMP_Text noButtonLabel);

            popupOverlay.gameObject.SetActive(false);

            PopupController popupController = canvasGo.GetComponent<PopupController>();
            SerializedObject popupSo = new SerializedObject(popupController);
            SetObject(popupSo, "popupRoot", popupOverlay.gameObject);
            SetObject(popupSo, "canvasGroup", popupCanvasGroup);
            SetObject(popupSo, "panelTransform", popupPanelRect);
            SetObject(popupSo, "titleText", popupTitle);
            SetObject(popupSo, "messageText", popupMessage);
            SetObject(popupSo, "yesButton", yesButton);
            SetObject(popupSo, "noButton", noButton);
            SetObject(popupSo, "yesButtonLabel", yesButtonLabel);
            SetObject(popupSo, "noButtonLabel", noButtonLabel);
            SetFloat(popupSo, "animDuration", 0.18f);
            popupSo.ApplyModifiedPropertiesWithoutUndo();

            // --- CelebrationOverlay (inactive initially; controller stays on active Canvas so coroutines run) ---
            RectTransform celebrationOverlay = CreateUiRect("CelebrationOverlay", canvasRect, Vector2.zero, Vector2.zero, stretch: true);
            CanvasGroup celebrationCanvasGroup = celebrationOverlay.gameObject.AddComponent<CanvasGroup>();
            celebrationCanvasGroup.alpha = 0f;
            celebrationCanvasGroup.interactable = false;
            celebrationCanvasGroup.blocksRaycasts = false;

            Image celebrationBackdrop = CreateUiImage("Backdrop", celebrationOverlay, null, Vector2.zero, Vector2.zero, true, stretch: true);
            celebrationBackdrop.color = new Color(0f, 0f, 0f, 0.78f);

            // Full-screen coin burst layer rendered behind the modal text so coins fountain outward cleanly.
            RectTransform coinBurstRect = CreateUiRect("CoinBurstLayer", celebrationOverlay, Vector2.zero, Vector2.zero, stretch: true);
            CoinBurstVfx coinBurstVfx = coinBurstRect.gameObject.AddComponent<CoinBurstVfx>();
            SerializedObject coinSo = new SerializedObject(coinBurstVfx);
            SetObject(coinSo, "container", coinBurstRect);
            SetInt(coinSo, "poolSize", 48);
            SetFloat(coinSo, "gravity", 1150f);
            coinSo.ApplyModifiedPropertiesWithoutUndo();

            // Gold-framed celebration panel.
            Image celebBorder = CreateUiImage("CelebrationPanel", celebrationOverlay, null, Vector2.zero, new Vector2(820f, 460f), raycastTarget: true);
            celebBorder.color = new Color(0.96f, 0.78f, 0.26f, 1f);
            RectTransform celebPanelRect = celebBorder.rectTransform;

            RectTransform celebFillRect = CreateUiRect("PanelFill", celebPanelRect, Vector2.zero, Vector2.zero, stretch: true);
            celebFillRect.offsetMin = new Vector2(6f, 6f);
            celebFillRect.offsetMax = new Vector2(-6f, -6f);
            Image celebFill = celebFillRect.gameObject.AddComponent<Image>();
            celebFill.color = new Color(0.08f, 0.07f, 0.22f, 0.97f);
            celebFill.raycastTarget = false;

            TMP_Text celebTitle = CreateTmpText(
                "TitleText",
                celebFillRect,
                fontAsset,
                "JACKPOT!",
                58f,
                FontStyles.Bold,
                new Color(1f, 0.88f, 0.28f, 1f),
                new Vector2(0f, 138f),
                new Vector2(740f, 74f));

            TMP_Text celebSubtitle = CreateTmpText(
                "SubtitleText",
                celebFillRect,
                fontAsset,
                string.Empty,
                28f,
                FontStyles.Bold,
                new Color(0.9f, 0.95f, 1f, 1f),
                new Vector2(0f, 62f),
                new Vector2(720f, 46f));

            TMP_Text celebAmount = CreateTmpText(
                "AmountText",
                celebFillRect,
                fontAsset,
                "0",
                72f,
                FontStyles.Bold,
                new Color(1f, 0.92f, 0.36f, 1f),
                new Vector2(0f, -24f),
                new Vector2(720f, 92f));

            Button collectButton = CreateStyledPillButton(
                "CollectButton",
                celebFillRect,
                new Vector2(0f, -142f),
                new Vector2(240f, 72f),
                fontAsset,
                "COLLECT",
                30f,
                out TMP_Text collectButtonLabel);

            celebrationOverlay.gameObject.SetActive(false);

            CelebrationPopupController celebrationPopup = canvasGo.GetComponent<CelebrationPopupController>();
            SerializedObject celebSo = new SerializedObject(celebrationPopup);
            SetObject(celebSo, "celebrationRoot", celebrationOverlay.gameObject);
            SetObject(celebSo, "canvasGroup", celebrationCanvasGroup);
            SetObject(celebSo, "panelTransform", celebPanelRect);
            SetObject(celebSo, "titleText", celebTitle);
            SetObject(celebSo, "subtitleText", celebSubtitle);
            SetObject(celebSo, "amountText", celebAmount);
            SetObject(celebSo, "collectButton", collectButton);
            SetObject(celebSo, "collectButtonLabel", collectButtonLabel);
            SetObject(celebSo, "coinBurstVfx", coinBurstVfx);
            SetObject(celebSo, "cabinetShakeTarget", cabinetRoot);
            celebSo.ApplyModifiedPropertiesWithoutUndo();

            // --- GameManager ---
            GameObject gameManagerGo = new GameObject("GameManager", typeof(AudioSource), typeof(AudioManager), typeof(SlotMachineManager));
            AudioSource sfxSource = gameManagerGo.GetComponent<AudioSource>();
            sfxSource.playOnAwake = false;

            AudioManager audioManager = gameManagerGo.GetComponent<AudioManager>();
            SerializedObject audioSo = new SerializedObject(audioManager);
            SetObject(audioSo, "sfxSource", sfxSource);
            audioSo.ApplyModifiedPropertiesWithoutUndo();

            SlotMachineManager slotMachineManager = gameManagerGo.GetComponent<SlotMachineManager>();
            SerializedObject managerSo = new SerializedObject(slotMachineManager);
            SetObjectList(managerSo, "symbols", symbolAssets);
            SetObjectList(managerSo, "reels", reels);
            SetObject(managerSo, "leverAnimator", leverAnimator);
            SetObject(managerSo, "audioManager", audioManager);
            SetBool(managerSo, "enableCherryPartialPay", false);
            SetFloat(managerSo, "twoCherryMultiplier", 0f);
            SetFloat(managerSo, "oneCherryLeftReelMultiplier", 0f);
            managerSo.ApplyModifiedPropertiesWithoutUndo();

            // --- UIManager on Canvas ---
            UIManager uiManager = canvasGo.GetComponent<UIManager>();
            SerializedObject uiSo = new SerializedObject(uiManager);
            SetObject(uiSo, "slotMachineManager", slotMachineManager);
            SetObject(uiSo, "audioManager", audioManager);
            SetObject(uiSo, "popupController", popupController);
            SetObject(uiSo, "celebrationPopup", celebrationPopup);
            SetObject(uiSo, "balanceText", balanceText);
            SetObject(uiSo, "betText", betText);
            SetObject(uiSo, "winText", winText);
            SetObject(uiSo, "statusText", statusText);
            SetObject(uiSo, "freeSpinsText", freeSpinsText);
            SetObject(uiSo, "autoSpinButtonLabel", autoSpinButtonLabel);
            SetObject(uiSo, "muteButtonLabel", muteButtonLabel);
            SetObject(uiSo, "jackpotValueText", jackpotValueText);
            SetObject(uiSo, "floatingWinText", floatingWinText);
            SetObject(uiSo, "spinButton", spinButton);
            SetObject(uiSo, "betUpButton", betUpButton);
            SetObject(uiSo, "betDownButton", betDownButton);
            SetObject(uiSo, "autoSpinButton", autoSpinButton);
            SetObject(uiSo, "paytableButton", paytableButton);
            SetObject(uiSo, "muteButton", muteButton);
            SetObject(uiSo, "leverButton", leverButton);
            SetObject(uiSo, "statsButton", statsButton);
            SetObject(uiSo, "middlePaylineHighlight", middlePaylineHighlight);
            SetObject(uiSo, "jackpotBannerTransform", jackpotBannerTransform);
            SetObject(uiSo, "reel2AnticipationGlow", anticipationGlowRect.gameObject);
            SetObject(uiSo, "reel2AnticipationCanvasGroup", anticipationCanvasGroup);
            uiSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(leverAnimator);
            EditorUtility.SetDirty(audioManager);
            EditorUtility.SetDirty(slotMachineManager);
            EditorUtility.SetDirty(popupController);
            EditorUtility.SetDirty(coinBurstVfx);
            EditorUtility.SetDirty(celebrationPopup);
            EditorUtility.SetDirty(uiManager);

            validationPassed = ValidateSceneSetup(
                reels,
                slotMachineManager,
                popupController,
                celebrationPopup,
                coinBurstVfx,
                uiManager);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterSceneAtBuildIndexZero(ScenePath);
        }

        private static bool ValidateSceneSetup(
            IReadOnlyList<ReelController> reels,
            SlotMachineManager slotMachineManager,
            PopupController popupController,
            CelebrationPopupController celebrationPopup,
            CoinBurstVfx coinBurstVfx,
            UIManager uiManager)
        {
            bool allValid = true;

            if (reels == null || reels.Count != 3)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: expected exactly 3 ReelController instances.");
                allValid = false;
            }
            else
            {
                for (int i = 0; i < reels.Count; i++)
                {
                    if (reels[i] == null)
                    {
                        Debug.LogError($"[SlotMachineSceneSetup] Validation failed: Reel_{i} is null.");
                        allValid = false;
                        continue;
                    }

                    allValid &= ValidatePersistentAssetReference(reels[i], "symbolSlotPrefab", $"Reel_{i}");
                }
            }

            if (slotMachineManager == null)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: SlotMachineManager is null.");
                allValid = false;
            }
            else
            {
                SerializedObject managerSo = new SerializedObject(slotMachineManager);
                allValid &= ValidateObjectList(managerSo, "symbols", 4, "SlotMachineManager", requirePersistentAssets: true);
                allValid &= ValidateObjectList(managerSo, "reels", 3, "SlotMachineManager");
                allValid &= ValidateObjectReference(managerSo, "leverAnimator", "SlotMachineManager");
                allValid &= ValidateObjectReference(managerSo, "audioManager", "SlotMachineManager");
            }

            if (popupController == null)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: PopupController is null.");
                allValid = false;
            }
            else
            {
                SerializedObject popupSo = new SerializedObject(popupController);
                allValid &= ValidateObjectReference(popupSo, "popupRoot", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "canvasGroup", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "panelTransform", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "titleText", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "messageText", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "yesButton", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "noButton", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "yesButtonLabel", "PopupController");
                allValid &= ValidateObjectReference(popupSo, "noButtonLabel", "PopupController");
            }

            if (celebrationPopup == null)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: CelebrationPopupController is null.");
                allValid = false;
            }
            else
            {
                SerializedObject celebSo = new SerializedObject(celebrationPopup);
                allValid &= ValidateObjectReference(celebSo, "celebrationRoot", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "canvasGroup", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "panelTransform", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "titleText", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "subtitleText", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "amountText", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "collectButton", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "collectButtonLabel", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "coinBurstVfx", "CelebrationPopupController");
                allValid &= ValidateObjectReference(celebSo, "cabinetShakeTarget", "CelebrationPopupController");
            }

            if (coinBurstVfx == null)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: CoinBurstVfx is null.");
                allValid = false;
            }
            else
            {
                allValid &= ValidateObjectReference(coinBurstVfx, "container", "CoinBurstVfx");
            }

            if (uiManager == null)
            {
                Debug.LogError("[SlotMachineSceneSetup] Validation failed: UIManager is null.");
                allValid = false;
            }
            else
            {
                SerializedObject uiSo = new SerializedObject(uiManager);
                string[] requiredUiFields =
                {
                    "slotMachineManager",
                    "audioManager",
                    "popupController",
                    "celebrationPopup",
                    "balanceText",
                    "betText",
                    "winText",
                    "statusText",
                    "freeSpinsText",
                    "autoSpinButtonLabel",
                    "muteButtonLabel",
                    "jackpotValueText",
                    "floatingWinText",
                    "spinButton",
                    "betUpButton",
                    "betDownButton",
                    "autoSpinButton",
                    "paytableButton",
                    "muteButton",
                    "leverButton",
                    "statsButton",
                    "middlePaylineHighlight",
                    "jackpotBannerTransform",
                    "reel2AnticipationGlow",
                    "reel2AnticipationCanvasGroup"
                };

                for (int i = 0; i < requiredUiFields.Length; i++)
                {
                    allValid &= ValidateObjectReference(uiSo, requiredUiFields[i], "UIManager");
                }
            }

            return allValid;
        }

        private static bool ValidateObjectReference(UnityEngine.Object target, string fieldName, string ownerName)
        {
            return ValidateObjectReference(new SerializedObject(target), fieldName, ownerName);
        }

        private static bool ValidateObjectReference(SerializedObject so, string fieldName, string ownerName)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop == null || prop.objectReferenceValue == null)
            {
                Debug.LogError($"[SlotMachineSceneSetup] Validation failed: {ownerName}.{fieldName} is null.");
                return false;
            }

            return true;
        }

        private static bool ValidatePersistentAssetReference(UnityEngine.Object target, string fieldName, string ownerName)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop == null || prop.objectReferenceValue == null || !AssetDatabase.Contains(prop.objectReferenceValue))
            {
                Debug.LogError($"[SlotMachineSceneSetup] Validation failed: {ownerName}.{fieldName} is null or not a persistent asset.");
                return false;
            }

            return true;
        }

        private static bool ValidateObjectList(SerializedObject so, string fieldName, int expectedCount, string ownerName, bool requirePersistentAssets = false)
        {
            SerializedProperty listProp = so.FindProperty(fieldName);
            if (listProp == null || listProp.arraySize != expectedCount)
            {
                int actual = listProp != null ? listProp.arraySize : -1;
                Debug.LogError($"[SlotMachineSceneSetup] Validation failed: {ownerName}.{fieldName} expected {expectedCount} items, found {actual}.");
                return false;
            }

            bool valid = true;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                UnityEngine.Object item = listProp.GetArrayElementAtIndex(i).objectReferenceValue;
                if (item == null || (requirePersistentAssets && !AssetDatabase.Contains(item)))
                {
                    string reason = item == null ? "is null" : "is not a persistent asset";
                    Debug.LogError($"[SlotMachineSceneSetup] Validation failed: {ownerName}.{fieldName}[{i}] {reason}.");
                    valid = false;
                }
            }

            return valid;
        }

        private static void RegisterSceneAtBuildIndexZero(string scenePath)
        {
            List<EditorBuildSettingsScene> updated = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(scenePath, true)
            };

            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (!string.Equals(existing[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    updated.Add(existing[i]);
                }
            }

            EditorBuildSettings.scenes = updated.ToArray();
        }

        // --- UI Builder Helpers ---

        private static RectTransform CreateUiRect(
            string name,
            Transform parent,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            bool stretch = false)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();

            if (stretch)
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }
            else
            {
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = anchoredPosition;
                rect.sizeDelta = sizeDelta;
            }

            return rect;
        }

        private static Image CreateUiImage(
            string name,
            Transform parent,
            Sprite sprite,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            bool raycastTarget,
            bool stretch = false)
        {
            RectTransform rect = CreateUiRect(name, parent, anchoredPosition, sizeDelta, stretch);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = raycastTarget;
            if (sprite != null && !stretch)
            {
                image.preserveAspect = true;
            }

            return image;
        }

        private static TMP_Text CreateTmpText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string text,
            float fontSize,
            FontStyles fontStyle,
            Color color,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            RectTransform rect = CreateUiRect(name, parent, anchoredPosition, sizeDelta);
            TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
            {
                tmp.font = font;
            }

            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = fontStyle;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateSpriteSwapButton(
            string name,
            Transform parent,
            Dictionary<string, Sprite> sprites,
            string prefix,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            TMP_FontAsset font,
            string labelText,
            float labelFontSize,
            Vector2 labelOffset,
            out TMP_Text label)
        {
            sprites.TryGetValue($"{prefix}_Normal", out Sprite normal);
            sprites.TryGetValue($"{prefix}_Highlighted", out Sprite highlighted);
            sprites.TryGetValue($"{prefix}_Pressed", out Sprite pressed);
            sprites.TryGetValue($"{prefix}_Disabled", out Sprite disabled);

            Image image = CreateUiImage(name, parent, normal, anchoredPosition, sizeDelta, raycastTarget: true);
            image.preserveAspect = true;

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = highlighted,
                pressedSprite = pressed,
                selectedSprite = highlighted,
                disabledSprite = disabled
            };

            if (!string.IsNullOrEmpty(labelText))
            {
                label = CreateTmpText(
                    "Label",
                    image.rectTransform,
                    font,
                    labelText,
                    labelFontSize,
                    FontStyles.Bold,
                    Color.white,
                    labelOffset,
                    new Vector2(150f, 34f));
            }
            else
            {
                label = null;
            }

            return button;
        }

        private static RectTransform CreateHollowGlowFrame(
            string name,
            Transform parent,
            Vector2 anchoredPosition,
            Vector2 innerSize,
            float rimThickness,
            float haloThickness,
            out CanvasGroup canvasGroup)
        {
            Vector2 outerSize = new Vector2(innerSize.x + haloThickness * 2f, innerSize.y + haloThickness * 2f);
            RectTransform frameRoot = CreateUiRect(name, parent, anchoredPosition, outerSize);
            canvasGroup = frameRoot.gameObject.AddComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            // Layered hollow frames: soft amber halo -> bold bright gold rim -> hot white-gold core.
            AddBorderRing("Halo", frameRoot, innerSize, haloThickness, new Color(1f, 0.72f, 0.08f, 0.38f));
            AddBorderRing("GoldRim", frameRoot, innerSize, rimThickness, new Color(1f, 0.88f, 0.22f, 0.92f));
            AddBorderRing("CoreEdge", frameRoot, innerSize, 3.5f, new Color(1f, 0.98f, 0.72f, 1f));

            return frameRoot;
        }

        private static void AddBorderRing(string prefix, Transform parent, Vector2 innerSize, float thickness, Color color)
        {
            Vector2 outerSize = new Vector2(innerSize.x + thickness * 2f, innerSize.y + thickness * 2f);
            float halfInnerH = innerSize.y * 0.5f + thickness * 0.5f;
            float halfInnerW = innerSize.x * 0.5f + thickness * 0.5f;

            Image top = CreateUiImage($"{prefix}_Top", parent, null, new Vector2(0f, halfInnerH), new Vector2(outerSize.x, thickness), false);
            Image bottom = CreateUiImage($"{prefix}_Bottom", parent, null, new Vector2(0f, -halfInnerH), new Vector2(outerSize.x, thickness), false);
            Image left = CreateUiImage($"{prefix}_Left", parent, null, new Vector2(-halfInnerW, 0f), new Vector2(thickness, innerSize.y), false);
            Image right = CreateUiImage($"{prefix}_Right", parent, null, new Vector2(halfInnerW, 0f), new Vector2(thickness, innerSize.y), false);

            top.color = color;
            bottom.color = color;
            left.color = color;
            right.color = color;
        }

        private static Button CreateSelfContainedPillButton(
            string name,
            Transform parent,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            TMP_FontAsset font,
            string labelText,
            float fontSize,
            out TMP_Text label)
        {
            // Keep Button on the outer gold border root so SetActive(false) hides both border and fill cleanly.
            Image borderImage = CreateUiImage(name, parent, null, anchoredPosition, sizeDelta, raycastTarget: false);
            borderImage.color = new Color(0.95f, 0.78f, 0.28f, 1f);

            RectTransform fillRect = CreateUiRect("Fill", borderImage.rectTransform, Vector2.zero, Vector2.zero, stretch: true);
            fillRect.offsetMin = new Vector2(3f, 3f);
            fillRect.offsetMax = new Vector2(-3f, -3f);

            Image fillImage = fillRect.gameObject.AddComponent<Image>();
            fillImage.color = Color.white;
            fillImage.raycastTarget = true;

            Button button = borderImage.gameObject.AddComponent<Button>();
            button.targetGraphic = fillImage;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = new Color(0.11f, 0.12f, 0.28f, 1f),
                highlightedColor = new Color(0.2f, 0.22f, 0.48f, 1f),
                pressedColor = new Color(0.06f, 0.07f, 0.18f, 1f),
                selectedColor = new Color(0.2f, 0.22f, 0.48f, 1f),
                disabledColor = new Color(0.12f, 0.12f, 0.16f, 0.65f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            label = CreateTmpText(
                "Label",
                fillRect,
                font,
                labelText,
                fontSize,
                FontStyles.Bold,
                new Color(1f, 0.94f, 0.76f, 1f),
                Vector2.zero,
                Vector2.zero);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(6f, 2f);
            label.rectTransform.offsetMax = new Vector2(-6f, -2f);

            return button;
        }

        private static Button CreateStyledPillButton(
            string name,
            Transform parent,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            TMP_FontAsset font,
            string labelText,
            float fontSize,
            out TMP_Text label)
        {
            // Outer gold frame provides a crisp 4-sided border across all WebGL/Editor resolutions.
            Image borderImage = CreateUiImage(name + "Frame", parent, null, anchoredPosition, sizeDelta, raycastTarget: false);
            borderImage.color = new Color(0.95f, 0.78f, 0.28f, 1f);

            RectTransform innerRect = CreateUiRect(name, borderImage.rectTransform, Vector2.zero, Vector2.zero, stretch: true);
            innerRect.offsetMin = new Vector2(3f, 3f);
            innerRect.offsetMax = new Vector2(-3f, -3f);

            Image fillImage = innerRect.gameObject.AddComponent<Image>();
            fillImage.color = Color.white;
            fillImage.raycastTarget = true;

            Button button = innerRect.gameObject.AddComponent<Button>();
            button.targetGraphic = fillImage;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = new Color(0.11f, 0.12f, 0.28f, 1f),
                highlightedColor = new Color(0.2f, 0.22f, 0.48f, 1f),
                pressedColor = new Color(0.06f, 0.07f, 0.18f, 1f),
                selectedColor = new Color(0.2f, 0.22f, 0.48f, 1f),
                disabledColor = new Color(0.12f, 0.12f, 0.16f, 0.65f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            label = CreateTmpText(
                "Label",
                innerRect,
                font,
                labelText,
                fontSize,
                FontStyles.Bold,
                new Color(1f, 0.94f, 0.76f, 1f),
                Vector2.zero,
                Vector2.zero);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(6f, 2f);
            label.rectTransform.offsetMax = new Vector2(-6f, -2f);

            return button;
        }

        // --- Asset & SerializedObject Helpers ---

        private static Sprite LoadSingleSprite(string assetPath)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                Debug.LogWarning($"[SlotMachineSceneSetup] Failed to load sprite at '{assetPath}'.");
            }

            return sprite;
        }

        private static Dictionary<string, Sprite> LoadSubSprites(string assetPath)
        {
            Dictionary<string, Sprite> map = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite sprite && !string.IsNullOrEmpty(sprite.name))
                {
                    map[sprite.name] = sprite;
                }
            }

            return map;
        }

        private static TMP_FontAsset LoadDefaultTmpFont()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultTmpFontPath);
            if (font != null)
            {
                return font;
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static string CreateDeterministicHexId(string seed)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                StringBuilder sb = new StringBuilder(32);
                for (int i = 0; i < 16; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }

                return sb.ToString();
            }
        }

        private static long CreateDeterministicInternalId(string seed)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                long value = BitConverter.ToInt64(hash, 0) & long.MaxValue;
                return value == 0 ? 1L : value;
            }
        }

        private static void SetStringProp(SerializedProperty parent, string relativeName, string value)
        {
            SerializedProperty prop = parent.FindPropertyRelative(relativeName);
            if (prop != null)
            {
                prop.stringValue = value;
            }
        }

        private static void SetString(SerializedObject so, string fieldName, string value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.stringValue = value;
            }
        }

        private static void SetInt(SerializedObject so, string fieldName, int value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.intValue = value;
            }
        }

        private static void SetFloat(SerializedObject so, string fieldName, float value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.floatValue = value;
            }
        }

        private static void SetBool(SerializedObject so, string fieldName, bool value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.boolValue = value;
            }
        }

        private static void SetObject(SerializedObject so, string fieldName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
            }
        }

        private static void SetObjectList<T>(SerializedObject so, string fieldName, IReadOnlyList<T> items) where T : UnityEngine.Object
        {
            SerializedProperty listProp = so.FindProperty(fieldName);
            if (listProp == null)
            {
                return;
            }

            listProp.arraySize = items != null ? items.Count : 0;
            for (int i = 0; i < listProp.arraySize; i++)
            {
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }
    }
}
#endif
