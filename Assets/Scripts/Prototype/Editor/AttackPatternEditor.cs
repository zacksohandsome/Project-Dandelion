using Dandelion.Prototype;
using UnityEditor;
using UnityEngine;

namespace Dandelion.Editor
{
    [CustomEditor(typeof(AttackPattern))]
    public sealed class AttackPatternEditor : UnityEditor.Editor
    {
        private const int Radius = 3;
        private static readonly string[] Labels = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
        private static readonly Vector2Int[] Directions =
        {
            Vector2Int.up, Vector2Int.one, Vector2Int.right, new(1, -1),
            Vector2Int.down, -Vector2Int.one, Vector2Int.left, new(-1, 1)
        };

        private bool diagonal;
        private int previewDirection;

        public override void OnInspectorGUI()
        {
            var pattern = (AttackPattern)target;
            EditorGUILayout.LabelField("Paint attack cells", EditorStyles.boldLabel);
            diagonal = GUILayout.Toolbar(diagonal ? 1 : 0, new[] { "Cardinal ↑", "Diagonal ↗" }) == 1;
            DrawGrid(pattern, true);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview direction", EditorStyles.boldLabel);
            previewDirection = GUILayout.Toolbar(previewDirection, Labels);
            DrawGrid(pattern, false);
        }

        private void DrawGrid(AttackPattern pattern, bool editable)
        {
            var preview = new System.Collections.Generic.HashSet<Vector2Int>(pattern.Offsets(Directions[previewDirection]));
            for (int y = Radius; y >= -Radius; y--)
            {
                EditorGUILayout.BeginHorizontal();
                for (int x = -Radius; x <= Radius; x++)
                {
                    var cell = new Vector2Int(x, y);
                    bool filled = editable ? pattern.Contains(diagonal, cell) : preview.Contains(cell);
                    var label = new GUIContent(cell == Vector2Int.zero ? "●" : filled ? "■" : "·", $"({x}, {y})");
                    if (!editable || cell == Vector2Int.zero)
                    {
                        GUILayout.Label(label, EditorStyles.miniButton, GUILayout.Width(30));
                        continue;
                    }

                    if (GUILayout.Button(label, GUILayout.Width(30)))
                    {
                        Undo.RecordObject(pattern, "Paint attack cell");
                        pattern.Toggle(diagonal, cell);
                        EditorUtility.SetDirty(pattern);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
        }
    }
}
