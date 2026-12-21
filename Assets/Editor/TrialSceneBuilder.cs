using System;
using System.Collections.Generic;
using System.IO;
using ThirdPersonCameraComponent = FirstGame.Camera.ThirdPersonCamera;
using FirstGame.Player;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using FirstGame.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace FirstGame.Editor
{
    /// <summary>
    /// One-click setup for the extracted trial assets:
    /// Castle room + Kairi + Royal Broadsword + player/camera/HUD sanity checks.
    /// </summary>
    public static class TrialSceneBuilder
    {
        const string RoomPath = "Assets/GameCube - The Legend of Zelda_ Twilight Princess - Locations - Hyrule Castle/Inside/R01.dae";
        const string KairiPath = "Assets/3DS - Kingdom Hearts 3D_ Dream Drop Distance - Non-Playable Characters - High Poly - Kairi (Kingdom Hearts 2)/Kairi (Kingdom Hearts 2)/449-h_di020.fbx";
        const string LaslowPath = "Assets/3DS - Fire Emblem_ Fates - Characters - Laslow (2)/Laslow/Laslow (Hero).dae";
        const string SwordPath = "Assets/Wii U - The Legend of Zelda_ Breath of the Wild - Weapons - Royal Broadsword/Royal Broadsword/Weapon_Sword_024.dae";

        [MenuItem("Tools/Setup Laslow With Sword")]
        public static void SetupLaslowWithSword()
        {
            SetupLaslowWithSwordInternal();
        }

        [MenuItem("Tools/Setup Trial Scene")]
        public static void SetupTrialScene()
        {
            // Backward-compatible alias; now uses Laslow.
            SetupLaslowWithSwordInternal();
        }

        static void SetupLaslowWithSwordInternal()
        {
            try
            {
                GameObject room = PlaceCastleRoom();
                NormalizeRoomScale(room);
                int disabledCeilingColliders = DisableCeilingColliders(room);
                UpgradeMaterials(room, "Trial_CastleRoom", forceDoubleSided: true);

                PlayerController player = EnsurePlayer(room);
                GameObject laslow = PlaceLaslowOnPlayer(player);
                UpgradeMaterials(laslow, "Laslow", forceDoubleSided: true, forceOpaque: true);
                AssignLaslowTextures(laslow);
                ForceVisibleRenderers(laslow);

                GameObject sword = PlaceSword(laslow, 1.75f);
                UpgradeMaterials(sword, "Royal Broadsword", forceDoubleSided: false, forceOpaque: true);
                ForceVisibleRenderers(sword);
                ReattachSwordTrail(sword);

                EnsureSwordCombat(player, sword);
                EnsureProceduralAnimator(player, laslow);
                CleanupStrayWhiteTriangle(player);
                EnsureLighting();
                ConfigureCamera(player.transform);
                DisableExtraCameras();
                EnsureEventSystem();
                EnsureHudButtonLogs();
                SetAndroidBuildScene();

                PrintSceneReport(room, player.gameObject, laslow, sword);
                LogLaslowSwordRatio(laslow, sword, player);
                Debug.Log("[TrialSceneBuilder] Disabled ceiling/roof colliders: " + disabledCeilingColliders);

                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveOpenScenes();

                Debug.Log("[TrialSceneBuilder] Laslow + Royal Broadsword setup complete. Ready for Play Mode / Android APK build.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Setup Laslow With Sword failed", ex.Message, "OK");
            }
        }

        [MenuItem("Tools/Move Player Here (From Scene View)")]
        public static void MovePlayerHereFromSceneView()
        {
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[TrialSceneBuilder] No PlayerController found in scene.");
                return;
            }

            SceneView view = SceneView.lastActiveSceneView;
            if (view == null || view.camera == null)
            {
                Debug.LogWarning("[TrialSceneBuilder] No active Scene View found.");
                return;
            }

            UnityEngine.Camera sceneCam = view.camera;
            Ray ray = new Ray(sceneCam.transform.position, sceneCam.transform.forward);
            Vector3 targetPos;
            if (Physics.Raycast(ray, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetPos = hit.point + Vector3.up * 0.1f;
            }
            else
            {
                // Fallback: a point in front of the scene camera.
                targetPos = sceneCam.transform.position + sceneCam.transform.forward * 5f;
            }

            Undo.RecordObject(player.transform, "Move Player Here");
            CharacterController cc = player.GetComponent<CharacterController>();
            float bottomToPivot = cc != null ? (cc.height * 0.5f - cc.center.y) : 0.9f;
            player.transform.position = targetPos + Vector3.up * bottomToPivot;
            Physics.SyncTransforms();
            EditorUtility.SetDirty(player.transform);
            Debug.Log("[TrialSceneBuilder] Player snapped to Scene View target: " + player.transform.position + " (hit=" + (hit.collider != null ? hit.collider.name : "none") + ")");
        }

        // ------------------------------------------------------------ castle room

        static GameObject PlaceCastleRoom()
        {
            GameObject existing = GameObject.Find("Trial_CastleRoom");
            if (existing != null) Undo.DestroyObjectImmediate(existing);

            GameObject source = LoadAsset<GameObject>(RoomPath);
            GameObject room = (GameObject)PrefabUtility.InstantiatePrefab(source);
            Undo.RegisterCreatedObjectUndo(room, "Create Trial_CastleRoom");
            room.name = "Trial_CastleRoom";
            room.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            room.transform.localScale = Vector3.one;

            int colliderCount = 0;
            foreach (MeshRenderer mr in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter filter = mr.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                MeshCollider collider = mr.GetComponent<MeshCollider>();
                if (collider == null) collider = mr.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
                colliderCount++;
            }

            Bounds b = GetWorldBounds(room, 20000f);
            Debug.Log("[TrialSceneBuilder] Castle room ready: " + room.name + " pos=" + room.transform.position +
                      " boundsCenter=" + b.center + " boundsSize=" + b.size + " colliders=" + colliderCount);
            return room;
        }

        static void NormalizeRoomScale(GameObject room)
        {
            if (room == null) return;
            Bounds b = GetWorldBounds(room, 20000f);
            float h = b.size.y;
            if (h <= 0.001f)
            {
                Debug.LogWarning("[TrialSceneBuilder] Could not measure room height; leaving scale as-is.");
                return;
            }

            // If imported room is absurdly huge/tiny, normalize so height is ~18 units.
            if (h > 40f || h < 3f)
            {
                float target = 18f;
                float factor = target / h;
                room.transform.localScale = room.transform.localScale * factor;
                Physics.SyncTransforms();
                Bounds after = GetWorldBounds(room, 20000f);
                Debug.Log("[TrialSceneBuilder] Normalized room scale. beforeHeight=" + h.ToString("F2") +
                          " factor=" + factor.ToString("F4") + " afterBoundsCenter=" + after.center + " afterBoundsSize=" + after.size);
            }
            else
            {
                Debug.Log("[TrialSceneBuilder] Room scale OK. height=" + h.ToString("F2") + " boundsSize=" + b.size);
            }
        }

        static int DisableCeilingColliders(GameObject room)
        {
            if (room == null) return 0;
            Bounds b = GetWorldBounds(room, 20000f);
            int disabled = 0;
            foreach (MeshCollider mc in room.GetComponentsInChildren<MeshCollider>(true))
            {
                string n = mc.name.ToLowerInvariant();
                bool nameLooksLikeCeiling = n.Contains("roof") || n.Contains("ceiling") || n.Contains("top");
                // Disable only obvious ceiling/roof pieces (name-based), to avoid removing floor/walls.
                if (nameLooksLikeCeiling)
                {
                    mc.enabled = false;
                    disabled++;
                }
            }
            return disabled;
        }

        // ------------------------------------------------------------ player + kairi

        static PlayerController EnsurePlayer(GameObject room)
        {
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "Player";
                fallback.tag = "Player";
                player = fallback.AddComponent<PlayerController>();
            }

            GameObject playerObject = player.gameObject;
            playerObject.name = "Player";
            playerObject.tag = "Player";

            // Disable original capsule visual, keep controller/scripts.
            MeshRenderer capsuleRenderer = playerObject.GetComponent<MeshRenderer>();
            if (capsuleRenderer != null) capsuleRenderer.enabled = false;

            CharacterController cc = playerObject.GetComponent<CharacterController>();
            if (cc == null) cc = playerObject.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.radius = 0.35f;

            PositionPlayerAboveFloor(playerObject, room);
            return player;
        }

        static void PositionPlayerAboveFloor(GameObject player, GameObject room)
        {
            Bounds bounds = GetWorldBounds(room, 20000f);
            bool hasBounds = room != null && bounds.size.sqrMagnitude > 0.001f;

            CharacterController cc = player.GetComponent<CharacterController>();
            float ccHeight = cc != null ? cc.height : 1.8f;
            float halfHeight = ccHeight * 0.5f;

            Vector3 spawn = new Vector3(0f, halfHeight, 0f);
            bool placedInsideCastle = false;
            Vector3 floorPoint = spawn;

            if (hasBounds)
            {
                // Raycast strictly from inside the room bounds (center Y), downward.
                float originY = bounds.center.y;
                float range = bounds.size.y + 20f;
                float[] xs = { 0f, 0.5f, -0.5f, 1f, -1f, 2f, -2f, 3f, -3f, 4f, -4f };
                float[] zs = { 0f, 0.5f, -0.5f, 1f, -1f, 2f, -2f, 3f, -3f, 4f, -4f };
                for (int xi = 0; xi < xs.Length && !placedInsideCastle; xi++)
                {
                    for (int zi = 0; zi < zs.Length && !placedInsideCastle; zi++)
                    {
                        Vector3 origin = new Vector3(bounds.center.x + xs[xi], originY, bounds.center.z + zs[zi]);
                        if (origin.x < bounds.min.x + 0.2f || origin.x > bounds.max.x - 0.2f) continue;
                        if (origin.z < bounds.min.z + 0.2f || origin.z > bounds.max.z - 0.2f) continue;

                        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, range, ~0, QueryTriggerInteraction.Ignore);
                        if (hits == null || hits.Length == 0) continue;
                        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                        // Prefer the highest walkable hit below/around interior center (floor, not bottom void).
                        RaycastHit? chosen = null;
                        for (int h = 0; h < hits.Length; h++)
                        {
                            RaycastHit hit = hits[h];
                            if (room != null && hit.collider != null && !hit.collider.transform.IsChildOf(room.transform)) continue;
                            if (hit.point.y < bounds.min.y - 0.5f || hit.point.y > originY + 0.5f) continue;
                            if (hit.normal.y < 0.35f) continue;
                            chosen = hit;
                            break;
                        }

                        if (chosen.HasValue)
                        {
                            floorPoint = chosen.Value.point;
                            // CC bottom is at local y=0 (center 0.9, height 1.8), so this places feet 0.1m above floor.
                            spawn = floorPoint + Vector3.up * 0.1f;
                            placedInsideCastle = true;
                        }
                    }
                }
            }

            if (!placedInsideCastle)
            {
                // Interior raycast failed: place at room center on estimated floor, still inside castle.
                if (hasBounds)
                {
                    floorPoint = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    spawn = floorPoint + Vector3.up * 0.1f;
                    Debug.LogWarning("[TrialSceneBuilder] No interior floor raycast hit; using castle center/min-Y fallback inside room.");
                }
                else
                {
                    EnsureGroundPlane();
                    floorPoint = Vector3.zero;
                    spawn = new Vector3(0f, 0.1f, 0f);
                    Debug.LogWarning("[TrialSceneBuilder] Room bounds unavailable; using ground fallback.");
                }
            }

            CreateSpawnMarker(floorPoint);

            player.transform.position = spawn;
            Physics.SyncTransforms();
            Debug.Log("[TrialSceneBuilder] Player positioned at " + spawn +
                      " (placedInsideCastle=" + placedInsideCastle +
                      ", floorPoint=" + floorPoint +
                      ", roomBoundsCenter=" + (hasBounds ? bounds.center.ToString() : "n/a") +
                      ", roomBoundsSize=" + (hasBounds ? bounds.size.ToString() : "n/a") + ")");
        }

        static void CreateSpawnMarker(Vector3 floorPoint)
        {
            // Keep floor clean during gameplay: remove old debug spawn marker if present.
            GameObject marker = GameObject.Find("SpawnMarker");
            if (marker != null)
            {
                Undo.DestroyObjectImmediate(marker);
                Debug.Log("[TrialSceneBuilder] Removed SpawnMarker (cyan debug sphere) for clean gameplay.");
            }
        }


        // ------------------------------------------------------------ character

        static GameObject PlaceLaslowOnPlayer(PlayerController player)
        {
            if (player == null) throw new Exception("PlayerController missing.");

            // Remove previous CharacterVisual (Kairi or old Laslow) but keep Player root/components intact.
            for (int i = player.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = player.transform.GetChild(i);
                if (child.name == "CharacterVisual")
                    Undo.DestroyObjectImmediate(child.gameObject);
            }

            // Disable original capsule mesh renderer (keep collider/controller setup intact).
            MeshRenderer capsuleMr = player.GetComponent<MeshRenderer>();
            if (capsuleMr != null)
            {
                Undo.RecordObject(capsuleMr, "Disable Player Capsule MeshRenderer");
                capsuleMr.enabled = false;
            }

            GameObject source = LoadAsset<GameObject>(LaslowPath);
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(source);
            Undo.RegisterCreatedObjectUndo(visual, "Create Laslow Visual");
            visual.name = "CharacterVisual";
            visual.transform.SetParent(player.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            // 1) Orient upright first (Z-up DAE fix), then 2) scale to 1.75m, 3) align feet.
            OrientCharacterUpright(visual, player.transform);

            ScaleVisualToHeight(visual, 1.75f);
            AlignVisualFeetToController(player, visual);
            Physics.SyncTransforms();

            Bounds b = GetWorldBounds(visual, 500f, true);
            Debug.Log("[TrialSceneBuilder] Laslow CharacterVisual placed. active=" + visual.activeInHierarchy +
                      " localEuler=" + visual.transform.localEulerAngles +
                      " localPos=" + visual.transform.localPosition +
                      " localScale=" + visual.transform.localScale +
                      " worldBoundsMin=" + b.min +
                      " worldBoundsMax=" + b.max +
                      " worldBoundsSize=" + b.size);

            return visual;
        }

        static void OrientCharacterUpright(GameObject visual, Transform playerRoot)
        {
            if (visual == null) return;

            // Common DAE/Z-up fix candidates. We choose the one that stands tallest (Y) and not absurdly wide.
            Quaternion[] candidates = new Quaternion[]
            {
                Quaternion.Euler(-90f, 0f, 0f),
                Quaternion.Euler(90f, 0f, 0f),
                Quaternion.Euler(-90f, 180f, 0f),
                Quaternion.Euler(90f, 180f, 0f),
                Quaternion.Euler(0f, 0f, 0f),
            };

            Quaternion best = visual.transform.localRotation;
            float bestScore = float.NegativeInfinity;
            Bounds bestBounds = new Bounds();

            foreach (Quaternion q in candidates)
            {
                visual.transform.localRotation = q;
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localScale = Vector3.one;
                Physics.SyncTransforms();
                Bounds b = GetWorldBounds(visual, 500f, true);
                if (b.size.y <= 0.0001f) continue;

                // Prefer upright (tall) and reasonably narrow depth/width ratio.
                float maxXZ = Mathf.Max(b.size.x, b.size.z);
                float score = b.size.y * 100f - maxXZ * 10f;
                // Strongly prefer expected standing orientations where height dominates.
                if (b.size.y > maxXZ) score += 200f;
                // Penalize lying-flat poses.
                if (b.size.y < 0.5f) score -= 1000f;
                // Prefer facing +Z of player (front should point toward camera-facing direction in local space).
                // We approximate by checking that bounds center is not wildly behind and height is plausible.
                if (score > bestScore)
                {
                    bestScore = score;
                    best = q;
                    bestBounds = b;
                }
            }

            visual.transform.localRotation = best;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localScale = Vector3.one;
            Physics.SyncTransforms();

            // Ensure character faces player's local +Z (toward camera/player forward in this setup).
            // If the model ended up facing backward, flip 180 around Y.
            Bounds upright = GetWorldBounds(visual, 500f, true);
            // Heuristic: for this scene the camera looks down -Z toward player; player forward should face camera.
            // We'll align by making the visual's forward point toward player's forward (local +Z) by comparing dot.
            float dot = Vector3.Dot(visual.transform.forward, playerRoot.forward);
            if (dot < 0f)
            {
                visual.transform.localRotation = visual.transform.localRotation * Quaternion.Euler(0f, 180f, 0f);
                Physics.SyncTransforms();
                Debug.Log("[TrialSceneBuilder] Flipped Laslow yaw 180? so character faces forward (dot was " + dot.ToString("F2") + ").");
            }

            Bounds finalB = GetWorldBounds(visual, 500f, true);
            Debug.Log("[TrialSceneBuilder] Upright orientation chosen: localEuler=" + visual.transform.localEulerAngles +
                      " worldBoundsSize=" + finalB.size + " score=" + bestScore.ToString("F2"));
        }

        static void ScaleVisualToHeight(GameObject visual, float targetHeight)
        {
            visual.transform.localScale = Vector3.one;
            Physics.SyncTransforms();
            Bounds b = GetWorldBounds(visual, 500f, true);
            float h = b.size.y;
            if (h <= 0.0001f)
            {
                Debug.LogWarning("[TrialSceneBuilder] Could not measure visual height; leaving scale at 1.");
                return;
            }
            float s = targetHeight / h;
            visual.transform.localScale = Vector3.one * s;
            Physics.SyncTransforms();
        }

        static void AlignVisualFeetToController(PlayerController player, GameObject visual)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            float bottomLocalY = cc != null ? (cc.center.y - cc.height * 0.5f) : 0f; // 0 for height 1.8 center 0.9
            Bounds b = GetWorldBounds(visual, 500f, true);
            if (b.size.y <= 0.0001f)
            {
                visual.transform.localPosition = new Vector3(0f, bottomLocalY, 0f);
                Debug.LogWarning("[TrialSceneBuilder] Could not measure visual bounds for foot alignment; set local y=" + bottomLocalY);
                return;
            }

            float feetWorldY = b.min.y;
            float desiredFeetWorldY = player.transform.position.y + bottomLocalY;
            float delta = desiredFeetWorldY - feetWorldY;
            visual.transform.localPosition += new Vector3(0f, delta, 0f);
            Physics.SyncTransforms();

            Bounds after = GetWorldBounds(visual, 500f, true);
            Debug.Log("[TrialSceneBuilder] Foot alignment: desiredFeetY=" + desiredFeetWorldY.ToString("F3") +
                      " actualFeetY=" + after.min.y.ToString("F3") + " visualLocalPos=" + visual.transform.localPosition);
        }

        static void ForceVisibleRenderers(GameObject root)
        {
            if (root == null) return;
            int n = 0;
            int skinned = 0;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                r.gameObject.layer = 0; // Default (not culled by camera)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                    skinned++;
                }
                n++;
            }
            Debug.Log("[TrialSceneBuilder] Enabled " + n + " renderer(s) on " + root.name + " (skinned=" + skinned + ", activeInHierarchy=" + root.activeInHierarchy + ").");
        }

        static Bounds GetWorldBounds(GameObject root, float maxDimension = 10000f, bool excludeWeapon = false)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = new Bounds(root.transform.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (excludeWeapon)
                {
                    string rn = r.name.ToLowerInvariant();
                    string pn = r.transform.parent != null ? r.transform.parent.name.ToLowerInvariant() : "";
                    if (rn.Contains("sword") || rn.Contains("weapon") || rn.Contains("broadsword") || pn.Contains("sword") || pn.Contains("weapon"))
                        continue;
                    if (r.transform.IsChildOf(root.transform))
                    {
                        // also exclude by transform name in hierarchy
                        Transform t = r.transform;
                        bool isWeapon = false;
                        while (t != null && t != root.transform)
                        {
                            string tn = t.name.ToLowerInvariant();
                            if (tn.Contains("royalbroadsword") || tn.Contains("weaponpivot") || tn.Contains("swordtip"))
                            { isWeapon = true; break; }
                            t = t.parent;
                        }
                        if (isWeapon) continue;
                    }
                }
                if (r.bounds.size.magnitude > maxDimension) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!has)
            {
                // Fallback to local mesh bounds.
                MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < mfs.Length; i++)
                {
                    MeshFilter mf = mfs[i];
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (excludeWeapon)
                    {
                        string n = mf.name.ToLowerInvariant();
                        if (n.Contains("sword") || n.Contains("weapon") || n.Contains("broadsword")) continue;
                    }
                    Bounds lb = mf.sharedMesh.bounds;
                    Vector3 worldCenter = mf.transform.TransformPoint(lb.center);
                    Vector3 worldSize = Vector3.Scale(lb.size, mf.transform.lossyScale);
                    Bounds wb = new Bounds(worldCenter, new Vector3(Mathf.Abs(worldSize.x), Mathf.Abs(worldSize.y), Mathf.Abs(worldSize.z)));
                    if (!has) { b = wb; has = true; } else b.Encapsulate(wb);
                }
            }
            return b;
        }

        // ------------------------------------------------------------ sword

        static GameObject PlaceSword(GameObject kairiVisual, float characterHeight = 1.75f)
        {
            if (kairiVisual == null) return null;

            // Remove any previous sword/pivot placement anywhere under the visual
            // (older runs used CharacterVisual/WeaponPivot or a right-arm fallback).
            foreach (Transform oldT in kairiVisual.GetComponentsInChildren<Transform>(true))
            {
                if (oldT == null || oldT == kairiVisual.transform) continue;
                if (oldT.name == "RoyalBroadsword" || oldT.name == "WeaponPivot")
                    Undo.DestroyObjectImmediate(oldT.gameObject);
            }

            Transform hand = FindRightHand(kairiVisual.transform);
            Transform parent = hand;
            string parentLabel;

            if (parent == null)
            {
                Transform fallbackArm = FindRightArmFallback(kairiVisual.transform);
                if (fallbackArm != null)
                {
                    parent = fallbackArm;
                    parentLabel = fallbackArm.name + " (fallback arm bone)";
                    Debug.LogWarning("[TrialSceneBuilder] Using right arm fallback bone for sword: " + GetTransformPath(fallbackArm));
                }
                else
                {
                    GameObject pivotObj = new GameObject("WeaponPivot");
                    if (pivotObj.transform.parent != kairiVisual.transform)
                        pivotObj.transform.SetParent(kairiVisual.transform, false);
                    pivotObj.transform.localPosition = new Vector3(0.28f, 1.05f, 0.22f);
                    pivotObj.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                    pivotObj.transform.localScale = Vector3.one;
                    parent = pivotObj.transform;
                    parentLabel = "CharacterVisual/WeaponPivot (fallback)";
                }
            }
            else
            {
                Transform existingPivot = hand.Find("WeaponPivot");
                GameObject pivotObj = existingPivot != null ? existingPivot.gameObject : new GameObject("WeaponPivot");
                if (pivotObj.transform.parent != hand)
                    pivotObj.transform.SetParent(hand, false);
                pivotObj.transform.localPosition = Vector3.zero;
                pivotObj.transform.localRotation = Quaternion.identity;
                pivotObj.transform.localScale = Vector3.one;
                parent = pivotObj.transform;
                parentLabel = hand.name + "/WeaponPivot";
            }

            Transform old = parent.Find("RoyalBroadsword");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            GameObject source = LoadAsset<GameObject>(SwordPath);
            GameObject sword = (GameObject)PrefabUtility.InstantiatePrefab(source);
            Undo.RegisterCreatedObjectUndo(sword, "Create Royal Broadsword");
            sword.name = "RoyalBroadsword";
            sword.transform.SetParent(parent, false);
            sword.transform.localPosition = Vector3.zero;
            sword.transform.localRotation = Quaternion.identity;
            sword.transform.localScale = Vector3.one;
            ForceVisibleRenderers(sword);

            // Scale to exact 3:5 (1.05m for 1.75m) using the longest world dimension of the sword.
            float targetSwordLength = Mathf.Max(0.01f, characterHeight * (3f / 5f));
            Physics.SyncTransforms();
            Physics.SyncTransforms();
            float baseLongest = SwordWorldLength(sword);
            if (baseLongest > 0.0001f)
            {
                float scaleFactor = targetSwordLength / baseLongest;
                sword.transform.localScale = sword.transform.localScale * scaleFactor;
                Physics.SyncTransforms();
            }

            // Ready stance rotation: blade outward/forward-up.
            sword.transform.localRotation = Quaternion.Euler(-75f, 15f, 90f);
            Physics.SyncTransforms();

            float longestAfter = SwordWorldLength(sword);
            if (longestAfter > 0.0001f)
            {
                float correction = targetSwordLength / longestAfter;
                if (Mathf.Abs(correction - 1f) > 0.02f)
                {
                    sword.transform.localScale = sword.transform.localScale * correction;
                    Physics.SyncTransforms();
                }
            }

            // Place the hilt bottom at the hand/pivot origin so the grip sits in the palm.
            AlignSwordHiltToParentOrigin(sword, parent);

            // Tip marker for the ATK TrailRenderer near the blade tip.
            Transform tip = sword.transform.Find("SwordTip");
            if (tip == null)
            {
                GameObject tipObj = new GameObject("SwordTip");
                tip = tipObj.transform;
                tip.SetParent(sword.transform, false);
            }
            float localMaxY = FindLocalMaxYInSwordSpace(sword);
            tip.localPosition = new Vector3(0f, localMaxY * 0.95f, 0f);
            tip.localRotation = Quaternion.identity;

            bool hasSb;
            Bounds sb = SwordLocalBounds(sword, out hasSb);
            Debug.Log("[TrialSceneBuilder] Royal Broadsword attached to " + parentLabel +
                      " worldPos=" + sword.transform.position +
                      " localPos=" + sword.transform.localPosition +
                      " localScale=" + sword.transform.localScale +
                      " swordLocalBounds=" + (hasSb ? sb.min.ToString() + " .. " + sb.max.ToString() : "none") +
                      " worldLength=" + SwordWorldLength(sword).ToString("F4") +
                      " boundsSize=" + GetWorldBounds(sword, 500f).size);
            return sword;
        }

        /// <summary>World-space AABB from Renderer.bounds is unreliable for imported skinned DAE
        /// meshes. Measure the actual shared mesh bounds in the sword's own local space instead.</summary>
        static Bounds SwordLocalBounds(GameObject sword, out bool hasMesh)
        {
            hasMesh = false;
            Bounds b = new Bounds(Vector3.zero, Vector3.zero);
            if (sword == null) return b;

            foreach (Transform t in sword.GetComponentsInChildren<Transform>(true))
            {
                Mesh mesh = null;
                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh;
                if (mesh == null)
                {
                    SkinnedMeshRenderer smr = t.GetComponent<SkinnedMeshRenderer>();
                    if (smr != null) mesh = smr.sharedMesh;
                }
                if (mesh == null) continue;

                Bounds lb = mesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = c + new Vector3(
                        (i & 1) != 0 ? e.x : -e.x,
                        (i & 2) != 0 ? e.y : -e.y,
                        (i & 4) != 0 ? e.z : -e.z);
                    Vector3 p = sword.transform.InverseTransformPoint(t.TransformPoint(corner));
                    if (!hasMesh) { b = new Bounds(p, Vector3.zero); hasMesh = true; }
                    else b.Encapsulate(p);
                }
            }
            return b;
        }

        static float SwordWorldLength(GameObject sword)
        {
            bool has;
            Bounds b = SwordLocalBounds(sword, out has);
            if (!has) return 0f;
            float localLen = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            Vector3 s = sword.transform.lossyScale;
            float uniform = (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
            return localLen * uniform;
        }

        static float FindLocalMinYInSwordSpace(GameObject sword, out bool hasMesh)
        {
            return SwordLocalBounds(sword, out hasMesh).min.y;
        }

        static float FindLocalMaxYInSwordSpace(GameObject sword)
        {
            bool has;
            return SwordLocalBounds(sword, out has).max.y;
        }

        /// <summary>Put the lowest point of the sword (the hilt bottom) at the parent/hand origin
        /// while keeping the ready-stance rotation and scale intact.</summary>
        static void AlignSwordHiltToParentOrigin(GameObject sword, Transform parent)
        {
            if (sword == null || parent == null) return;
            bool hasHilt;
            float minY = FindLocalMinYInSwordSpace(sword, out hasHilt);
            if (!hasHilt) return;

            Vector3 hiltLocal = new Vector3(0f, minY, 0f);
            Vector3 scaled = Vector3.Scale(sword.transform.localScale, hiltLocal);
            sword.transform.localPosition = -(sword.transform.localRotation * scaled);
        }

        static Transform FindRightArmFallback(Transform root)
        {
            Transform best = null; int bestScore = int.MinValue;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = NormalizeBoneName(t.name);
                int score = 0;
                bool isRight = n.Contains("right") || n.StartsWith("r");
                bool isLeft = n.Contains("left") || n.StartsWith("l");
                if (!isRight || isLeft) continue;
                if (n.Contains("hand") || n.Contains("wrist")) score += 120;
                if (n.StartsWith("rarm") && n.Length > 4 && char.IsDigit(n[4])) score += (n[4] - '0') * 10;
                if (n.Contains("lowerarm") || n.Contains("forearm") || n.Contains("arm2") || n.Contains("loarm")) score += 100;
                if (n.Contains("arm")) score += 50;
                if (n.Contains("finger") || n.Contains("thumb")) score -= 60;
                if (n.Contains("leg") || n.Contains("foot")) score -= 200;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return bestScore >= 50 ? best : null;
        }

        static Transform FindRightHand(Transform root)
        {
            Transform best = null;
            int bestScore = int.MinValue;
            var candidates = new System.Collections.Generic.List<string>();

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = NormalizeBoneName(t.name);
                bool nameLooksRelevant = n.Contains("hand") || n.Contains("wrist") || ((n.StartsWith("r") || n.Contains("right")) && n.Contains("arm"));
                if (nameLooksRelevant)
                    candidates.Add(t.name + " (norm=" + n + ")");

                int score = 0;
                if (n == "righthand" || n == "handr" || n == "rhand" || n == "righthandbone") score += 140;
                if (n.Contains("righthand")) score += 120;
                if (n.Contains("handr")) score += 100;
                if (n.Contains("rhand")) score += 90;
                if (n.Contains("rightwrist") || n.Contains("wristr")) score += 110;
                if (n.Contains("wrist") && (n.StartsWith("r") || n.Contains("right"))) score += 80;
                if (n.Contains("hand") && (n.StartsWith("r") || n.Contains("right"))) score += 85;
                if (n == "rhand" || n == "handr" || n == "rwr" || n == "rwrist") score += 140;
                // Fire Emblem/3DS rigs call the hand bone "r_arm4". Its child is a grip
                // node ("buki_r_1"), so "no children" is too strict: check for further
                // arm bones instead, and prefer the highest arm index (4 > 2 > 1).
                bool hasFurtherArm = false;
                foreach (Transform child in t)
                {
                    string cn = NormalizeBoneName(child.name);
                    if (cn.StartsWith("rarm") || cn.StartsWith("larm") || cn.Contains("rightarm") || cn.Contains("leftarm"))
                    { hasFurtherArm = true; break; }
                }
                bool terminalRightArm = (n.StartsWith("rarm") || n.Contains("rightarm")) && !hasFurtherArm;
                if (terminalRightArm) score += 150;
                if (n.StartsWith("rarm") && n.Length > 4 && char.IsDigit(n[4])) score += (n[4] - '0') * 5;
                if (n.Contains("arm") && (n.StartsWith("r") || n.Contains("right"))) score += 10;
                if (n.Contains("finger") || n.Contains("thumb") || n.Contains("index") || n.Contains("middle") || n.Contains("ring") || n.Contains("pinky")) score -= 40;
                if (n.Contains("left")) score -= 300;
                if (n.StartsWith("l") && (n.Contains("hand") || n.Contains("wrist") || n.Contains("arm"))) score -= 300;
                if (n.Contains("weapon") || n.Contains("sword") || n.Contains("equip")) score += 10;
                if (score > bestScore) { bestScore = score; best = t; }
            }

            Debug.Log("[TrialSceneBuilder] Right-hand candidates: " + (candidates.Count > 0 ? string.Join(" | ", candidates.ToArray()) : "(none)"));
            string bestNorm = best != null ? NormalizeBoneName(best.name) : string.Empty;
            bool bestLooksLikeHand = best != null &&
                (bestNorm.Contains("hand") || bestNorm.Contains("wrist") || bestNorm.StartsWith("rarm"));
            if (bestLooksLikeHand && bestScore >= 60)
            {
                Debug.Log("[TrialSceneBuilder] Right-hand bone selected: " + best.name + " (score=" + bestScore + ") path=" + GetTransformPath(best));
                return best;
            }
            Debug.LogWarning("[TrialSceneBuilder] No right-hand bone found (best=" + (best != null ? best.name : "null") + " score=" + bestScore + "); will use right-arm fallback.");
            return null;
        }

        static void UpgradeMaterials(GameObject root, string label, bool forceDoubleSided = false, bool forceOpaque = false)
        {
            if (root == null) return;

            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogWarning("[TrialSceneBuilder] URP shader not found; skipping material upgrade for " + label);
                return;
            }

            var cache = new Dictionary<string, Material>();
            int changed = 0;

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = renderer.sharedMaterials;
                bool dirty = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material original = shared[i];
                    Material upgraded = UpgradeMaterial(original, shader, cache, forceDoubleSided, forceOpaque);
                    if (upgraded != original)
                    {
                        shared[i] = upgraded;
                        dirty = true;
                        changed++;
                    }
                }
                if (dirty) renderer.sharedMaterials = shared;
            }

            Debug.Log("[TrialSceneBuilder] Upgraded " + changed + " material slot(s) on " + label + (forceDoubleSided ? " (double-sided)" : "") + (forceOpaque ? " (opaque)" : "") + ".");
        }

        static Material UpgradeMaterial(Material original, Shader shader, Dictionary<string, Material> cache, bool forceDoubleSided, bool forceOpaque)
        {
            if (original == null) return original;

            string shaderName = original.shader != null ? original.shader.name : string.Empty;
            bool needsUpgrade = original.shader == null
                || shaderName == "Standard"
                || shaderName.Contains("Legacy")
                || shaderName.Contains("InternalErrorShader")
                || shaderName == "Hidden/InternalErrorShader";

            Texture baseTex = GetAnyTexture(original, "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo");
            Texture normalTex = GetAnyTexture(original, "_BumpMap", "_NormalMap");

            // For castle/character we still want to force cull/opaque even if already URP.
            if (!needsUpgrade && shaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) && !forceDoubleSided && !forceOpaque)
                return original;

            string key = (original.name ?? "mat") + "|" + (baseTex != null ? baseTex.name : "nobase") + "|" + (normalTex != null ? normalTex.name : "nonrm") + "|ds=" + forceDoubleSided + "|op=" + forceOpaque;
            if (cache.TryGetValue(key, out Material cached)) return cached;

            Material mat = new Material(original) { shader = shader, name = original.name };

            if (baseTex == null) baseTex = FindTextureForMaterial(original.name, false);
            if (normalTex == null) normalTex = FindTextureForMaterial(original.name, true);

            if (baseTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                mat.color = Color.white;
            }

            if (normalTex != null)
            {
                EnsureNormalImport(normalTex);
                if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", normalTex);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (forceDoubleSided)
            {
                // Render both sides to prevent invisible interior walls/floors/hair/cape.
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // 0 = Off (both sides)
                if (mat.HasProperty("_CullMode")) mat.SetFloat("_CullMode", 0f);
                mat.doubleSidedGI = true;
            }

            if (forceOpaque)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f); // Opaque
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }

            cache[key] = mat;
            return mat;
        }

        static Texture GetAnyTexture(Material mat, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (mat.HasProperty(names[i]))
                {
                    Texture tex = mat.GetTexture(names[i]);
                    if (tex != null) return tex;
                }
            }
            return null;
        }

        static Texture FindTextureForMaterial(string materialName, bool normal)
        {
            if (string.IsNullOrEmpty(materialName)) return null;
            string[] guids = AssetDatabase.FindAssets(materialName + " t:Texture2D");
            Texture fallback = null;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                if (!file.StartsWith(materialName, StringComparison.OrdinalIgnoreCase)) continue;
                bool isNormal = file.IndexOf("Nrm", StringComparison.OrdinalIgnoreCase) >= 0
                    || file.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0;
                if (normal && isNormal) return AssetDatabase.LoadAssetAtPath<Texture>(path);
                if (!normal && !isNormal && (file.IndexOf("Alb", StringComparison.OrdinalIgnoreCase) >= 0 || file.IndexOf("Albedo", StringComparison.OrdinalIgnoreCase) >= 0 || file.IndexOf("Base", StringComparison.OrdinalIgnoreCase) >= 0))
                    return AssetDatabase.LoadAssetAtPath<Texture>(path);
                if (!normal && !isNormal && fallback == null) fallback = AssetDatabase.LoadAssetAtPath<Texture>(path);
            }
            return normal ? null : fallback;
        }

        static void EnsureNormalImport(Texture tex)
        {
            string path = AssetDatabase.GetAssetPath(tex);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            if (importer.textureType == TextureImporterType.NormalMap) return;
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------ Laslow textures / report

        static void AssignLaslowTextures(GameObject visual)
        {
            if (visual == null) return;
            int assigned = 0;

            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = renderer.sharedMaterials;
                bool dirty = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null) continue;

                    string matName = mat.name ?? string.Empty;
                    string key = matName.ToLowerInvariant();

                    // Body / outfit / armor / cape / shield / accessories
                    if (key.Contains("body") || key.Contains("dres") || key.Contains("dress") || key.Contains("shield") || key.Contains("acc") || key.Contains("armor") || key.Contains("cape"))
                    {
                        Texture tex = FindLaslowTextureForMaterial(matName, preferBody: true);
                        if (tex != null && ApplyBaseMap(mat, tex)) { dirty = true; assigned++; }
                    }
                    // Head / face / eye
                    else if (key.Contains("head") || key.Contains("face") || key.Contains("eye"))
                    {
                        Texture tex = FindLaslowTextureForMaterial(matName, preferBody: false);
                        if (tex != null && ApplyBaseMap(mat, tex)) { dirty = true; assigned++; }
                    }
                    // Hair
                    else if (key.Contains("hair"))
                    {
                        Texture tex = FindLaslowTextureForMaterial(matName, preferBody: false);
                        if (tex != null && ApplyBaseMap(mat, tex)) { dirty = true; assigned++; }
                    }
                    else
                    {
                        // Fallback: try by name match anyway.
                        Texture tex = FindLaslowTextureForMaterial(matName, preferBody: false);
                        if (tex != null && ApplyBaseMap(mat, tex)) { dirty = true; assigned++; }
                    }

                    // Keep Laslow fully visible.
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                    if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                    mat.doubleSidedGI = true;
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                }

                if (dirty) renderer.sharedMaterials = mats;
            }

            Debug.Log("[TrialSceneBuilder] Assigned Laslow RGB textures to material slots: " + assigned);
        }

        static bool ApplyBaseMap(Material mat, Texture tex)
        {
            if (mat == null || tex == null) return false;
            bool changed = false;
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", tex); changed = true; }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", tex); changed = true; }
            if (mat.HasProperty("_BaseColor")) { mat.SetColor("_BaseColor", Color.white); changed = true; }
            mat.color = Color.white;
            return changed;
        }

        static Texture FindLaslowTextureForMaterial(string materialName, bool preferBody)
        {
            // Match by material name tokens against Laslow RGB textures.
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/3DS - Fire Emblem_ Fates - Characters - Laslow (2)/Laslow" });
            if (guids == null || guids.Length == 0) return null;

            string matNorm = NormalizeName(materialName);
            Texture best = null;
            int bestScore = int.MinValue;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                if (file.IndexOf("RGB", StringComparison.OrdinalIgnoreCase) < 0) continue;

                string norm = NormalizeName(file);
                int score = 0;

                if (matNorm.Contains("hair") && norm.Contains("hair")) score += 100;
                if ((matNorm.Contains("head") || matNorm.Contains("face")) && norm.Contains("head") && !norm.Contains("eye")) score += 100;
                if (matNorm.Contains("eye") && norm.Contains("eye")) score += 120;
                if ((matNorm.Contains("body") || matNorm.Contains("skin")) && norm.Contains("body")) score += 100;
                if ((matNorm.Contains("dres") || matNorm.Contains("dress") || matNorm.Contains("upp")) && norm.Contains("dres")) score += 100;
                if (matNorm.Contains("shield") && norm.Contains("shield")) score += 120;
                if ((matNorm.Contains("acc") || matNorm.Contains("accessory")) && norm.Contains("shield")) score += 80;

                // Hero outfit specific.
                if (matNorm.Contains("hero") && norm.Contains("hero")) score += 20;
                if (matNorm.Contains("merk") && norm.Contains("merk")) score += 10;

                // Prefer _cl0n_ (normal color) over _cl0d_ when ambiguous.
                if (norm.Contains("cl0n")) score += 5;
                if (norm.Contains("cl0d")) score -= 2;

                // Token overlap.
                score += TokenOverlapScore(matNorm, norm);

                // Keep body/accessory textures eligible for dres/upp materials.
                if (preferBody && (norm.Contains("body") || norm.Contains("dres") || norm.Contains("shield"))) score += 2;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = AssetDatabase.LoadAssetAtPath<Texture>(path);
                }
            }

            // Only accept a reasonable match.
            if (bestScore < 15) return null;
            return best;
        }

        static int TokenOverlapScore(string a, string b)
        {
            string[] tokens = { "body", "head", "eye", "hair", "dres", "upp", "low", "shield", "acc", "merk", "ch117", "hero", "merc" };
            int score = 0;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (a.Contains(tokens[i]) && b.Contains(tokens[i])) score += 8;
            }
            return score;
        }

        static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            return name.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "").Replace(".", "").Replace("(", "").Replace(")", "");
        }

        static string NormalizeBoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            int colon = name.LastIndexOf(':');
            if (colon >= 0 && colon < name.Length - 1) name = name.Substring(colon + 1);
            return name.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace(".", "").Replace("-", "").Replace(":", "");
        }

        static void LogLaslowSwordRatio(GameObject visual, GameObject sword, PlayerController player)
        {
            Bounds vb = visual != null ? GetWorldBounds(visual, 500f, true) : new Bounds();
            Bounds sb = sword != null ? GetWorldBounds(sword, 500f, false) : new Bounds();
            float charHeight = vb.size.y;
            float swordLength = SwordWorldLength(sword);
            float ratio = charHeight > 0.0001f ? (swordLength / charHeight) : 0f;

            CharacterController cc = player != null ? player.GetComponent<CharacterController>() : null;
            int enabledRenderers = 0;
            int totalRenderers = 0;
            if (visual != null)
            {
                foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    totalRenderers++;
                    if (r.enabled && r.gameObject.activeInHierarchy) enabledRenderers++;
                }
            }

            bool onFloor = player != null && Mathf.Abs(player.transform.position.y - 0.1f) < 2f; // rough (setup places at floor+0.1)
            // More accurate: feet should be near floor point (player y - 0 is cc bottom at y=player.y for this setup? no: CC bottom is player.y + 0.0 local with this setup)
            // In our setup player.transform.position = floorPoint + up*0.1, and CC bottom local is 0, so feet at player.y.
            if (visual != null)
            {
                float feetY = vb.min.y;
                float floorApprox = feetY; // expected flush
                onFloor = Mathf.Abs(feetY - (player != null ? player.transform.position.y : feetY)) < 0.15f;
            }

            Debug.Log("[TrialSceneBuilder] Laslow final world height=" + charHeight.ToString("F4") + "m (target 1.75m)");
            Debug.Log("[TrialSceneBuilder] RoyalBroadsword final world length=" + swordLength.ToString("F4") + "m (target " + (1.75f * 3f / 5f).ToString("F4") + "m)");
            Debug.Log("[TrialSceneBuilder] Sword/Character ratio=" + ratio.ToString("F4") + " (swordLength/characterHeight, target 0.60 = 3:5)");
            Debug.Log("[TrialSceneBuilder] CharacterVisual renderers enabled=" + enabledRenderers + "/" + totalRenderers +
                      " activeInHierarchy=" + (visual != null && visual.activeInHierarchy) +
                      " playerOnFloor=" + onFloor +
                      " playerPos=" + (player != null ? player.transform.position.ToString() : "null") +
                      " ccBottomLocalY=" + (cc != null ? (cc.center.y - cc.height * 0.5f).ToString("F2") : "n/a"));
        }

        // ------------------------------------------------------------ camera / input / HUD

        static void ConfigureCamera(Transform player)
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null)
            {
                GameObject camObj = GameObject.Find("Main Camera");
                if (camObj == null)
                {
                    camObj = new GameObject("Main Camera");
                    Undo.RegisterCreatedObjectUndo(camObj, "Create Main Camera");
                }
                cam = camObj.GetComponent<UnityEngine.Camera>();
                if (cam == null) cam = Undo.AddComponent<UnityEngine.Camera>(camObj);
                camObj.tag = "MainCamera";
            }

            cam.tag = "MainCamera";
            cam.enabled = true;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 500f;

            // Remove AudioListeners on non-main cameras later; ensure main has one.
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            ThirdPersonCameraComponent follow = cam.GetComponent<ThirdPersonCameraComponent>();
            if (follow == null) follow = Undo.AddComponent<ThirdPersonCameraComponent>(cam.gameObject);

            SerializedObject so = new SerializedObject(follow);
            so.FindProperty("target").objectReferenceValue = player;
            so.FindProperty("offset").vector3Value = new Vector3(0f, 2.2f, -4.5f);
            so.FindProperty("lookAtHeight").floatValue = 1.2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            follow.SnapToTarget();
            EditorUtility.SetDirty(follow);
            EditorUtility.SetDirty(cam);
            Debug.Log("[TrialSceneBuilder] Main Camera configured. pos=" + cam.transform.position +
                      " near=" + cam.nearClipPlane + " far=" + cam.farClipPlane + " target=" + player.name);
        }

        static void DisableExtraCameras()
        {
            UnityEngine.Camera main = UnityEngine.Camera.main;
            int disabled = 0;
            foreach (UnityEngine.Camera c in UnityEngine.Object.FindObjectsByType<UnityEngine.Camera>(FindObjectsInactive.Include))
            {
                if (main != null && c == main) continue;
                if (!c.enabled && !c.gameObject.activeInHierarchy) continue;
                Undo.RecordObject(c.gameObject, "Disable Extra Camera");
                c.enabled = false;
                AudioListener al = c.GetComponent<AudioListener>();
                if (al != null) al.enabled = false;
                disabled++;
                Debug.Log("[TrialSceneBuilder] Disabled extra camera: " + c.gameObject.name);
            }
            Debug.Log("[TrialSceneBuilder] Disabled " + disabled + " extra camera(s). Main Camera active=" + (main != null && main.enabled));
        }

        static void EnsureLighting()
        {
            Light mainLight = null;
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional) { mainLight = lights[i]; break; }
            }

            if (mainLight == null)
            {
                GameObject go = new GameObject("Directional Light");
                Undo.RegisterCreatedObjectUndo(go, "Create Directional Light");
                mainLight = go.AddComponent<Light>();
                mainLight.type = LightType.Directional;
            }

            mainLight.gameObject.SetActive(true);
            mainLight.enabled = true;
            mainLight.intensity = 1.2f;
            mainLight.color = new Color(1f, 0.97f, 0.90f);
            mainLight.transform.position = new Vector3(0f, 8f, -4f);
            mainLight.transform.rotation = Quaternion.Euler(50f, -25f, 0f);
            mainLight.shadows = LightShadows.Soft;
            EditorUtility.SetDirty(mainLight);
            Debug.Log("[TrialSceneBuilder] Directional light ensured. intensity=" + mainLight.intensity + " pos=" + mainLight.transform.position);
        }

        static void EnsureEventSystem()
        {
            EventSystem es = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject go = new GameObject("EventSystem", typeof(EventSystem));
                Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
                es = go.GetComponent<EventSystem>();
            }

