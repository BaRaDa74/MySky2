using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MySky2.Game.Starfield;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MySky2.Game.Starfield.Editor
{
    /// <summary>
    /// Keeps look values that were tuned while the game was running.
    ///
    /// <para>
    /// Unity reverts every Play-mode change to a scene component on Stop, which makes a renderer like this
    /// awkward to dial in: the numbers that produce a good-looking sky are found by eye, and they are gone
    /// the moment Play ends. While <see cref="Armed"/> is on, the values the component holds as Play exits
    /// are snapshotted and written back into the scene's component once edit mode returns, so the tuned
    /// look becomes the scene's defaults. The scene is marked dirty; saving it is the user's call.
    /// </para>
    ///
    /// <para>
    /// The write has to happen on the far side of the play-mode transition, not on the way out: values set
    /// on a Play-mode object on the way out are discarded with the rest of the session. Only serialized
    /// numbers are carried across — references and the script field are left alone.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    public static class StarFieldLookDefaults
    {
        private const string ArmedSuffix = ".StarFieldLook.Armed";
        private const string PendingSuffix = ".StarFieldLook.Pending";

        /// <summary>
        /// Keys carry the project path so two projects do not share an armed flag. EditorPrefs, not
        /// SessionState, because the snapshot has to outlive the domain reload a play-mode change causes.
        /// </summary>
        private static string ArmedKey
        {
            get { return Application.dataPath + ArmedSuffix; }
        }

        private static string PendingKey
        {
            get { return Application.dataPath + PendingSuffix; }
        }

        static StarFieldLookDefaults()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        /// <summary>Whether Play-mode tuning is currently written back on Stop.</summary>
        public static bool Armed
        {
            get { return EditorPrefs.GetBool(ArmedKey, false); }
            set
            {
                EditorPrefs.SetBool(ArmedKey, value);

                // Disarming mid-run must not leave a snapshot that jumps in on the next Stop.
                if (!value)
                {
                    EditorPrefs.DeleteKey(PendingKey);
                }
            }
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!Armed)
            {
                return;
            }

            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                // Still playing: the components hold the tuned values. Take them now, because the scene is
                // reverted a moment later.
                string captured = Capture();
                if (captured.Length > 0)
                {
                    EditorPrefs.SetString(PendingKey, captured);
                }

                return;
            }

            if (state == PlayModeStateChange.EnteredEditMode)
            {
                string pending = EditorPrefs.GetString(PendingKey, string.Empty);
                if (pending.Length == 0)
                {
                    return;
                }

                EditorPrefs.DeleteKey(PendingKey);
                Apply(pending);
            }
        }

        /// <summary>
        /// Reads every serialized number on the first <see cref="StarFieldRenderer"/> in the scene. There is
        /// one renderer per camera, and the values are identical across the rest of the sky anyway.
        /// </summary>
        private static string Capture()
        {
            StarFieldRenderer[] renderers =
                UnityEngine.Object.FindObjectsByType<StarFieldRenderer>(FindObjectsSortMode.None);

            if (renderers.Length == 0)
            {
                return string.Empty;
            }

            SerializedObject serialized = new SerializedObject(renderers[0]);
            StringBuilder text = new StringBuilder();

            bool enterChildren = true;
            SerializedProperty property = serialized.GetIterator();
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;

                switch (property.propertyType)
                {
                    case SerializedPropertyType.Float:
                        Append(text, property.name, property.floatValue.ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case SerializedPropertyType.Integer:
                        Append(text, property.name, property.intValue.ToString(CultureInfo.InvariantCulture));
                        break;
                    case SerializedPropertyType.Boolean:
                        Append(text, property.name, property.boolValue ? "1" : "0");
                        break;
                }
            }

            return text.ToString();
        }

        private static void Apply(string pending)
        {
            Dictionary<string, string> values = Parse(pending);

            StarFieldRenderer[] renderers =
                UnityEngine.Object.FindObjectsByType<StarFieldRenderer>(FindObjectsSortMode.None);

            int applied = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                StarFieldRenderer renderer = renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                Undo.RecordObject(renderer, "Apply StarField tuning");

                SerializedObject serialized = new SerializedObject(renderer);

                bool enterChildren = true;
                SerializedProperty property = serialized.GetIterator();
                while (property.NextVisible(enterChildren))
                {
                    enterChildren = false;

                    string raw;
                    if (!values.TryGetValue(property.name, out raw))
                    {
                        continue;
                    }

                    switch (property.propertyType)
                    {
                        case SerializedPropertyType.Float:
                            float number;
                            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                            {
                                property.floatValue = number;
                            }

                            break;
                        case SerializedPropertyType.Integer:
                            int whole;
                            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole))
                            {
                                property.intValue = whole;
                            }

                            break;
                        case SerializedPropertyType.Boolean:
                            property.boolValue = raw == "1";
                            break;
                    }
                }

                serialized.ApplyModifiedProperties();

                EditorSceneManager.MarkSceneDirty(renderer.gameObject.scene);
                applied++;
            }

            if (applied == 0)
            {
                Debug.LogWarning(
                    "[StarFieldLookDefaults] Play mode ended with tuning to save, but no StarFieldRenderer was " +
                    "found in the open scene. The snapshot was dropped.");
                return;
            }

            Debug.Log(
                "[StarFieldLookDefaults] Wrote the values tuned in Play mode into " + applied +
                " StarFieldRenderer(s) and marked the scene dirty. Save the scene to keep them.");
        }

        private static void Append(StringBuilder text, string name, string value)
        {
            text.Append(name).Append('=').Append(value).Append('\n');
        }

        private static Dictionary<string, string> Parse(string pending)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();

            int start = 0;
            while (start < pending.Length)
            {
                int end = pending.IndexOf('\n', start);
                if (end < 0)
                {
                    end = pending.Length;
                }

                int split = pending.IndexOf('=', start);
                if (split > start && split < end)
                {
                    values[pending.Substring(start, split - start)] =
                        pending.Substring(split + 1, end - split - 1);
                }

                start = end + 1;
            }

            return values;
        }
    }
}
