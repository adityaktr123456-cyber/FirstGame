using System;
using System.IO;
using FirstGame.Player;
using FirstGame.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstGame.Editor
{
    /// <summary>
    /// Temporary editor utility (Tools &gt; Fix Player Setup) to repair the Player GameObject setup in unityfirst.
    /// </summary>
    public static class FixPlayerSetupTool
    {
        const string TargetSceneName = "unityfirst";
        const string TargetScenePath = "Assets/unityfirst.unity";

        [MenuItem("Tools/Fix Player Setup")]
        public static void FixPlayerSetup()
        {
            Scene scene = EnsureTargetScene();
            if (!scene.IsValid()) return;

            GameObject playerObject = FindPlayerObject(scene);
            if (playerObject == null)
            {
                Debug.LogError("[FixPlayerSetup] Could not find 'Player' GameObject in scene '" + scene.name + "'.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fix Player Setup");

            int removedCapsules = RemoveDuplicateCapsuleColliders(playerObject);
            Transform rightHandBone = ReparentWeaponPivot(playerObject);
            AssignPlayerControllerReferences(playerObject);
            RefreshProceduralAnimator(playerObject);

            Undo.CollapseUndoOperations(undoGroup);

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);

            Debug.Log("[FixPlayerSetup] Complete on '" + scene.name + "' | removedCapsuleColliders=" + removedCapsules +
                      " | rightHandBone=" + (rightHandBone != null ? rightHandBone.name : "not found") +
                      " | sceneSaved=" + saved);
        }

        static Scene EnsureTargetScene()
        {
            Scene active = SceneManager.GetActiveScene();
            if (string.Equals(active.name, TargetSceneName, StringComparison.OrdinalIgnoreCase))
                return active;

            if (!File.Exists(TargetScenePath))
            {
                Debug.LogError("[FixPlayerSetup] Active scene is '" + active.name + "' and '" + TargetScenePath + "' does not exist.");
                return default;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return default;

            return EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
        }

        static GameObject FindPlayerObject(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (string.Equals(t.name, "Player", StringComparison.Ordinal))
                        return t.gameObject;
                }
            }

            PlayerController fallback = UnityEngine.Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            return fallback != null ? fallback.gameObject : null;
        }

        static int RemoveDuplicateCapsuleColliders(GameObject playerObject)
        {
            CharacterController cc = playerObject.GetComponent<CharacterController>();
            if (cc == null)
                Debug.LogWarning("[FixPlayerSetup] Player has no CharacterController component.");

            CapsuleCollider[] capsules = playerObject.GetComponents<CapsuleCollider>();
            for (int i = 0; i < capsules.Length; i++)
            {
                Undo.DestroyObjectImmediate(capsules[i]);
            }

            return capsules.Length;
        }

        static Transform ReparentWeaponPivot(GameObject playerObject)
        {
            Transform characterVisual = FindDescendantByName(playerObject.transform, "CharacterVisual");
            if (characterVisual == null)
            {
                Debug.LogWarning("[FixPlayerSetup] Could not find 'CharacterVisual' under Player.");
                return null;
            }

            Transform rightHand = ProceduralCharacterAnimator.FindRightHandBone(characterVisual);
            if (rightHand == null)
            {
                Debug.LogWarning("[FixPlayerSetup] Could not find a right hand/wrist bone inside CharacterVisual.");
                return null;
            }

            Transform weaponPivot = FindDescendantByName(playerObject.transform, "WeaponPivot");
            if (weaponPivot == null)
            {
                Debug.LogWarning("[FixPlayerSetup] Could not find 'WeaponPivot' under Player.");
                return rightHand;
            }

            Undo.SetTransformParent(weaponPivot, rightHand, "Reparent WeaponPivot");
            Undo.RecordObject(weaponPivot, "Reset WeaponPivot Local Position");
            weaponPivot.localPosition = Vector3.zero;
            weaponPivot.localRotation = Quaternion.identity;
            weaponPivot.localScale = Vector3.one;
            EditorUtility.SetDirty(weaponPivot);

            return rightHand;
        }

        static void AssignPlayerControllerReferences(GameObject playerObject)
        {
            PlayerController controller = playerObject.GetComponent<PlayerController>();
            if (controller == null)
            {
                Debug.LogWarning("[FixPlayerSetup] Player has no PlayerController component.");
                return;
            }

            UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
            if (mainCamera == null)
            {
                GameObject camObj = GameObject.Find("Main Camera");
                if (camObj != null) mainCamera = camObj.GetComponent<UnityEngine.Camera>();
            }
            if (mainCamera == null)
                mainCamera = UnityEngine.Object.FindAnyObjectByType<UnityEngine.Camera>(FindObjectsInactive.Include);

            Animator childAnimator = null;
            foreach (Animator candidate in playerObject.GetComponentsInChildren<Animator>(true))
            {
                if (candidate.transform != playerObject.transform)
                {
                    childAnimator = candidate;
                    break;
                }
            }
            if (childAnimator == null)
                childAnimator = playerObject.GetComponent<Animator>();

            HUDController hud = UnityEngine.Object.FindAnyObjectByType<HUDController>(FindObjectsInactive.Include);

            Undo.RecordObject(controller, "Assign PlayerController References");
            SerializedObject playerSo = new SerializedObject(controller);

            SerializedProperty cameraProp = playerSo.FindProperty("cameraTransform");
            if (cameraProp != null && mainCamera != null)
                cameraProp.objectReferenceValue = mainCamera.transform;

            SerializedProperty animatorProp = playerSo.FindProperty("animator");
            if (animatorProp != null && childAnimator != null)
                animatorProp.objectReferenceValue = childAnimator;

            SerializedProperty hudProp = playerSo.FindProperty("hud");
            if (hudProp != null && hud != null)
                hudProp.objectReferenceValue = hud;

            playerSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(controller);

            Debug.Log("[FixPlayerSetup] PlayerController wired | camera=" + (mainCamera != null ? mainCamera.name : "null") +
                      " | animator=" + (childAnimator != null ? childAnimator.name : "null") +
                      " | hud=" + (hud != null ? hud.name : "null"));
        }

        static void RefreshProceduralAnimator(GameObject playerObject)
        {
            ProceduralCharacterAnimator anim = playerObject.GetComponentInChildren<ProceduralCharacterAnimator>(true);
            if (anim == null) return;

            Undo.RecordObject(anim, "AutoBind ProceduralCharacterAnimator Bones");
            anim.AutoBind();
            EditorUtility.SetDirty(anim);
        }

        static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, targetName, StringComparison.Ordinal))
                    return t;
            }
            return null;
        }
    }
}