#if ENABLE_INPUT_SYSTEM
            StandaloneInputModule standalone = es.GetComponent<StandaloneInputModule>();
            if (standalone != null) Undo.DestroyObjectImmediate(standalone);
            InputSystemUIInputModule module = es.GetComponent<InputSystemUIInputModule>();
            if (module == null) module = Undo.AddComponent<InputSystemUIInputModule>(es.gameObject);
            module.AssignDefaultActions();
            Debug.Log("[TrialSceneBuilder] EventSystem configured with InputSystemUIInputModule.");
#else
            if (es.GetComponent<StandaloneInputModule>() == null) Undo.AddComponent<StandaloneInputModule>(es.gameObject);
            Debug.Log("[TrialSceneBuilder] EventSystem configured with StandaloneInputModule.");
#endif
            EditorUtility.SetDirty(es.gameObject);
        }

        static void EnsureSwordCombat(PlayerController player, GameObject sword)
        {
            SwordCombat combat = player.GetComponent<SwordCombat>();
            if (combat == null) combat = Undo.AddComponent<SwordCombat>(player.gameObject);

            Transform pivot = player.transform.Find("CharacterVisual/WeaponPivot");
            if (pivot == null)
            {
                foreach (Transform t in player.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "WeaponPivot") { pivot = t; break; }
                }
            }
            Transform tip = sword != null ? sword.transform.Find("SwordTip") : null;
            TrailRenderer trail = tip != null ? tip.GetComponent<TrailRenderer>() : null;

            SerializedObject so = new SerializedObject(combat);
            if (pivot != null) so.FindProperty("weaponPivot").objectReferenceValue = pivot;
            if (tip != null) so.FindProperty("swordTip").objectReferenceValue = tip;
            if (trail != null) so.FindProperty("trail").objectReferenceValue = trail;
            so.ApplyModifiedPropertiesWithoutUndo();
            combat.EnsureSetup();
            EditorUtility.SetDirty(combat);

            // Wire HUD ATK -> SwordCombat.TriggerAttack (and keep any existing listeners).
            HUDController hud = UnityEngine.Object.FindAnyObjectByType<HUDController>();
            if (hud != null)
            {
                bool has = false;
                int count = hud.OnAttackPressed.GetPersistentEventCount();
                for (int i = 0; i < count; i++)
                {
                    if (hud.OnAttackPressed.GetPersistentTarget(i) == combat &&
                        hud.OnAttackPressed.GetPersistentMethodName(i) == "TriggerAttack") { has = true; break; }
                }
                if (!has)
                    UnityEventTools.AddPersistentListener(hud.OnAttackPressed, new UnityAction(combat.TriggerAttack));
                EditorUtility.SetDirty(hud);
            }
        }

        static void ReattachSwordTrail(GameObject sword)
        {
            if (sword == null) return;
            Transform tip = sword.transform.Find("SwordTip");
            if (tip == null) return;
            TrailRenderer trail = tip.GetComponent<TrailRenderer>();
            if (trail == null) trail = tip.gameObject.AddComponent<TrailRenderer>();
            trail.emitting = false;
            trail.time = 0.18f;
            trail.startWidth = 0.55f;
            trail.endWidth = 0f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            Debug.Log("[TrialSceneBuilder] Sword trail attached at blade tip: " + tip.position);
        }

        static void EnsureProceduralAnimator(PlayerController player, GameObject visual)
        {
            if (player == null || visual == null) return;
            ProceduralCharacterAnimator anim = visual.GetComponent<ProceduralCharacterAnimator>();
            if (anim == null) anim = Undo.AddComponent<ProceduralCharacterAnimator>(visual);

            SerializedObject so = new SerializedObject(anim);
            so.FindProperty("player").objectReferenceValue = player;
            so.FindProperty("characterRoot").objectReferenceValue = visual.transform;
            // weapon pivot if present
            Transform pivot = visual.transform.Find("WeaponPivot");
            if (pivot == null)
            {
                foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
                    if (t.name == "WeaponPivot") { pivot = t; break; }
            }
            if (pivot != null) so.FindProperty("weaponPivot").objectReferenceValue = pivot;
            so.ApplyModifiedPropertiesWithoutUndo();
            anim.AutoBind();
            EditorUtility.SetDirty(anim);
            Debug.Log("[TrialSceneBuilder] ProceduralCharacterAnimator attached to " + visual.name + " (reads PlayerController IsMoving/IsSprinting/IsGrounded/velocity).");
        }

        static void CleanupStrayWhiteTriangle(PlayerController player)
        {
            // Scan active scene for leftover prototype triangle/arrow/marker meshes (often white/untextured).
            var suspects = new System.Collections.Generic.List<GameObject>();
            Scene scene = SceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null) continue;
                    GameObject go = t.gameObject;
                    if (player != null && (go == player.gameObject || t.IsChildOf(player.transform)))
                    {
                        // Keep player visual/sword/collider children except obvious marker names.
                    }

                    string n = go.name.ToLowerInvariant();
                    // SpawnMarker is a temporary cyan debug sphere; it is removed below.

                    // Never touch core objects.
                    if (go.GetComponent<Light>() != null) continue;
                    if (go.GetComponent<UnityEngine.Camera>() != null) continue;
                    if (go.GetComponent<EventSystem>() != null) continue;
                    if (go.GetComponentInParent<Canvas>() != null) continue;
                    if (go.name == "CharacterVisual" || go.name == "RoyalBroadsword" || go.name == "Trial_CastleRoom" || go.name == "Main Camera" || go.name == "Player") continue;
                    if (player != null && (go == player.gameObject || t.IsChildOf(player.transform))) continue;

                    bool nameHit = n.Contains("triangle") || n.Contains("arrow") || n.Contains("pointer") || n.Contains("wedge") || n.Contains("pyramid") || n.Contains("directionmarker") || n.Contains("facingindicator") || n.Contains("debugtriangle") || n.Contains("playerdirection");
                    // "marker" alone is too generic; only match explicit debug marker names.
                    if (n == "marker" || n.Contains("direction_marker") || n.Contains("facing_marker")) nameHit = true;

                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    bool meshRenderer = mr != null && mr.enabled;
                    bool hasMesh = mf != null && mf.sharedMesh != null;

                    bool looksLikeTriangleMesh = false;
                    if (hasMesh)
                    {
                        string meshName = mf.sharedMesh.name.ToLowerInvariant();
                        looksLikeTriangleMesh = meshName.Contains("triangle") || meshName.Contains("prism") || meshName.Contains("pyramid") || meshName.Contains("cone") || meshName.Contains("wedge");
                    }

                    bool untexturedWhite = false;
                    if (meshRenderer)
                    {
                        Material mat = mr.sharedMaterial;
                        bool noTex = mat == null || (mat.mainTexture == null && (!mat.HasProperty("_BaseMap") || mat.GetTexture("_BaseMap") == null));
                        Color c = Color.white;
                        if (mat != null)
                        {
                            if (mat.HasProperty("_BaseColor")) c = mat.GetColor("_BaseColor");
                            else c = mat.color;
                        }
                        bool whiteish = c.r > 0.85f && c.g > 0.85f && c.b > 0.85f;
                        untexturedWhite = noTex && whiteish;
                    }

                    // Remove only obvious debug leftovers: name match, or triangle-like mesh that is small.
                    bool shouldRemove = nameHit || looksLikeTriangleMesh;
                    // Also catch small white untextured marker meshes near camera/player (common prototype arrow).
                    if (!shouldRemove && meshRenderer && untexturedWhite && hasMesh)
                    {
                        int triCount = mf.sharedMesh.triangles.Length / 3;
                        Bounds bb = GetWorldBounds(go, 500f, false);
                        float max = Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z));
                        // small, simple, white, untextured mesh = likely prototype marker
                        if (max <= 2f && triCount <= 128) shouldRemove = true;
                    }

                    if (shouldRemove)
                    {
                        Bounds b = GetWorldBounds(go, 500f, false);
                        float max = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                        if (max > 3f) continue; // big object, not a marker
                        suspects.Add(go);
                    }
                }
            }

            // Also explicitly remove common leftover names under Player/Main Camera roots.
            string[] explicitNames = { "SpawnMarker", "DirectionMarker", "FacingIndicator", "Triangle", "WhiteTriangle", "Arrow", "PlayerDirection", "DebugTriangle" };
            foreach (string en in explicitNames)
            {
                GameObject go = GameObject.Find(en);
                if (go != null && !suspects.Contains(go)) suspects.Add(go);
            }

            int removed = 0;
            foreach (GameObject go in suspects)
            {
                if (go == null) continue;
                string path = GetTransformPath(go.transform);
                Debug.Log("[TrialSceneBuilder] Removing stray white triangle/marker: name=" + go.name + " path=" + path);
                Undo.DestroyObjectImmediate(go);
                removed++;
            }
            if (removed == 0)
                Debug.Log("[TrialSceneBuilder] No stray white triangle/marker objects found.");
            else
                Debug.Log("[TrialSceneBuilder] Removed " + removed + " stray white triangle/marker object(s).");
        }

        static string GetTransformPath(Transform t)
        {
            if (t == null) return "null";
            string p = t.name;
            while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        static void EnsureGroundPlane()
        {
            GameObject plane = GameObject.Find("Trial_Ground");
            if (plane == null)
            {
                plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                plane.name = "Trial_Ground";
                Undo.RegisterCreatedObjectUndo(plane, "Create Trial_Ground");
            }
            plane.transform.position = Vector3.zero;
            plane.transform.localScale = new Vector3(4f, 1f, 4f);
            Renderer r = plane.GetComponent<Renderer>();
            if (r != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null)
                {
                    Material m = new Material(shader) { color = new Color(0.25f, 0.27f, 0.30f, 1f) };
                    r.sharedMaterial = m;
                }
            }
        }

        static void PrintSceneReport(GameObject room, GameObject player, GameObject visual, GameObject sword)
        {
            Bounds roomB = room != null ? GetWorldBounds(room, 20000f) : new Bounds();
            Bounds visB = visual != null ? GetWorldBounds(visual, 500f, true) : new Bounds();
            Bounds swordB = sword != null ? GetWorldBounds(sword, 500f) : new Bounds();
            CharacterController cc = player != null ? player.GetComponent<CharacterController>() : null;
            UnityEngine.Camera cam = UnityEngine.Camera.main;

            int visualRenderers = visual != null ? visual.GetComponentsInChildren<Renderer>(true).Length : 0;
            int swordRenderers = sword != null ? sword.GetComponentsInChildren<Renderer>(true).Length : 0;

            Debug.Log("[TrialSceneBuilder] REPORT roomPos=" + (room != null ? room.transform.position.ToString() : "null") +
                      " roomBoundsCenter=" + roomB.center + " roomBoundsSize=" + roomB.size +
                      " roomBoundsMin=" + roomB.min + " roomBoundsMax=" + roomB.max);
            Debug.Log("[TrialSceneBuilder] REPORT playerPos=" + (player != null ? player.transform.position.ToString() : "null") +
                      " active=" + (player != null && player.activeInHierarchy) +
                      " ccHeight=" + (cc != null ? cc.height.ToString("F2") : "n/a") +
                      " ccRadius=" + (cc != null ? cc.radius.ToString("F2") : "n/a") +
                      " ccCenter=" + (cc != null ? cc.center.ToString() : "n/a"));
            Debug.Log("[TrialSceneBuilder] REPORT characterVisualActive=" + (visual != null && visual.activeInHierarchy) +
                      " pos=" + (visual != null ? visual.transform.position.ToString() : "null") +
                      " localPos=" + (visual != null ? visual.transform.localPosition.ToString() : "null") +
                      " localScale=" + (visual != null ? visual.transform.localScale.ToString() : "null") +
                      " boundsCenter=" + visB.center + " boundsSize=" + visB.size +
                      " rendererCount=" + visualRenderers);
            Debug.Log("[TrialSceneBuilder] REPORT swordActive=" + (sword != null && sword.activeInHierarchy) +
                      " pos=" + (sword != null ? sword.transform.position.ToString() : "null") +
                      " parent=" + (sword != null && sword.transform.parent != null ? sword.transform.parent.name : "null") +
                      " boundsCenter=" + swordB.center + " boundsSize=" + swordB.size +
                      " swordLength=" + SwordWorldLength(sword) +
                      " rendererCount=" + swordRenderers);
            Debug.Log("[TrialSceneBuilder] REPORT cameraPos=" + (cam != null ? cam.transform.position.ToString() : "null") +
                      " nearClip=" + (cam != null ? cam.nearClipPlane.ToString("F3") : "n/a") +
                      " farClip=" + (cam != null ? cam.farClipPlane.ToString("F1") : "n/a") +
                      " target=" + (cam != null && cam.GetComponent<ThirdPersonCameraComponent>() != null && cam.GetComponent<ThirdPersonCameraComponent>().Target != null ? cam.GetComponent<ThirdPersonCameraComponent>().Target.name : "null") +
                      " active=" + (cam != null && cam.enabled && cam.gameObject.activeInHierarchy));
        }

        static void EnsureHudButtonLogs()
        {
            // Ensure key HUD buttons emit a debug log even if no gameplay hookup is present.
            EnsureButtonLog("BagButton", "Bag");
            EnsureButtonLog("AttackButton", "Attack");
            EnsureButtonLog("JumpButton", "Jump");
            EnsureButtonLog("Skill1Button", "Skill1");
            EnsureButtonLog("Skill2Button", "Skill2");
            EnsureButtonLog("SprintToggle", "Sprint");
            EnsureButtonLog("SettingsButton", "Settings");

            // Also add a generic logger to any HUDController-bound events with no listeners.
            HUDController hud = UnityEngine.Object.FindAnyObjectByType<HUDController>();
            if (hud != null)
            {
                AddLogIfEmpty(hud.OnBagPressed, "[HUD] Bag pressed");
                AddLogIfEmpty(hud.OnAttackPressed, "[HUD] Attack pressed");
                AddLogIfEmpty(hud.OnJumpPressed, "[HUD] Jump pressed");
                AddLogIfEmpty(hud.OnSkill1Pressed, "[HUD] Skill1 pressed");
                AddLogIfEmpty(hud.OnSkill2Pressed, "[HUD] Skill2 pressed");
                AddLogIfEmpty(hud.OnSettingsPressed, "[HUD] Settings pressed");
                EditorUtility.SetDirty(hud);
            }
        }

        static void EnsureButtonLog(string objectName, string label)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null) return;
            Button button = go.GetComponent<Button>();
            if (button == null) return;

            bool hasLog = false;
            int count = button.onClick.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                string method = button.onClick.GetPersistentMethodName(i);
                if (method == "LogMessage" || method == "Log") { hasLog = true; break; }
            }
            if (hasLog) return;

            DebugLogRelay relay = go.GetComponent<DebugLogRelay>();
            if (relay == null) relay = Undo.AddComponent<DebugLogRelay>(go);
            relay.message = "[HUD] " + label + " clicked";
            UnityEventTools.AddPersistentListener(button.onClick, new UnityAction(relay.Emit));
            EditorUtility.SetDirty(button);
            EditorUtility.SetDirty(relay);
        }

        static void AddLogIfEmpty(UnityEvent evt, string message)
        {
            if (evt == null || evt.GetPersistentEventCount() > 0) return;
            // UnityEvent has no target method for plain Debug.Log string without a component;
            // use a hidden relay attached to HUD.
            HUDController hud = UnityEngine.Object.FindAnyObjectByType<HUDController>();
            if (hud == null) return;
            DebugLogRelay relay = hud.GetComponent<DebugLogRelay>();
            if (relay == null) relay = hud.gameObject.AddComponent<DebugLogRelay>();
            relay.message = message;
            UnityEventTools.AddPersistentListener(evt, new UnityAction(relay.Emit));
        }

        // ------------------------------------------------------------ build settings

        static void SetAndroidBuildScene()
        {
            string scenePath = SceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(scenePath))
            {
                Debug.LogWarning("[TrialSceneBuilder] Active scene is not saved; cannot add to Build Settings.");
                return;
            }

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                bool isActive = scenes[i].path == scenePath;
                if (isActive) found = true;
                scenes[i] = new EditorBuildSettingsScene(scenes[i].path, isActive || scenes[i].enabled);
            }
            if (!found) scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[TrialSceneBuilder] Active scene set in Build Settings for Android export: " + scenePath);
        }

        // ------------------------------------------------------------ util

        static T LoadAsset<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new FileNotFoundException("Required asset not found at path: " + path, path);
            return asset;
        }
    }

}
