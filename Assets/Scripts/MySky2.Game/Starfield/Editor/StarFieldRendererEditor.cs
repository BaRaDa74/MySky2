using MySky2.Game.Starfield;
using UnityEditor;
using UnityEngine;

namespace MySky2.Game.Starfield.Editor
{
    /// <summary>
    /// The stock inspector, plus the one control Unity does not give you: a switch that carries Play-mode
    /// look values back into the scene when Play stops. Everything is drawn by
    /// <see cref="UnityEditor.Editor.DrawDefaultInspector"/>, so the fields, ranges and tooltips on the
    /// component stay the single source of truth.
    /// </summary>
    [CustomEditor(typeof(StarFieldRenderer))]
    public sealed class StarFieldRendererEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Runtime tuning", EditorStyles.boldLabel);

            bool armed = StarFieldLookDefaults.Armed;
            bool wanted = EditorGUILayout.Toggle(
                new GUIContent(
                    "Save Play-mode tuning as defaults",
                    "While this is on, whatever the component holds when Play mode ends is written back " +
                    "into the scene and the scene is marked dirty. Save the scene to keep it."),
                armed);

            if (wanted != armed)
            {
                StarFieldLookDefaults.Armed = wanted;
            }

            EditorGUILayout.HelpBox(
                armed
                    ? "Armed: tune in Play mode, Stop, then save the scene. The values above are the scene's " +
                      "defaults the next time you press Play."
                    : "Off: Unity reverts Play-mode changes on Stop. Turn this on to keep the look you find " +
                      "while playing.",
                MessageType.None);
        }
    }
}
