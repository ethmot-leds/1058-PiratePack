using PiratePack.Rebuilt.Undertow;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(UndertowIntakeHopperController))]
internal sealed class UndertowIntakeInspector : UnityEditor.Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        var intake = (UndertowIntakeHopperController)target;
        EditorGUILayout.LabelField("Live intake control", EditorStyles.boldLabel);
        if (Application.IsPlaying(intake))
        {
            bool manual = EditorGUILayout.Toggle("Override angle", intake.InspectorAngle.HasValue);
            if (manual)
                intake.InspectorAngle = EditorGUILayout.Slider("Current angle (°)",
                    intake.InspectorAngle ?? intake.ActualAngle, -150f, 150f);
            else
                intake.InspectorAngle = null;
            EditorGUILayout.LabelField("Actual angle", $"{intake.ActualAngle:F1}°");
        }
        else
            EditorGUILayout.HelpBox("Enter Play mode to adjust the current angle. Use Deployed Height for the saved Shift position.", MessageType.Info);
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }
}
