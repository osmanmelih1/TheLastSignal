using System;
using System.Collections.Generic;
using System.Reflection;
using TheLastSignal.Game;
using TheLastSignal.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// Builds the MainMenu scene (night-sky camera reusing the LastSignal sky and volume profile, menu controller,
    /// EventSystem), creates the MainMixer AudioMixer with Music and SFX groups and exposed volume parameters, and
    /// puts MainMenu first in Build Settings. Idempotent; refuses to run with a modified open scene.
    /// </summary>
    public static class MainMenuSetup
    {
        public const string ScenePath = "Assets/_Game/Scenes/MainMenu.unity";
        public const string MixerPath = "Assets/_Game/Audio/Resources/MainMixer.mixer";
        private const string SkyMaterial = "Assets/_Game/Art/Rendering/Sky/M_Sky_LastSignal.mat";
        private const string VolumeProfilePath = "Assets/_Game/Art/Rendering/Volumes/VP_LastSignal.asset";

        [MenuItem("The Last Signal/UI/Build Main Menu Scene And Mixer")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().isDirty)
            {
                Debug.LogError("[MainMenuSetup] Leave Play Mode and save or discard the open scene first.");
                return;
            }
            EnsureMixer();
            BuildScene();
            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[MainMenuSetup] MainMenu scene, mixer and Build Settings ready.");
        }

        // ---------- Mixer ----------

        private static void EnsureMixer()
        {
            if (AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath))
                return;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MixerPath)!);
            AssetDatabase.Refresh();
            // AudioMixerController has no public API; these members exist in Unity 6000.3 (verified by reflection).
            Assembly editor = typeof(Editor).Assembly;
            Type controllerType = editor.GetType("UnityEditor.Audio.AudioMixerController", true);
            Type groupType = editor.GetType("UnityEditor.Audio.AudioMixerGroupController", true);
            Type pathType = editor.GetType("UnityEditor.Audio.AudioGroupParameterPath", true);
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

            object controller = controllerType.GetMethod("CreateMixerControllerAtPath", flags)!.Invoke(null, new object[] { MixerPath });
            object master = controllerType.GetProperty("masterGroup", flags)!.GetValue(controller);
            MethodInfo createGroup = controllerType.GetMethod("CreateNewGroup", flags)!;
            MethodInfo addChild = controllerType.GetMethod("AddChildToParent", flags)!;
            MethodInfo addToView = controllerType.GetMethod("AddGroupToCurrentView", flags)!;
            MethodInfo addExposed = controllerType.GetMethod("AddExposedParameter", flags)!;
            MethodInfo volumeGuid = groupType.GetMethod("GetGUIDForVolume", flags)!;

            // A fresh controller has no group view yet (the mixer window normally adds it); AddGroupToCurrentView needs one.
            PropertyInfo viewsProperty = controllerType.GetProperty("views", flags)!;
            if (((Array)viewsProperty.GetValue(controller)).Length == 0)
            {
                Type viewType = viewsProperty.PropertyType.GetElementType()!;
                object view = Activator.CreateInstance(viewType);
                viewType.GetField("name", flags)!.SetValue(view, "View");
                viewType.GetField("guids", flags)!.SetValue(view, new[] { (GUID)groupType.GetProperty("groupID", flags)!.GetValue(master) });
                Array views = Array.CreateInstance(viewType, 1);
                views.SetValue(view, 0);
                viewsProperty.SetValue(controller, views);
            }

            var groups = new List<(object group, string parameter)> { (master, GameSettings.MasterParameter) };
            foreach ((string name, string parameter) in new[] { ("Music", GameSettings.MusicParameter), ("SFX", GameSettings.SfxParameter) })
            {
                object group = createGroup.Invoke(controller, new object[] { name, false });
                addChild.Invoke(controller, new[] { group, master });
                addToView.Invoke(controller, new[] { group });
                groups.Add((group, parameter));
            }

            var names = new Dictionary<GUID, string>();
            foreach ((object group, string parameter) in groups)
            {
                var guid = (GUID)volumeGuid.Invoke(group, null);
                object path = Activator.CreateInstance(pathType, flags, null, new[] { group, (object)guid }, null);
                addExposed.Invoke(controller, new[] { path });
                names[guid] = parameter;
            }

            PropertyInfo exposedProperty = controllerType.GetProperty("exposedParameters", flags)!;
            var exposed = (Array)exposedProperty.GetValue(controller);
            Type entryType = exposed.GetType().GetElementType()!;
            FieldInfo guidField = entryType.GetField("guid", flags)!;
            FieldInfo nameField = entryType.GetField("name", flags)!;
            for (int i = 0; i < exposed.Length; i++)
            {
                object entry = exposed.GetValue(i);
                if (names.TryGetValue((GUID)guidField.GetValue(entry), out string parameter))
                {
                    nameField.SetValue(entry, parameter);
                    exposed.SetValue(entry, i);
                }
            }
            exposedProperty.SetValue(controller, exposed);
            EditorUtility.SetDirty((Object)controller);
            AssetDatabase.SaveAssets();
        }

        // ---------- Scene ----------

        private static void BuildScene()
        {
            // Rebuilt from scratch each time; the scene holds only generated objects.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterial);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.23f, 0.33f);
            RenderSettings.ambientEquatorColor = new Color(0.16f, 0.16f, 0.2f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.06f, 0.08f);
            RenderSettings.fog = false;
            RenderSettings.sun = null;

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            // Facing the pre-dawn glow of the LastSignal sky, skyline in the lower third.
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.7f, 0f),
                Quaternion.LookRotation(new Vector3(0.25f, 0.11f, 1f).normalized, Vector3.up));
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = 52f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 500f;
            cameraObject.AddComponent<AudioListener>();
            var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.dithering = true;

            var volumeObject = new GameObject("Volume_Global");
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            var events = new GameObject("EventSystem", typeof(EventSystem));
            events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

            var menu = new GameObject("MainMenu");
            var controller = menu.AddComponent<MainMenuController>();
            var serialized = new SerializedObject(controller);
            serialized.FindProperty("driftCamera").objectReferenceValue = cameraObject.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void EnsureBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
