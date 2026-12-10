using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Displays only the ConditionData fields relevant to the selected ConditionType.
    /// </summary>
    [CustomPropertyDrawer(typeof(ConditionData))]
    public class ConditionDataDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            SerializedProperty typeProp = property.FindPropertyRelative("type");
            if (typeProp == null) return EditorGUIUtility.singleLineHeight;

            var condType = (ConditionType)typeProp.enumValueIndex;
            int lines = 2; // type + negate
            switch (condType)
            {
                case ConditionType.Always:
                    lines = 2;
                    break;
                case ConditionType.EvidencePresented:
                    lines = 4; // type, negate, evidence, targetNPC
                    break;
                case ConditionType.EvidenceAnalyzed:
                    lines = 4; // type, negate, evidence, requiredStageId
                    break;
                case ConditionType.FactDiscovered:
                    lines = 4; // type, negate, fact, minimumDisclosureLevel
                    break;
                default:
                    lines = 3; // type, negate + 1 parameter
                    break;
            }

            return lines * (EditorGUIUtility.singleLineHeight + 2f) + 4f;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            float lineH = EditorGUIUtility.singleLineHeight;
            float step = lineH + 2f;
            var rect = new Rect(position.x, position.y + 2f, position.width, lineH);

            SerializedProperty typeProp = property.FindPropertyRelative("type");
            SerializedProperty negateProp = property.FindPropertyRelative("negate");

            EditorGUI.PropertyField(rect, typeProp, new GUIContent("Condition Type"));
            rect.y += step;
            EditorGUI.PropertyField(rect, negateProp, new GUIContent("Negate (NOT)"));
            rect.y += step;

            var condType = (ConditionType)typeProp.enumValueIndex;
            switch (condType)
            {
                case ConditionType.MinimumFear:
                case ConditionType.MaximumFear:
                case ConditionType.MinimumTrust:
                case ConditionType.MaximumTrust:
                case ConditionType.HasCurrency:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("threshold"));
                    break;

                case ConditionType.HasEvidence:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("evidence"));
                    break;

                case ConditionType.EvidencePresented:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("evidence"));
                    rect.y += step;
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("targetNPC"));
                    break;

                case ConditionType.EvidenceAnalyzed:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("evidence"));
                    rect.y += step;
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("requiredStageId"));
                    break;

                case ConditionType.DealAccepted:
                case ConditionType.DealFulfilled:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("deal"));
                    break;

                case ConditionType.FactDiscovered:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("fact"));
                    rect.y += step;
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("minimumDisclosureLevel"));
                    break;

                case ConditionType.HasAbility:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("requiredAbilityId"));
                    break;

                case ConditionType.ObjectiveCompleted:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("requiredObjectiveId"));
                    break;

                case ConditionType.LocationVisited:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("requiredLocationId"));
                    break;

                case ConditionType.InteractionCompleted:
                    EditorGUI.PropertyField(rect, property.FindPropertyRelative("requiredInteractionId"));
                    break;
            }

            EditorGUI.EndProperty();
        }
    }
}
