using System;
using System.IO;
using FirstGame.Camera;
using FirstGame.Player;
using FirstGame.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace FirstGame.Editor
{
    /// <summary>
    /// Tools &gt; Setup HUD and Camera. Builds the whole mobile HUD, prepares the player,
    /// configures the third-person camera and wires every reference in one click.
    /// Safe to run more than once.
    /// </summary>
    public static class GameSetupBuilder
    {
        const string CanvasName = "MobileHUD";
        const string ArtFolder = "Assets/Art/UI";

        [MenuItem("Tools/Setup HUD and Camera")]
        public static void Setup()
        {
            try
            {
                Sprite circle = EnsureSprite("PlaceholderCircle", Circle, 64);
                Sprite rounded = EnsureSprite("PlaceholderRounded", Rounded, 64);
                Sprite ring = EnsureSprite("PlaceholderRing", Ring, 64);
                Sprite gear = EnsureSprite("PlaceholderGear", Gear, 64);
                Sprite heartFull = EnsureSprite("HeartFull", HeartFull, 64);
                Sprite heartHalf = EnsureSprite("HeartHalf", HeartHalf, 64);
                Sprite heartEmpty = EnsureSprite("HeartEmpty", HeartEmpty, 64);

                PlayerController player = ResolvePlayer();
                ConfigureCamera(player);

                Canvas canvas = CreateCanvas();
                EnsureEventSystem();
                Transform safeArea = BuildSafeArea(canvas.transform);

                BuildTopLeft(safeArea, rounded);
                BuildTopCenter(safeArea, heartFull, heartHalf, heartEmpty);
                BuildTopRight(safeArea, rounded, gear);

                VirtualJoystick joystick = BuildJoystick(safeArea, circle);
                SprintToggle sprint = BuildSprintToggle(safeArea, rounded);

                BuildBottomRight(safeArea, circle, ring);

                HUDController hud = WireHud(canvas, joystick, sprint);
                WireGameplay(hud, player);

                hud.SetHealth(5f, 5f);
                hud.SetMagic(hud.MaxMagic, hud.MaxMagic);
                hud.SetJumpsRemaining(hud.MaxJumps);

                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();

                Debug.Log("[GameSetupBuilder] Mobile HUD, player and camera setup complete.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Setup failed", exception.Message, "OK");
            }
        }

        // ---------------------------------------------------------------- player & camera

        static PlayerController ResolvePlayer()
        {
            GameObject selected = Selection.activeGameObject;
            GameObject playerObject = GameObject.Find("Player");

            if (playerObject == null && selected != null && selected.scene.IsValid() &&
                selected.name.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                playerObject = selected;
            }

            if (playerObject == null)
            {
                playerObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                playerObject.name = "Player";
                playerObject.transform.position = new Vector3(0f, 1f, 0f);
                playerObject.transform.localScale = Vector3.one;
            }

            playerObject.tag = "Player";

            foreach (Collider collider in playerObject.GetComponents<Collider>())
            {
                if (!(collider is CharacterController))
                    UnityEngine.Object.DestroyImmediate(collider);
            }

            CharacterController characterController = playerObject.GetComponent<CharacterController>();
            if (characterController == null) characterController = playerObject.AddComponent<CharacterController>();
            characterController.height = 2f;
            characterController.radius = 0.4f;
            characterController.center = new Vector3(0f, 1f, 0f);
            characterController.stepOffset = 0.3f;
            characterController.slopeLimit = 45f;

            Animator animator = playerObject.GetComponent<Animator>();
            if (animator == null) animator = playerObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = EnsurePlayerAnimatorController();

            PlayerController controller = playerObject.GetComponent<PlayerController>();
            if (controller == null) controller = playerObject.AddComponent<PlayerController>();

            SerializedObject playerSo = new SerializedObject(controller);
            playerSo.FindProperty("maxJumps").intValue = 2;
            playerSo.FindProperty("jumpHeight").floatValue = 2f;
            playerSo.FindProperty("doubleJumpHeight").floatValue = 2.2f;
            playerSo.FindProperty("gravity").floatValue = -22f;
            playerSo.FindProperty("coyoteTime").floatValue = 0.12f;
            playerSo.ApplyModifiedProperties();

            return controller;
        }

        static void ConfigureCamera(PlayerController player)
        {
            UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
            if (mainCamera == null)
                mainCamera = UnityEngine.Object.FindAnyObjectByType<UnityEngine.Camera>();

            if (mainCamera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                mainCamera = cameraObject.AddComponent<UnityEngine.Camera>();
                cameraObject.tag = "MainCamera";
                cameraObject.AddComponent<AudioListener>();
            }

            // Avoid a second camera rendering over the gameplay view.
            foreach (UnityEngine.Camera other in UnityEngine.Object.FindObjectsByType<UnityEngine.Camera>())
            {
                if (other != mainCamera) other.gameObject.SetActive(false);
            }

            ThirdPersonCamera follow = mainCamera.GetComponent<ThirdPersonCamera>();
            if (follow == null) follow = mainCamera.gameObject.AddComponent<ThirdPersonCamera>();

            SerializedObject cameraSo = new SerializedObject(follow);
            cameraSo.FindProperty("target").objectReferenceValue = player.transform;
            cameraSo.FindProperty("offset").vector3Value = new Vector3(0f, 3.8f, -7.2f);
            cameraSo.FindProperty("lookAtHeight").floatValue = 1.5f;
            cameraSo.FindProperty("followSpeed").floatValue = 8f;
            cameraSo.FindProperty("rotationSpeed").floatValue = 8f;
            cameraSo.ApplyModifiedProperties();

            mainCamera.transform.localScale = Vector3.one;
            follow.SnapToTarget();

            SerializedObject playerSo = new SerializedObject(player);
            playerSo.FindProperty("cameraTransform").objectReferenceValue = mainCamera.transform;
            playerSo.ApplyModifiedProperties();
        }

        static RuntimeAnimatorController EnsurePlayerAnimatorController()
        {
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Animators");
            const string path = "Assets/Art/Animators/Player.controller";

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
                controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
                controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
                controller.AddParameter("IsSprinting", AnimatorControllerParameterType.Bool);
                controller.AddParameter("TriggerJump", AnimatorControllerParameterType.Trigger);
                controller.AddParameter("TriggerDoubleJump", AnimatorControllerParameterType.Trigger);
                controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                controller.AddParameter("Skill1", AnimatorControllerParameterType.Trigger);
                controller.AddParameter("Skill2", AnimatorControllerParameterType.Trigger);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
            }

            return controller;
        }

        // ---------------------------------------------------------------- canvas

        static Canvas CreateCanvas()
        {
            GameObject existing = GameObject.Find(CanvasName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

            GameObject canvasObject = new GameObject(
                CanvasName,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));

            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            return canvas;
        }

        static void EnsureEventSystem()
        {
            EventSystem eventSystem = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                GameObject eventObject = new GameObject("EventSystem", typeof(EventSystem));
                eventSystem = eventObject.GetComponent<EventSystem>();
            }

#if ENABLE_INPUT_SYSTEM
            BaseInputModule oldModule = eventSystem.GetComponent<StandaloneInputModule>();
            if (oldModule != null) UnityEngine.Object.DestroyImmediate(oldModule);

            if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
            {
                InputSystemUIInputModule module = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
                module.AssignDefaultActions();
            }
#else
            if (eventSystem.GetComponent<BaseInputModule>() == null)
                eventSystem.gameObject.AddComponent<StandaloneInputModule>();
#endif
        }

        static Transform BuildSafeArea(Transform parent)
        {
            RectTransform safe = Stretch("SafeArea", parent);
            safe.gameObject.AddComponent<FirstGame.UI.SafeArea>();
            return safe;
        }

        static void BuildTopLeft(Transform safeArea, Sprite rounded)
        {
            Button bag = MakeButton(
                "BagButton", safeArea, rounded,
                new Color(0.12f, 0.14f, 0.20f, 0.94f),
                new Vector2(0f, 1f), new Vector2(75f, -75f), new Vector2(110f, 110f));
            MakeLabel("Label", bag.transform, "BAG", 26, new Color(0.95f, 0.96f, 1f, 1f));
            MakeRing("Highlight", bag.transform, new Color(1f, 0.82f, 0.42f, 0.55f), 110f);
        }

        static void BuildTopCenter(Transform safeArea, Sprite full, Sprite half, Sprite empty)
        {
            RectTransform healthRoot = MakeRect(
                "Health", safeArea, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(440f, 80f));

            HorizontalLayoutGroup layout = healthRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Image[] hearts = new Image[5];
            for (int i = 0; i < hearts.Length; i++)
            {
                Image heart = MakeImage(
                    "Heart" + (i + 1), healthRoot, full, Color.white,
                    Vector2.zero, Vector2.zero, new Vector2(64f, 64f));
                LayoutElement element = heart.gameObject.AddComponent<LayoutElement>();
                element.preferredWidth = 64f;
                element.preferredHeight = 64f;
                hearts[i] = heart;
            }

            HealthHud health = healthRoot.gameObject.AddComponent<HealthHud>();
            SerializedObject so = new SerializedObject(health);
            SetObjectArray(so, "hearts", hearts);
            SetObject(so, "fullSprite", full);
            SetObject(so, "halfSprite", half);
            SetObject(so, "emptySprite", empty);
            so.ApplyModifiedProperties();

            LayoutRebuilder.ForceRebuildLayoutImmediate(healthRoot);
        }

        static void BuildTopRight(Transform safeArea, Sprite rounded, Sprite gear)
        {
            RectTransform topRight = MakeRect(
                "TopRight", safeArea, new Vector2(1f, 1f), new Vector2(-220f, -62f), new Vector2(420f, 90f));

            HorizontalLayoutGroup layout = topRight.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            RectTransform barRoot = MakeRect("MagicBar", topRight, Vector2.zero, Vector2.zero, new Vector2(280f, 28f));
            Image background = barRoot.gameObject.AddComponent<Image>();
            background.sprite = rounded;
            background.color = new Color(0.05f, 0.08f, 0.16f, 0.92f);
            background.raycastTarget = false;

            RectTransform fillRect = Stretch("Fill", barRoot);
            Image fill = fillRect.gameObject.AddComponent<Image>();
            fill.sprite = rounded;
            fill.color = new Color(0.20f, 0.62f, 1f, 1f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 1f;
            fill.raycastTarget = false;

            LayoutElement barElement = barRoot.gameObject.AddComponent<LayoutElement>();
            barElement.preferredWidth = 280f;
            barElement.preferredHeight = 28f;

            MagicBar magicBar = barRoot.gameObject.AddComponent<MagicBar>();
            SerializedObject magicSo = new SerializedObject(magicBar);
            SetObject(magicSo, "fill", fill);
            magicSo.ApplyModifiedProperties();

            Button settings = MakeButton(
                "SettingsButton", topRight, gear, new Color(0.85f, 0.90f, 1f, 1f),
                Vector2.zero, Vector2.zero, new Vector2(90f, 90f));
            LayoutElement settingsElement = settings.gameObject.AddComponent<LayoutElement>();
            settingsElement.preferredWidth = 90f;
            settingsElement.preferredHeight = 90f;

            LayoutRebuilder.ForceRebuildLayoutImmediate(topRight);
        }

        static VirtualJoystick BuildJoystick(Transform safeArea, Sprite circle)
        {
            Image baseImage = MakeImage(
                "Joystick", safeArea, circle, new Color(0.35f, 0.55f, 0.75f, 0.28f),
                Vector2.zero, new Vector2(178f, 178f), new Vector2(260f, 260f));
            baseImage.raycastTarget = true;

            Image handle = MakeImage(
                "Handle", baseImage.transform, circle, new Color(0.30f, 0.85f, 1f, 0.85f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110f, 110f));

            VirtualJoystick joystick = baseImage.gameObject.AddComponent<VirtualJoystick>();
            SerializedObject so = new SerializedObject(joystick);
            SetObject(so, "baseRect", baseImage.rectTransform);
            SetObject(so, "handleRect", handle.rectTransform);
            so.ApplyModifiedProperties();
            return joystick;
        }

        static SprintToggle BuildSprintToggle(Transform safeArea, Sprite rounded)
        {
            Button button = MakeButton(
                "SprintToggle", safeArea, rounded, new Color(0.16f, 0.18f, 0.24f, 0.85f),
                Vector2.zero, new Vector2(178f, 332f), new Vector2(110f, 110f));
            MakeLabel("Label", button.transform, "RUN", 24, new Color(0.92f, 0.94f, 1f, 1f));

            SprintToggle toggle = button.gameObject.AddComponent<SprintToggle>();
            SerializedObject so = new SerializedObject(toggle);
            SetObject(so, "background", button.image);
            so.ApplyModifiedProperties();
            return toggle;
        }

        static void BuildBottomRight(Transform safeArea, Sprite circle, Sprite ring)
        {
            // Primary attack.
            Button attack = MakeButton(
                "AttackButton", safeArea, circle, new Color(0.95f, 0.35f, 0.32f, 0.94f),
                new Vector2(1f, 0f), new Vector2(-135f, 135f), new Vector2(210f, 210f));
            MakeRing("Ring", attack.transform, new Color(1f, 0.80f, 0.40f, 0.70f), 210f);
            MakeLabel("Label", attack.transform, "ATK", 30, Color.white);

            // Jump + two-dot indicator.
            Button jump = MakeButton(
                "JumpButton", safeArea, circle, new Color(0.30f, 0.75f, 1f, 0.94f),
                new Vector2(1f, 0f), new Vector2(-135f, 375f), new Vector2(135f, 135f));
            MakeRing("Ring", jump.transform, new Color(0.80f, 0.95f, 1f, 0.70f), 135f);
            MakeLabel("Label", jump.transform, "JUMP", 22, Color.white);

            RectTransform indicator = MakeRect(
                "Jumps", jump.transform, new Vector2(0.5f, 0f), new Vector2(0f, 11f), new Vector2(74f, 26f));
            Image indicatorRing = MakeImage(
                "Ring", indicator, ring, new Color(0.35f, 0.85f, 1f, 1f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(74f, 28f));
            Image[] dots = new Image[2];
            for (int i = 0; i < dots.Length; i++)
            {
                dots[i] = MakeImage(
                    "Dot" + (i + 1), indicator, circle, new Color(0.35f, 0.85f, 1f, 1f),
                    new Vector2(0.28f + i * 0.44f, 0.5f), Vector2.zero, new Vector2(20f, 20f));
            }

            JumpIndicator jumpIndicator = indicator.gameObject.AddComponent<JumpIndicator>();
            SerializedObject jumpSo = new SerializedObject(jumpIndicator);
            SetObjectArray(jumpSo, "dots", dots);
            SetObject(jumpSo, "ring", indicatorRing);
            jumpSo.ApplyModifiedProperties();

            // Skills: left and upper-left of the attack button.
            SetupSkill(safeArea, "Skill1Button", circle, "S1", 20f,
                new Vector2(1f, 0f), new Vector2(-380f, 190f), new Color(0.55f, 0.45f, 0.95f, 0.94f));
            SetupSkill(safeArea, "Skill2Button", circle, "S2", 35f,
                new Vector2(1f, 0f), new Vector2(-340f, 350f), new Color(0.95f, 0.72f, 0.30f, 0.94f));
        }

        static void SetupSkill(
            Transform parent, string name, Sprite circle, string label, float cost,
            Vector2 anchor, Vector2 position, Color color)
        {
            Button button = MakeButton(name, parent, circle, color, anchor, position, new Vector2(130f, 130f));
            MakeRing("Ring", button.transform, new Color(0.85f, 0.92f, 1f, 0.65f), 130f);

            Image icon = MakeImage(
                "Icon", button.transform, circle, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(94f, 94f));

            Image cooldown = MakeImage(
                "Cooldown", button.transform, circle, new Color(0f, 0f, 0f, 0.72f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130f, 130f));
            cooldown.type = Image.Type.Filled;
            cooldown.fillMethod = Image.FillMethod.Radial360;
            cooldown.fillOrigin = (int)Image.Origin360.Top;
            cooldown.fillClockwise = false;
            cooldown.fillAmount = 0f;
            cooldown.enabled = false;
            cooldown.transform.SetAsLastSibling();

            MakeLabel("Label", button.transform, label, 24, Color.white);

            SkillSlot slot = button.gameObject.AddComponent<SkillSlot>();
            SerializedObject so = new SerializedObject(slot);
            SetObject(so, "icon", icon);
            SetObject(so, "cooldownOverlay", cooldown);
            SetObject(so, "border", button.image);
            SetFloat(so, "cost", cost);
            so.ApplyModifiedProperties();
        }

        static HUDController WireHud(Canvas canvas, VirtualJoystick joystick, SprintToggle sprint)
        {
            Button Find(string path) => canvas.transform.Find(path)?.GetComponent<Button>();

            Button bag = Find("SafeArea/BagButton");
            Button settings = Find("SafeArea/TopRight/SettingsButton");
            Button attack = Find("SafeArea/AttackButton");
            Button jump = Find("SafeArea/JumpButton");
            Button skill1 = Find("SafeArea/Skill1Button");
            Button skill2 = Find("SafeArea/Skill2Button");

            HealthHud health = canvas.transform.Find("SafeArea/Health")?.GetComponent<HealthHud>();
            MagicBar magicBar = canvas.transform.Find("SafeArea/TopRight/MagicBar")?.GetComponent<MagicBar>();
            JumpIndicator jumpIndicator = canvas.transform.Find("SafeArea/JumpButton/Jumps")?.GetComponent<JumpIndicator>();
            SkillSlot skillOne = skill1 != null ? skill1.GetComponent<SkillSlot>() : null;
            SkillSlot skillTwo = skill2 != null ? skill2.GetComponent<SkillSlot>() : null;

            HUDController hud = canvas.gameObject.GetComponent<HUDController>();
            if (hud == null) hud = canvas.gameObject.AddComponent<HUDController>();

            SerializedObject so = new SerializedObject(hud);
            SetObject(so, "joystick", joystick);
            SetObject(so, "sprintToggle", sprint);
            SetObject(so, "bagButton", bag);
            SetObject(so, "settingsButton", settings);
            SetObject(so, "attackButton", attack);
            SetObject(so, "jumpButton", jump);
            SetObject(so, "skill1Button", skill1);
            SetObject(so, "skill2Button", skill2);
            SetObject(so, "health", health);
            SetObject(so, "magicBar", magicBar);
            SetObject(so, "jumpIndicator", jumpIndicator);
            SetObject(so, "skill1", skillOne);
            SetObject(so, "skill2", skillTwo);
            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(hud);
            return hud;
        }

        static void WireGameplay(HUDController hud, PlayerController player)
        {
            SerializedObject playerSo = new SerializedObject(player);
            playerSo.FindProperty("hud").objectReferenceValue = hud;
            playerSo.ApplyModifiedProperties();

            UnityEventTools.AddPersistentListener(hud.OnJumpPressed, new UnityAction(player.OnJumpPressed));
            UnityEventTools.AddPersistentListener(hud.OnAttackPressed, new UnityAction(player.OnAttackPressed));
            UnityEventTools.AddPersistentListener(hud.OnSkill1Pressed, new UnityAction(player.OnSkill1Pressed));
            UnityEventTools.AddPersistentListener(hud.OnSkill2Pressed, new UnityAction(player.OnSkill2Pressed));
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(player);
        }

        // ---------------------------------------------------------------- UI factories

        static RectTransform MakeRect(
            string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)gameObject.transform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static RectTransform Stretch(string name, Transform parent)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)gameObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        static Image MakeImage(
            string name, Transform parent, Sprite sprite, Color color,
            Vector2 anchor, Vector2 position, Vector2 size)
        {
            RectTransform rect = MakeRect(name, parent, anchor, position, size);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static Button MakeButton(
            string name, Transform parent, Sprite sprite, Color color,
            Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image image = MakeImage(name, parent, sprite, color, anchor, position, size);
            image.raycastTarget = true;
            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            return button;
        }

        static void MakeRing(string name, Transform parent, Color color, float size)
        {
            Image image = MakeImage(
                name, parent, AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + "/PlaceholderRing.png"),
                color, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            image.transform.SetAsFirstSibling();
        }

        static Text MakeLabel(string name, Transform parent, string content, int fontSize, Color color)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = (RectTransform)gameObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Text text = gameObject.GetComponent<Text>();
            text.font = GetBuiltinFont();
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        static Font GetBuiltinFont()
        {
            Font font = null;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (Exception) { font = null; }

            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                catch (Exception) { font = null; }
            }

            return font;
        }

        // ---------------------------------------------------------------- serialised wiring helpers

        static void SetObject(SerializedObject so, string name, UnityEngine.Object value)
        {
            SerializedProperty property = Find(so, name);
            property.objectReferenceValue = value;
        }

        static void SetFloat(SerializedObject so, string name, float value)
        {
            Find(so, name).floatValue = value;
        }

        static void SetObjectArray(SerializedObject so, string name, UnityEngine.Object[] values)
        {
            SerializedProperty property = Find(so, name);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        static SerializedProperty Find(SerializedObject so, string name)
        {
            SerializedProperty property = so.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException("Missing serialized field '" + name + "' on " + so.targetObject);
            return property;
        }

        // ---------------------------------------------------------------- placeholder art

        static Sprite EnsureSprite(string name, Func<float, float, Color> painter, int size)
        {
            EnsureFolder("Assets/Art");
            EnsureFolder(ArtFolder);

            string path = ArtFolder + "/" + name + ".png";
            if (!File.Exists(path))
            {
                Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                Color[] pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = ((x + 0.5f) / size) * 2f - 1f;
                        float v = ((y + 0.5f) / size) * 2f - 1f;
                        pixels[y * size + x] = painter(u, v);
                    }
                }

                texture.SetPixels(pixels);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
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
                if (dirty) importer.SaveAndReimport();
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new InvalidOperationException("Could not import sprite " + path);
            return sprite;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Color Circle(float u, float v)
        {
            float distance = Mathf.Sqrt(u * u + v * v);
            return new Color(1f, 1f, 1f, Mathf.Clamp01((0.97f - distance) * 18f));
        }

        static Color Rounded(float u, float v)
        {
            const float half = 0.86f;
            const float radius = 0.30f;
            Vector2 q = new Vector2(Mathf.Abs(u), Mathf.Abs(v)) - Vector2.one * (half - radius);
            Vector2 outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
            float distance = outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
            return new Color(1f, 1f, 1f, Mathf.Clamp01((0.03f - distance) * 22f));
        }

        static Color Ring(float u, float v)
        {
            float distance = Mathf.Sqrt(u * u + v * v);
            float outer = Mathf.Clamp01((0.97f - distance) * 20f);
            float inner = Mathf.Clamp01((distance - 0.62f) * 20f);
            return new Color(1f, 1f, 1f, Mathf.Min(outer, inner));
        }

        static Color Gear(float u, float v)
        {
            float angle = Mathf.Atan2(v, u);
            float distance = Mathf.Sqrt(u * u + v * v);
            float tooth = 0.5f + 0.5f * Mathf.Cos(angle * 8f);
            float outer = 0.62f + 0.30f * tooth * tooth * tooth;
            float body = Mathf.Clamp01((outer - distance) * 22f);
            float hole = Mathf.Clamp01((distance - 0.26f) * 22f);
            return new Color(1f, 1f, 1f, Mathf.Min(body, hole));
        }

        static bool InsideHeart(float u, float v)
        {
            float x = u * 1.35f;
            float y = v * 1.35f;
            float term = x * x + y * y - 1f;
            return term * term * term - x * x * y * y * y <= 0f;
        }

        static Color HeartFull(float u, float v)
        {
            return InsideHeart(u, v) ? Color.white : Color.clear;
        }

        static Color HeartHalf(float u, float v)
        {
            if (!InsideHeart(u, v)) return Color.clear;
            return u <= 0f ? Color.white : new Color(0.30f, 0.30f, 0.30f, 1f);
        }

        static Color HeartEmpty(float u, float v)
        {
            return InsideHeart(u, v) ? new Color(0.45f, 0.45f, 0.45f, 1f) : Color.clear;
        }
    }
}
